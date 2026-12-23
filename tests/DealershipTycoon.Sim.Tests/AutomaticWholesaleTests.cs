using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class AutomaticWholesaleTests
{
    private static Simulation Stock(int count)
    {
        var sim = CustomerTests.StockedLot(count);
        sim.State.Rules.Sandbox = false;
        sim.State.Rules.FreezeMarket = true;
        foreach (var car in sim.Cars.Values)
        {
            car.AcquiredDay = sim.Today - 60;
            car.FloorplanOwed = car.PurchaseCost = sim.Guide.Wholesale(car) / 2;
            car.AuctionBuyerFee = 0;
        }
        sim.Ledger.FloorplanBalance = sim.Cars.Values.Sum(c => c.FloorplanOwed);
        return sim;
    }

    private static void Midnight(Simulation sim)
    {
        do sim.Clock.Advance(); while (sim.Clock.Tick % SimTime.TicksPerDay != 0);
        sim.Tick();
    }

    [Fact]
    public void Display_minimum_counts_protected_stock_and_leaves_the_rest_for_price_reviews()
    {
        var sim = Stock(5);
        var cars = sim.Cars.Values.OrderBy(c => c.Id).ToArray();
        foreach (var car in cars) sim.SetSticker(car, 100_000);
        cars[0].SkipAutoWholesale = true;
        cars[4].HeldOffSale = true;
        Assert.Equal(4, sim.AvailableUsedDisplay());
        Assert.Equal(3, sim.AvailableUsedDisplay(new HashSet<int> { cars[3].Id }));
        var rule = new WholesalePolicy(true, 1, 0, 5, 3);
        Assert.True(new SetWholesalePolicyCommand(rule).Execute(sim).Succeeded);
        Assert.True(new SetMarkdownPolicyCommand(new(true, 1, 1, 5, 0)).Execute(sim).Succeeded);
        var review = sim.ReviewStock();
        Assert.Equal(cars[1].Id, Assert.Single(sim.PreviewDealerSales()).CarId);
        Assert.Equal(StockReason.Protected, review[cars[0].Id].Dealer.Reason);
        Assert.Equal(StockReason.DisplayMinimum, review[cars[2].Id].Dealer.Reason);
        Assert.True(review[cars[2].Id].Markdown.Eligible);
        Assert.Equal(StockReason.OffSale, review[cars[4].Id].Dealer.Reason);
        foreach (var car in cars) Assert.Equal(review[car.Id], sim.ReviewStock(car));
        Midnight(sim);
        Assert.Equal(3, sim.AvailableUsedDisplay());
        Assert.Null(sim.FindCar(cars[1].Id));
        Assert.Equal(95_000, cars[2].StickerPrice);
        Assert.Empty(sim.PreviewDealerSales());
        Midnight(sim);
        Assert.Single(sim.Ledger.Disposals);
        Assert.True(new SetWholesalePolicyCommand(rule with { KeepOnDisplay = 0 }).Execute(sim).Succeeded);
        Assert.Equal(2, sim.PreviewDealerSales().Count);
    }

    [Fact]
    public void Review_explains_the_daily_limit_sale_priority_and_actual_midnight_outcomes()
    {
        var sim = Stock(4);
        var cars = sim.Cars.Values.OrderBy(c => c.Id).ToArray();
        foreach (var car in cars) sim.SetSticker(car, 100_000);
        cars[0].SkipAutoWholesale = true;
        cars[2].SkipMarkdowns = true;
        Assert.True(new SetWholesalePolicyCommand(new(false, 1, 0, 1)).Execute(sim).Succeeded);
        Assert.True(new SetMarkdownPolicyCommand(new(false, 1, 1, 5, 0)).Execute(sim).Succeeded);
        var preview = sim.ReviewStock(cars[1]);
        Assert.True(preview.Dealer.Eligible && preview.Markdown.Eligible);
        Assert.True(new SetWholesalePolicyCommand(sim.State.Rules.AutoWholesale with { Enabled = true }).Execute(sim).Succeeded);
        Assert.True(new SetMarkdownPolicyCommand(sim.State.Rules.Markdowns with { Enabled = true }).Execute(sim).Succeeded);
        var review = sim.ReviewStock();
        Assert.Equal(StockReason.Protected, review[cars[0].Id].Dealer.Reason);
        Assert.Equal(StockReason.DealerFirst, review[cars[1].Id].Markdown.Reason);
        Assert.Equal(StockReason.Protected, review[cars[2].Id].Markdown.Reason);
        Assert.Equal(StockReason.DailyLimit, review[cars[3].Id].Dealer.Reason);
        var cuts = sim.PreviewPriceCuts();
        var sale = Assert.Single(sim.PreviewDealerSales());
        foreach (var car in cars)
        {
            var row = review[car.Id];
            Assert.Equal(row, sim.ReviewStock(car));
            Assert.Equal(car.Id == sale.CarId, row.Dealer.Eligible);
            Assert.Equal(cuts.GetValueOrDefault(car.Id), row.Markdown.Reduction);
        }
        Midnight(sim);
        Assert.False(sim.Cars.ContainsKey(sale.CarId));
        Assert.Equal(review[sale.CarId].Dealer.Gross, Assert.Single(sim.Ledger.Disposals).Profit);
        foreach (var car in sim.Cars.Values)
            Assert.Equal(100_000 - review[car.Id].Markdown.Reduction, car.StickerPrice);
    }

    [Fact]
    public void Reasons_include_review_timing_margin_and_loan_shortfalls()
    {
        var sim = Stock(1);
        var car = Assert.Single(sim.Cars.Values);
        car.AcquiredDay = sim.NextBillingDay - 32;
        var review = sim.ReviewStock(car);
        Assert.Equal(StockReason.TooYoung, review.Dealer.Reason);
        Assert.Equal(28, review.Dealer.DaysUntilReview);
        Assert.Equal(StockReason.BetweenReviews, review.Markdown.Reason);
        Assert.Equal(5, review.Markdown.DaysUntilReview);
        Assert.True(new SetWholesalePolicyCommand(new(true, 1, 1_000_000)).Execute(sim).Succeeded);
        Assert.True(new SetMarkdownPolicyCommand(new(true, 1, 1, 3, 1_000_000)).Execute(sim).Succeeded);
        Assert.Equal(StockReason.GrossFloor, sim.ReviewStock(car).Dealer.Reason);
        Assert.Equal(StockReason.GrossFloor, sim.ReviewStock(car).Markdown.Reason);
        car.FloorplanOwed = sim.Guide.Wholesale(car) + 500;
        car.AcquiredDay = sim.NextBillingDay - 2;
        Assert.Equal(StockReason.BelowPayoff, sim.ReviewStock(car).Dealer.Reason);
        Assert.Equal(-500, sim.ReviewStock(car).Dealer.CashAfterPayoff);
        car.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        Assert.Equal(StockReason.Repairs, sim.ReviewStock(car).Dealer.Reason);
        Assert.Equal(StockReason.Repairs, sim.ReviewStock(car).Markdown.Reason);
    }

    [Fact]
    public void Specialist_return_skips_both_actions_on_arrival_and_does_not_take_a_sale_slot()
    {
        var sim = Stock(2);
        var returning = sim.Cars.Values.First();
        var other = sim.Cars.Values.Last();
        returning.AcquiredDay -= 10;
        sim.SetSticker(returning, 100_000);
        var part = returning.Part(PartId.BodyPanelsPaint);
        part.FaultState = PartFaultState.Failing;
        part.Knowledge = PartKnowledge.Diagnosed;
        Assert.True(new SubletCarCommand(returning.Id, "body_shop").Execute(sim).Succeeded);
        returning.SubletReturnDay = sim.Today + 1;
        Assert.True(new SetWholesalePolicyCommand(new(true, 1, -1_000_000, 1)).Execute(sim).Succeeded);
        Assert.True(new SetMarkdownPolicyCommand(new(true, 1, 1, 10, 0)).Execute(sim).Succeeded);
        Assert.Equal(other.Id, Assert.Single(sim.PreviewDealerSales()).CarId);
        Assert.Empty(sim.PreviewPriceCuts());
        Midnight(sim);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        var delivered = Assert.Single(events.OfType<CarSubletReturned>());
        Assert.Equal(delivered.NewPrice, returning.StickerPrice);
        Assert.Equal(returning.Id, Assert.Single(sim.Cars.Keys));
        Assert.True(sim.IsForSale(returning));
        Assert.Equal(returning.Id, Assert.Single(sim.PreviewDealerSales()).CarId);
        Midnight(sim);
        Assert.Empty(sim.Cars);
    }

    [Fact]
    public void Pending_approval_and_parts_stay_protected_even_when_a_delivery_has_no_working_bay()
    {
        var sim = Stock(2);
        var pending = sim.Cars.Values.First();
        var waiting = sim.Cars.Values.Last();
        pending.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        waiting.ActiveReconPlan = new ReconPlan();
        waiting.ActiveReconPlan.MutableItems.Add(new ReconPlanItem(PartId.Tires, RepairTier.Oem, 100, 1, 0));
        waiting.WaitingForPartsUntilDay = sim.Today + 1;
        foreach (var car in sim.Cars.Values) sim.SetSticker(car, 100_000);
        Assert.True(new SetWholesalePolicyCommand(new(true, 1, -1_000_000, 2)).Execute(sim).Succeeded);
        Assert.True(new SetMarkdownPolicyCommand(new(true, 1, 1, 10, 0)).Execute(sim).Succeeded);
        Assert.Empty(sim.PreviewDealerSales());
        Assert.Empty(sim.PreviewPriceCuts());
        Midnight(sim);
        Assert.Equal(-1, waiting.WaitingForPartsUntilDay);
        Assert.Equal(ReconStage.NoBay, Assert.Single(sim.ReconStatuses()).Stage);
        Assert.True(pending.ActiveReconPlan.AwaitingApproval);
        Assert.DoesNotContain(pending.Id, sim.State.ReconQueue);
        Midnight(sim);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        Assert.Equal(waiting.Id, Assert.Single(events.OfType<CarPartsArrived>()).CarId);
        Assert.Equal(2, sim.Cars.Count);
        Assert.All(sim.Cars.Values, car => Assert.Equal(100_000, car.StickerPrice));
    }

    [Fact]
    public void Review_is_read_only_until_enabled_and_actual_sales_respect_daily_limits_and_age()
    {
        var sim = Stock(3);
        var cars = sim.Cars.Values.ToArray();
        cars[2].AcquiredDay -= 10;
        Assert.Equal(cars[2].Id, Assert.Single(sim.PreviewDealerSales()).CarId);
        Midnight(sim);
        Assert.Equal(3, sim.Cars.Count);
        Assert.True(new SetWholesalePolicyCommand(new(true, 62)).Execute(sim).Succeeded);
        Midnight(sim);
        Assert.False(sim.Cars.ContainsKey(cars[2].Id));
        Assert.Equal(2, sim.Cars.Count);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        Assert.Contains(events, e => e is BulkActionFinished { Action: BulkAction.AutoWholesale, Done: 1 });
        Assert.Single(events.OfType<CarWholesaled>());
    }

    [Fact]
    public void Midnight_projects_interest_and_principal_separately_and_matches_disposal_and_cash()
    {
        var sim = Stock(1);
        var car = Assert.Single(sim.Cars.Values);
        car.AcquiredDay = sim.Today - sim.Content.Balance.Floorplan.CurtailmentDays + 1;
        var bill = sim.NextWeekCarLoan(car);
        var outlook = sim.GetCashOutlook();
        Assert.True(bill.Paydown > 0);
        Assert.Equal(outlook.LoanPaydowns, bill.Paydown);
        Assert.Equal(outlook.Interest, bill.Interest);
        var rule = new WholesalePolicy(true, 1);
        Assert.True(new SetWholesalePolicyCommand(rule).Execute(sim).Succeeded);
        var sale = Assert.Single(sim.PreviewDealerSales());
        Assert.True(new SetWholesalePolicyCommand(rule with { MinimumGross = sale.Profit + 1 }).Execute(sim).Succeeded);
        Assert.Empty(sim.PreviewDealerSales());
        Assert.True(new SetWholesalePolicyCommand(rule with { MinimumGross = sale.Profit }).Execute(sim).Succeeded);
        Midnight(sim);
        Assert.Empty(sim.Cars);
        Assert.Equal(0, sim.Ledger.FloorplanBalance);
        Assert.Equal(sale.Profit, Assert.Single(sim.Ledger.Disposals).Profit);
        var log = Assert.Single(sim.State.WorldHistory, e => e.Category == "Inventory automation");
        var us = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        Assert.Contains($"Cash received {sale.CashAfterPayoff.ToString("C0", us)}", log.Detail);
        Assert.Contains($"Gross {sale.Profit.ToString("C0", us)}", log.Detail);
        var entries = sim.Ledger.Entries.Where(e => e.DayIndex == sim.Today).ToArray();
        Assert.Equal(-bill.Paydown, Assert.Single(entries, e => e.Category == LedgerCategory.FloorplanCurtailment).Amount);
        Assert.Equal(sale.CashAfterPayoff, entries.Where(e => e.Category is LedgerCategory.Wholesale or LedgerCategory.FloorplanPayoff).Sum(e => e.Amount));
    }

    [Fact]
    public void Manual_exceptions_new_held_busy_and_underwater_cars_are_never_automatically_sold()
    {
        var sim = Stock(7);
        var cars = sim.Cars.Values.ToArray();
        Assert.True(new SetWholesalePolicyCommand(new(true, 1, -1_000_000, 10)).Execute(sim).Succeeded);
        Assert.True(new SetSkipAutoWholesaleCommand(cars[0].Id, true).Execute(sim).Succeeded);
        cars[1].HeldOffSale = true;
        cars[2].IsFactoryNew = true;
        cars[3].FloorplanOwed = sim.Guide.Wholesale(cars[3]) + 10_000;
        sim.State.MutableReconQueue.Add(cars[4].Id);
        cars[5].Status = CarStatus.OnTestDrive;
        Assert.Equal(cars[6].Id, Assert.Single(sim.PreviewDealerSales()).CarId);
        sim.ApplyScheduledWholesale();
        Assert.Equal(6, sim.Cars.Count);
        Assert.False(sim.Cars.ContainsKey(cars[6].Id));
    }

    [Fact]
    public void Bulk_protection_is_atomic_independent_and_matches_midnight_previews()
    {
        var sim = Stock(4);
        var cars = sim.Cars.Values.OrderBy(c => c.Id).ToArray();
        foreach (var car in cars) sim.SetSticker(car, 100_000);
        var ids = cars.Take(2).Select(c => c.Id).ToArray();
        cars[3].IsFactoryNew = true;
        Assert.False(new SetStockProtectionCommand([.. ids, cars[3].Id], true, true).Execute(sim).Succeeded);
        Assert.False(new SetStockProtectionCommand([.. ids, -1], true, true).Execute(sim).Succeeded);
        Assert.All(cars, c => Assert.False(c.SkipMarkdowns || c.SkipAutoWholesale));
        Assert.True(new SetStockProtectionCommand(ids, true, true).Execute(sim).Succeeded);
        Assert.True(new SetStockProtectionCommand([ids[0]], false, null).Execute(sim).Succeeded);
        Assert.True(new SetStockProtectionCommand([ids[1]], null, false).Execute(sim).Succeeded);
        Assert.True(cars[0].SkipAutoWholesale && !cars[0].SkipMarkdowns);
        Assert.True(cars[1].SkipMarkdowns && !cars[1].SkipAutoWholesale);
        Assert.True(new SetWholesalePolicyCommand(new(true, 1)).Execute(sim).Succeeded);
        Assert.True(new SetMarkdownPolicyCommand(new(true, 1, 1, 10, 500)).Execute(sim).Succeeded);
        cars[0].FloorplanOwed = 25_000;
        sim.Ledger.FloorplanBalance = cars.Sum(c => c.FloorplanOwed);
        sim.SetSticker(cars[0], cars[0].TotalInvested + 600);
        long before = cars[0].StickerPrice;
        Assert.Equal(ids[1], Assert.Single(sim.PreviewDealerSales()).CarId);
        var cuts = sim.PreviewPriceCuts();
        Assert.Equal(2, cuts.Count);
        Assert.InRange(cuts[ids[0]], 1, 99);
        Assert.Equal((cuts.Count, cuts.Values.Sum()), sim.PreviewMarkdowns(sim.NextBillingDay));
        Midnight(sim);
        Assert.Null(sim.FindCar(ids[1]));
        Assert.Equal(before - cuts[ids[0]], cars[0].StickerPrice);
        Assert.Equal(cars[0].TotalInvested + 500, cars[0].StickerPrice);
        Assert.Equal(100_000 - cuts[cars[2].Id], cars[2].StickerPrice);
        Assert.Equal(100_000, cars[3].StickerPrice);
    }

    [Fact]
    public void Hold_or_sell_preview_matches_actual_payoff_gross_and_remaining_week_of_bills()
    {
        var sim = Stock(3);
        var cars = sim.Cars.Values.ToArray();
        cars[0].AcquiredDay = sim.Today - sim.Content.Balance.Floorplan.CurtailmentDays + 1;
        cars[0].FloorplanOwed = sim.Guide.Wholesale(cars[0]) + 800;
        sim.Ledger.FloorplanBalance = cars.Sum(c => c.FloorplanOwed);
        var cash = sim.Ledger.Cash;
        var hold = sim.GetCashOutlook();
        var one = sim.CompareDealerSale([cars[0].Id]);
        Assert.Equal(-800, one.CashNow);
        var comparison = sim.CompareDealerSale([cars[0].Id, cars[1].Id, cars[0].Id]);
        Assert.Equal(2, comparison.Quotes.Count);
        Assert.Equal(1, comparison.Underwater);
        Assert.True(comparison.ScheduledPrincipal > 0 && comparison.HoldingInterest > 0);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Equal(hold.CashAfterBills, comparison.CashIfHeld);
        Assert.True(new SellQuotedCarsCommand(comparison.Quotes).Execute(sim).Succeeded);
        Assert.Equal(cash + comparison.CashNow, sim.Ledger.Cash);
        Assert.Equal(comparison.Gross, sim.Ledger.Disposals.TakeLast(2).Sum(d => d.Profit));
        Assert.Equal(comparison.CashIfSold, sim.GetCashOutlook().CashAfterBills);
        Assert.Equal(cars[2].FloorplanOwed, sim.Ledger.FloorplanBalance);
    }

    [Fact]
    public void Picking_positive_cash_can_include_a_loss_but_leaves_underwater_stock_alone()
    {
        var sim = Stock(3);
        var cars = sim.Cars.Values.ToArray();
        cars[0].PurchaseCost = sim.Guide.Wholesale(cars[0]) + 500;
        cars[1].FloorplanOwed = sim.Guide.Wholesale(cars[1]) + 800;
        sim.Ledger.FloorplanBalance = cars.Sum(c => c.FloorplanOwed);
        var quotes = sim.CompareDealerSale(cars.Select(c => c.Id)).Quotes;
        var picked = quotes.Where(q => q.CashNow > 0).ToArray();
        Assert.Equal(2, picked.Length);
        Assert.Contains(picked, q => q.CarId == cars[0].Id && q.Gross < 0);
        Assert.Contains(quotes, q => q.CarId == cars[1].Id && q.Gross > 0 && q.CashNow == -800);
        long cash = sim.Ledger.Cash;
        Assert.True(new SellQuotedCarsCommand(picked).Execute(sim).Succeeded);
        Assert.Equal(cash + picked.Sum(q => q.CashNow), sim.Ledger.Cash);
        Assert.Equal(cars[1].Id, Assert.Single(sim.Cars.Keys));
    }

    [Fact]
    public void Changed_terms_or_unavailable_cars_block_the_whole_confirmed_sale()
    {
        var sim = Stock(4);
        var cars = sim.Cars.Values.ToArray();
        cars[2].IsServiceVehicle = true;
        cars[3].Status = CarStatus.Sublet;
        var comparison = sim.CompareDealerSale(cars.Select(c => c.Id));
        Assert.Equal(2, comparison.Excluded);
        Assert.Equal(2, comparison.Quotes.Count);
        var sale = new SellQuotedCarsCommand(comparison.Quotes);
        cars[1].InterestPaid++;
        Assert.False(sale.Execute(sim).Succeeded);
        cars[1].InterestPaid--;
        cars[1].Status = CarStatus.Moving;
        Assert.False(sale.Execute(sim).Succeeded);
        Assert.Equal(4, sim.Cars.Count);
    }

    [Fact]
    public void Dealer_sales_precede_markdowns_and_open_deals_are_protected_from_both()
    {
        var sim = Stock(2);
        var cars = sim.Cars.Values.ToArray();
        foreach (var car in cars) sim.SetSticker(car, 100_000);
        Assert.True(new SetMarkdownPolicyCommand(new(true, 1, 1)).Execute(sim).Succeeded);
        Assert.True(new SetWholesalePolicyCommand(new(true, 1)).Execute(sim).Succeeded);
        Assert.Equal(1, sim.PreviewMarkdowns(sim.Today + 1).Count);
        var beforeShopper = sim.CompareDealerSale(cars.Select(c => c.Id));
        Assert.Equal(2, beforeShopper.Quotes.Count);
        var buyer = new CustomerMind { Budget = 100_000, TargetMaxPay = 100_000, CarsToBrowse = 1,
            Entrance = default, Haggle = HaggleStyle.Grinder, PatienceMinutes = 10, WantedDemographic = null };
        sim.OpenDeal(new Person(2, PersonKind.Customer, default), buyer, new Person(3, PersonKind.Staff, default),
            new StaffMember(1, "Sales", "salesperson", 1, [], 100), cars[0]);
        Assert.Equal(StockReason.Shopper, sim.ReviewStock(cars[0]).Dealer.Reason);
        Assert.Equal(StockReason.Shopper, sim.ReviewStock(cars[0]).Markdown.Reason);
        Assert.Equal(1, sim.AvailableUsedDisplay());
        Assert.False(new SellQuotedCarsCommand(beforeShopper.Quotes).Execute(sim).Succeeded);
        Assert.Equal(2, sim.Cars.Count);
        Assert.Equal(cars[1].Id, Assert.Single(sim.CompareDealerSale(cars.Select(c => c.Id)).Quotes).CarId);
        Assert.Equal(cars[1].Id, Assert.Single(sim.PreviewDealerSales()).CarId);
        Assert.Equal(0, sim.PreviewMarkdowns(sim.Today + 1).Count);
        sim.ApplyScheduledWholesale();
        sim.ApplyScheduledMarkdowns();
        Assert.Equal(100_000, Assert.Single(sim.Cars.Values).StickerPrice);
        Assert.Equal(cars[0].Id, Assert.Single(sim.Cars.Values).Id);
    }

    [Fact]
    public void A_loss_requires_an_explicit_negative_floor_even_if_the_sale_releases_cash()
    {
        var sim = Stock(1);
        var car = Assert.Single(sim.Cars.Values);
        car.ReconSpent = sim.Guide.Wholesale(car) - car.TotalInvested + 100;
        Assert.True(new SetWholesalePolicyCommand(new(true)).Execute(sim).Succeeded);
        sim.ApplyScheduledWholesale();
        Assert.Single(sim.Cars);
        Assert.True(new SetWholesalePolicyCommand(new(true, MinimumGross: -100)).Execute(sim).Succeeded);
        sim.ApplyScheduledWholesale();
        Assert.Equal(-100, Assert.Single(sim.Ledger.Disposals).Profit);
    }

    [Fact]
    public void Save_keeps_the_rule_and_protection_and_legacy_saves_do_not_sell()
    {
        var sim = Stock(1);
        var car = Assert.Single(sim.Cars.Values);
        var rule = new WholesalePolicy(true, 25, -150, 2, 7);
        Assert.True(new SetWholesalePolicyCommand(rule).Execute(sim).Succeeded);
        Assert.False(new SetWholesalePolicyCommand(rule with { DailyLimit = 0 }).Execute(sim).Succeeded);
        Assert.False(new SetWholesalePolicyCommand(rule with { KeepOnDisplay = -1 }).Execute(sim).Succeeded);
        Assert.False(new SetWholesalePolicyCommand(rule with { KeepOnDisplay = 10_001 }).Execute(sim).Succeeded);
        Assert.True(new SetSkipAutoWholesaleCommand(car.Id, true).Execute(sim).Succeeded);
        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        var node = JsonNode.Parse(SaveSerializer.Serialize(save))!;
        Simulation Load() => Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(node.ToJsonString()));
        var loaded = Load();
        Assert.Equal(rule, loaded.State.Rules.AutoWholesale);
        Assert.True(loaded.Cars[car.Id].SkipAutoWholesale);
        Assert.Empty(loaded.PreviewDealerSales());
        node["version"] = 48;
        Assert.True(node["rules"]!["autoWholesale"]!.AsObject().Remove("keepOnDisplay"));
        Assert.Equal(rule with { KeepOnDisplay = 0 }, Load().State.Rules.AutoWholesale);
        node["version"] = 44;
        node["rules"]!.AsObject().Remove("autoWholesale");
        node["extra"]!["cars"]![0]!.AsObject().Remove("skipAutoWholesale");
        var legacy = Load();
        Assert.False(legacy.State.Rules.AutoWholesale.Enabled);
        Assert.False(legacy.Cars[car.Id].SkipAutoWholesale);
    }
}
