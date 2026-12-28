using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class StoreLoanTests
{
    private static Simulation Lender(CreditGrade weakest = CreditGrade.Bad, int down = 20)
    {
        var sim = TestContent.NewGame(seed: 21);
        sim.State.Rules.MinSaleCondition = 0;
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, weakest, down));
        return sim;
    }

    private static StoreLoan SellOne(Simulation sim, out Car car, CreditGrade credit = CreditGrade.Fair)
    {
        car = AddUsedCar(sim);
        return sim.CompleteLoanSale(Borrower(sim, credit), car, 0);
    }

    private static List<SimEvent> Days(Simulation sim, int days)
    {
        var events = new List<SimEvent>();
        for (int day = 0; day < days; day++)
        {
            InventoryTests.RunToNextMidnight(sim, events);
            sim.DrainEvents(events);
        }

        return events;
    }

    [Fact]
    public void The_terms_add_ten_percent_to_the_price_and_charge_eight_on_the_money_borrowed()
    {
        var terms = StoreLoans.TermsFor(3_250, 20);

        Assert.Equal(3_575, terms.Price);
        Assert.Equal(715, terms.DownPayment);
        Assert.Equal(3_089, terms.Financed);
        Assert.Equal(6, terms.Payments);
        Assert.Equal(514, terms.Payment);
    }

    [Fact]
    public void Apr_reprices_new_quotes_and_existing_contract_keeps_its_agreed_rate_after_save()
    {
        var sim = Lender();
        var car = AddUsedCar(sim);
        InventoryTests.Run(sim, new SetStoreLoanAprCommand(0.24));
        var agreed = StoreLoans.Quote(sim, car.StickerPrice);
        double rate = 0.24 * StoreLoans.DaysBetweenPayments / (12 * sim.Calendar.DaysPerMonth);
        long principal = agreed.Price - agreed.DownPayment;
        Assert.Equal((long)Math.Round(principal * StoreLoans.Payments * rate / (1 - Math.Pow(1 + rate, -StoreLoans.Payments))), agreed.Financed);
        Assert.True(StoreLoans.EffectiveAskingPrice(sim, car.StickerPrice, agreed) < car.StickerPrice);

        var buyer = Borrower(sim, CreditGrade.Shaky);
        buyer.Customer!.AgreedLoan = agreed;
        InventoryTests.Run(sim, new SetStoreLoanAprCommand(0));
        Assert.Equal(principal, StoreLoans.Quote(sim, car.StickerPrice).Financed);
        var loan = sim.CompleteLoanSale(buyer, car, 0);

        var restored = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(0d, restored.State.Rules.StoreLoanApr);
        var savedLoan = Assert.Single(restored.Loans);
        Assert.Equal((agreed.Price, agreed.Financed, agreed.Apr), (savedLoan.SalePrice!.Value, savedLoan.Financed, savedLoan.Apr!.Value));
        Assert.Equal(agreed.Total, sim.Ledger.Disposals[^1].Price);
        Assert.Equal(agreed.Payment, loan.NextPayment);
    }

    [Theory]
    [InlineData(-0.001)]
    [InlineData(StoreLoans.MaxApr + 1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Store_loan_apr_rejects_invalid_values(double apr)
    {
        var sim = Lender();
        Assert.False(new SetStoreLoanAprCommand(apr).Execute(sim).Succeeded);
        Assert.Null(sim.State.Rules.StoreLoanApr);
    }

    [Fact]
    public void Predatory_store_loan_apr_is_allowed_turns_away_most_buyers_but_some_suckers_bite_with_higher_default_risk()
    {
        var sim = Lender(weakest: CreditGrade.Bad, down: 10);
        var car = AddUsedCar(sim);
        Assert.True(new SetStoreLoanAprCommand(5.0).Execute(sim).Succeeded); // 500% APR

        var terms = StoreLoans.Quote(sim, car.StickerPrice);
        Assert.Equal(5.0, terms.Apr);
        Assert.True(terms.Financed > terms.Price - terms.DownPayment);

        // Most buyers walk away at 500% APR, while a small pool of naive/desperate shoppers still fall for it.
        int accepted = 0;
        for (int i = 0; i < 400; i++)
        {
            var shopper = CustomerSystem.Spawn(sim, loanBuyer: true)!;
            CustomerSystem.Evaluate(sim, shopper, shopper.Customer!, car);
            if (shopper.Customer!.Shortlist.Any(s => s.CarId == car.Id))
            {
                accepted++;
            }
        }

        Assert.InRange(accepted, 1, 180);

        // Default risk increases significantly vs legacy rates, and insane APRs round-trip cleanly.
        Assert.True(terms.StopChanceFor(CreditGrade.Bad) > StoreLoans.StopChance(CreditGrade.Bad, 0.1));
        Assert.True(new SetStoreLoanAprCommand(50.0).Execute(sim).Succeeded); // 5,000% APR
        var restored = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(50.0, restored.State.Rules.StoreLoanApr);
    }

    [Fact]
    public void Version_34_store_loans_keep_their_original_payments()
    {
        var sim = Lender();
        var loan = SellOne(sim, out _);
        var save = sim.CreateSave();
        var legacy = save with
        {
            Version = 34,
            Extra = save.Extra with
            {
                Loans = save.Extra.Loans.Select(entry => entry with { SalePrice = null, Apr = null }).ToArray(),
            },
        };

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(legacy)));
        Assert.Null(loaded.State.Rules.StoreLoanApr);
        Assert.Equal(StoreLoans.TermsFor(3_250, 20).Financed, StoreLoans.Quote(loaded, 3_250).Financed);
        Assert.Equal(loan.NextPayment, Assert.Single(loaded.Loans).NextPayment);
    }

    [Fact]
    public void The_share_of_shoppers_who_qualify_matches_the_shoppers_who_walk_in()
    {
        var rng = TestContent.NewGame(seed: 3).State.Random;
        var shoppers = Enumerable.Range(0, 100_000).Select(_ => StoreLoans.DrawBuyer(rng)).ToList();
        foreach (var weakest in Enum.GetValues<CreditGrade>())
        {
            foreach (int down in new[] { StoreLoans.MinDownPercent, 15, 20, 25, 35, StoreLoans.MaxShopperDownPercent })
            {
                double seen = shoppers.Count(s => s.Credit <= weakest && s.CanPutDown >= down) / (double)shoppers.Count;
                Assert.InRange(StoreLoans.ShareWhoQualify(weakest, down), seen - 0.01, seen + 0.01);
            }
        }

        // Shoppers can cover up to 40% down; higher player-demanded percentages qualify nobody.
        Assert.True(StoreLoans.ShareWhoQualify(CreditGrade.Fair, StoreLoans.MaxShopperDownPercent) > 0);
        Assert.Equal(0, StoreLoans.ShareWhoQualify(CreditGrade.Bad, 55));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public void A_loan_sale_releases_quoted_cash_pays_the_bank_and_sends_the_car_away(int downPercent)
    {
        var sim = Lender(down: downPercent);
        var car = AddUsedCar(sim);
        long cash = sim.Ledger.Cash, floored = sim.Ledger.FloorplanBalance, owed = car.FloorplanOwed;
        var terms = StoreLoans.TermsFor(car.StickerPrice, downPercent);

        var loan = sim.CompleteLoanSale(Borrower(sim, CreditGrade.Shaky), car, 0);

        Assert.Equal(cash + terms.DownPayment - owed, sim.Ledger.Cash);
        Assert.Equal(sim.Ledger.Cash - cash, terms.CashAfterPayoff(owed));
        Assert.Equal(floored - owed, sim.Ledger.FloorplanBalance);
        Assert.Null(sim.FindCar(car.Id));
        Assert.True(sim.State.LoanCars.ContainsKey(car.Id));
        Assert.Equal(terms.Financed, loan.Owed);
        Assert.Equal(sim.Today + 4, loan.NextDueDay);
        var sale = sim.Ledger.Disposals[^1];
        Assert.Equal(DisposalKind.Retail, sale.Kind);
        Assert.Equal(terms.Total, sale.Price);
    }

    [Fact]
    public void A_buyer_who_keeps_paying_pays_six_times_four_days_apart()
    {
        // Whether a buyer stops is drawn as payments fall due, so look for a career where this one doesn't.
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var sim = TestContent.NewGame(seed);
            sim.State.Rules.MinSaleCondition = 0;
            InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Fair, StoreLoans.MaxShopperDownPercent));
            var loan = SellOne(sim, out var car);
            var events = Days(sim, 24);
            if (loan.Status != LoanStatus.PaidOff) continue;

            var paid = sim.Ledger.Entries.Where(e => e.Category == LedgerCategory.LoanPayments).ToList();
            Assert.Equal(6, paid.Count);
            Assert.Equal(Enumerable.Range(1, 6).Select(n => loan.SoldDay + n * 4), paid.Select(e => e.DayIndex));
            Assert.Equal(loan.Financed, paid.Sum(e => e.Amount));
            Assert.Equal(0, loan.Owed);
            Assert.False(sim.State.LoanCars.ContainsKey(car.Id));
            Assert.Contains(events, e => e is LoanPaidOff);
            return;
        }

        Assert.Fail("No buyer in twenty careers paid a loan off.");
    }

    [Fact]
    public void A_new_car_that_comes_back_is_a_used_car()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var sim = TestContent.NewGame(seed);
            InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));
            var car = AddUsedCar(sim);
            car.IsFactoryNew = true;
            car.ArbitrationUntilDay = sim.Today + 30;
            sim.State.Rules.OwnsTowTruck = true;
            var loan = sim.CompleteLoanSale(Borrower(sim, CreditGrade.Bad), car, 0);
            loan.Stopped = true;
            Days(sim, 8);
            if (loan.Status != LoanStatus.Repossessed) continue;

            Assert.False(car.IsFactoryNew);
            Assert.Equal(0, car.ArbitrationUntilDay);
            return;
        }

        Assert.Fail("No car came back in twenty careers.");
    }

    [Fact]
    public void A_repossessed_car_does_not_show_new_damage_until_someone_looks()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var sim = TestContent.NewGame(seed);
            sim.State.Rules.MinSaleCondition = 0;
            InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));
            var car = AddUsedCar(sim);
            // Looked over before the sale: most parts fine, one already known to be bad.
            foreach (var part in car.Parts)
            {
                part.ReplaceWith(PartQualityTier.Oem, 70, car.ActualMileage, curesQuirk: false);
            }

            car.Part(PartId.Battery).ReplaceWith(PartQualityTier.Oem, 20, car.ActualMileage, curesQuirk: false);
            sim.State.Rules.OwnsTowTruck = true;
            var loan = sim.CompleteLoanSale(Borrower(sim, CreditGrade.Bad), car, 0);
            loan.Stopped = true;
            Days(sim, 8);
            if (loan.Status != LoanStatus.Repossessed) continue;

            Assert.Contains(car.Parts, p => p.FaultState is PartFaultState.Failing or PartFaultState.Failed
                && p != car.Part(PartId.Battery));
            Assert.Equal(PartId.Battery, Assert.Single(Enumerable.Range(0, VehicleComponentCatalog.PartCount)
                .Select(i => (PartId)i), id => DiagnosticEngine.IsKnownBad(car.Part(id))));
            Assert.DoesNotContain(car.Parts, p => p != car.Part(PartId.Battery) && p.Knowledge != PartKnowledge.Unknown);
            return;
        }

        Assert.Fail("No car came back in twenty careers.");
    }

    [Fact]
    public void A_loan_that_goes_bad_does_not_count_as_another_car()
    {
        var sim = Lender();
        foreach (var other in sim.Cars.Values.ToList())
        {
            sim.State.MutableCars.Remove(other.Id);
        }

        var loan = SellOne(sim, out _);
        SellOne(sim, out _);
        sim.WriteOff(loan, loan.Owed, string.Empty);
        Goals.Check(sim);

        // Two cars sold through the store plus one write-off record; write-off reduces sales profit without duplicating car count.
        Assert.Equal(2, sim.Ledger.Disposals.Count(d => d.Kind != DisposalKind.WriteOff));
        Assert.Single(sim.Ledger.Disposals, d => d.Kind == DisposalKind.WriteOff);
        Assert.True(Goals.SalesProfit(sim) < sim.Ledger.Disposals.Where(d => d.Kind == DisposalKind.Retail).Sum(d => d.Profit));
    }

    [Fact]
    public void Two_missed_payments_bring_a_repossession()
    {
        int back = 0, gone = 0;
        for (ulong seed = 1; seed <= 20 && (back == 0 || gone == 0); seed++)
        {
            var sim = TestContent.NewGame(seed);
            sim.State.Rules.MinSaleCondition = 0;
            InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));
            var loan = SellOne(sim, out var car, CreditGrade.Bad);
            loan.Stopped = true;
            int condition = car.Condition;

            var events = Days(sim, 4);
            Assert.Equal(1, loan.PaymentsMissed);
            Assert.Contains(events, e => e is LoanPaymentMissed);
            Assert.Equal(LoanStatus.Open, loan.Status);

            events = Days(sim, 4);
            // A tow company has been sent, and takes a couple of days.
            Assert.Equal(LoanStatus.Towing, loan.Status);
            Assert.Contains(events, e => e is CarTowDispatched);
            Assert.True(sim.State.LoanCars.ContainsKey(car.Id));
            Assert.InRange(loan.PickupDay - sim.Today, 1, StoreLoans.HiredTowDays);
            events.AddRange(Days(sim, StoreLoans.HiredTowDays + 1));
            Assert.False(sim.State.LoanCars.ContainsKey(car.Id));
            Assert.Contains(sim.Ledger.Entries, e => e.Category == LedgerCategory.Repossession && e.Amount == -StoreLoans.RepossessionFee);
            var writeOff = sim.Ledger.Disposals[^1];
            Assert.Equal(DisposalKind.WriteOff, writeOff.Kind);
            Assert.Equal(loan.Financed - loan.Collected, writeOff.Invested);
            if (loan.Status == LoanStatus.Repossessed)
            {
                back++;
                var returned = sim.FindCar(car.Id)!;
                Assert.True(returned.Condition < condition);
                Assert.Equal(0, returned.FloorplanOwed);
                Assert.Equal(writeOff.Price, returned.PurchaseCost);
                Assert.Equal(ShopCheck.None, returned.ShopChecked);
                Assert.Contains(events, e => e is CarRepossessed);
            }
            else
            {
                gone++;
                Assert.Equal(LoanStatus.Lost, loan.Status);
                Assert.Null(sim.FindCar(car.Id));
                Assert.Equal(0, writeOff.Price);
                Assert.Contains(events, e => e is LoanCarLost);
            }
        }

        Assert.True(back > 0 && gone > 0, $"{back} came back and {gone} didn't.");
    }

    [Fact]
    public void The_store_turns_away_buyers_outside_its_terms()
    {
        var sim = Lender(CreditGrade.Shaky, 20);
        var car = AddUsedCar(sim);

        Assert.Equal("Turned down for credit", StoreLoans.WhyNot(sim, Borrower(sim, CreditGrade.Bad).Customer!, car));
        Assert.Equal("Couldn't make the down payment", StoreLoans.WhyNot(sim, Borrower(sim, CreditGrade.Fair, 19).Customer!, car));
        Assert.Null(StoreLoans.WhyNot(sim, Borrower(sim, CreditGrade.Shaky, 20).Customer!, car));

        sim.Pay(LedgerCategory.Other, sim.Ledger.Cash - 10, "Spent");
        Assert.Equal("Not enough cash to lend", StoreLoans.WhyNot(sim, Borrower(sim, CreditGrade.Fair).Customer!, car));

        InventoryTests.Run(sim, new SetLendingPolicyCommand(false, CreditGrade.Bad, 10));
        Assert.Equal("No store loans on offer", StoreLoans.WhyNot(sim, Borrower(sim, CreditGrade.Fair).Customer!, car));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void The_down_payment_has_limits(int percent)
    {
        var sim = Lender();

        Assert.False(new SetLendingPolicyCommand(true, CreditGrade.Fair, percent).Execute(sim).Succeeded);
        Assert.Equal(20, sim.State.Rules.MinDownPercent);
        Assert.True(new SetLendingPolicyCommand(true, CreditGrade.Fair, 75).Execute(sim).Succeeded);
        Assert.Equal(75, sim.State.Rules.MinDownPercent);
    }

    [Fact]
    public void A_salesperson_writes_the_loan_without_haggling()
    {
        var (sim, _) = ShopperHelpTests.StoreWithSalesperson();
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));
        int loans = 0;
        for (int attempt = 0; attempt < 8 && loans == 0; attempt++)
        {
            var (shopper, car) = ShopperHelpTests.ShopperDoneLooking(sim);
            shopper.Customer = Borrowing(shopper.Customer!, CreditGrade.Fair);
            shopper.Customer.MutableSeenCars.Add(car.Id);
            shopper.Customer.MutableShortlist.Add(new ShortlistEntry(car.Id, 50_000, 1));
            for (int t = 0; t < SimTime.TicksPerHour * 3 && sim.People.ContainsKey(shopper.Id); t++)
            {
                sim.Tick();
                Assert.Empty(sim.OpenDeals);
            }

            loans = sim.Loans.Count;
        }

        Assert.Equal(1, loans);
    }

    [Fact]
    public void A_shopper_with_bad_credit_is_turned_away_before_a_test_drive()
    {
        var (sim, _) = ShopperHelpTests.StoreWithSalesperson();
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Fair, 10));
        var (shopper, car) = ShopperHelpTests.ShopperDoneLooking(sim);
        shopper.Customer = Borrowing(shopper.Customer!, CreditGrade.Bad);
        shopper.Customer.MutableSeenCars.Add(car.Id);
        shopper.Customer.MutableShortlist.Add(new ShortlistEntry(car.Id, 50_000, 1));
        var events = new List<SimEvent>();
        for (int t = 0; t < SimTime.TicksPerHour * 3 && sim.People.ContainsKey(shopper.Id); t++)
        {
            sim.Tick();
            sim.DrainEvents(events);
            Assert.NotEqual(CarStatus.OnTestDrive, car.Status);
        }

        Assert.Contains(events, e => e is CustomerLeft { Reason: "Turned down for credit" });
        Assert.Empty(sim.Loans);
    }

    private static CustomerMind Borrowing(CustomerMind from, CreditGrade credit) => new()
    {
        Budget = from.Budget, WantedDemographic = null, PatienceMinutes = from.PatienceMinutes, Haggle = from.Haggle,
        CarsToBrowse = 1, Entrance = from.Entrance, State = CustomerState.Looking, GreetedBySalesperson = true,
        Credit = credit, CanPutDown = 40,
    };

    [Fact]
    public void Loan_shoppers_only_come_to_a_store_that_lends()
    {
        int Borrowers(bool lending)
        {
            var sim = CustomerTests.StockedLot();
            sim.State.Rules.LendingEnabled = lending;
            var seen = new HashSet<int>();
            for (int t = 0; t < SimTime.TicksPerDay * 3; t++)
            {
                sim.Tick();
                foreach (var person in sim.People.Values.Where(p => p.Customer?.Credit is not null)) seen.Add(person.Id);
                if (sim.PendingEventCount > 100) sim.DrainEvents([]);
            }

            return seen.Count;
        }

        Assert.Equal(0, Borrowers(false));
        Assert.True(Borrowers(true) > 0);
    }

    [Fact]
    public void Loans_and_the_cars_owed_on_survive_a_save()
    {
        var sim = Lender(CreditGrade.Shaky, 25);
        var loan = SellOne(sim, out var car, CreditGrade.Shaky);
        Days(sim, 4);

        string json = SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));

        Assert.Equal(json, SaveSerializer.Serialize(loaded.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
        Assert.True(loaded.State.Rules.LendingEnabled);
        Assert.Equal(CreditGrade.Shaky, loaded.State.Rules.WeakestCredit);
        Assert.Equal(25, loaded.State.Rules.MinDownPercent);
        var restored = Assert.Single(loaded.Loans);
        Assert.Equal((loan.BuyerName, loan.Owed, loan.PaymentsMade, loan.PaymentsMissed, loan.NextDueDay),
            (restored.BuyerName, restored.Owed, restored.PaymentsMade, restored.PaymentsMissed, restored.NextDueDay));
        Assert.Equal(car.Condition, loaded.State.LoanCars[car.Id].Condition);
    }

    [Fact]
    public void Nothing_down_is_a_loan_the_whole_price_is_borrowed()
    {
        var sim = Lender(CreditGrade.Bad, 20);
        Assert.Equal(0, StoreLoans.MinDownPercent);
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 0));
        Assert.Equal(0, sim.State.Rules.MinDownPercent);
        var car = AddUsedCar(sim);
        long cash = sim.Ledger.Cash, owed = car.FloorplanOwed;

        var loan = sim.CompleteLoanSale(Borrower(sim, CreditGrade.Bad, 10), car, 0);

        Assert.Equal(0, loan.DownPayment);
        Assert.Equal(cash - owed, sim.Ledger.Cash);
        Assert.Equal(1.0, StoreLoans.ShareWhoQualify(CreditGrade.Bad, 0), 3);
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, -1));
        Assert.Equal(0, sim.State.Rules.MinDownPercent);
    }

    [Fact]
    public void A_loan_sale_and_a_repossession_say_which_loan_they_were_and_it_survives_a_save()
    {
        var sim = Lender(CreditGrade.Bad, 20);
        var loan = SellOne(sim, out _, CreditGrade.Bad);
        Assert.Equal(loan.Id, sim.Ledger.Disposals[^1].LoanId);
        StoreLoanTests.RunOut(sim, loan);
        var ending = sim.Ledger.Disposals.Where(d => d.Kind == DisposalKind.WriteOff).ToList();
        if (loan.Status != LoanStatus.PaidOff) Assert.All(ending, d => Assert.Equal(loan.Id, d.LoanId));

        string json = SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
        Assert.Equal(sim.Ledger.Disposals.Select(d => d.LoanId), loaded.Ledger.Disposals.Select(d => d.LoanId));
    }

    [Fact]
    public void A_tow_truck_is_bought_once_and_repossessions_are_cheap_and_immediate()
    {
        var sim = Lender(CreditGrade.Bad, 10);
        long cash = sim.Ledger.Cash;
        Assert.True(new BuyTowTruckCommand().Execute(sim).Succeeded);
        Assert.Equal(cash - StoreLoans.TowTruckPrice, sim.Ledger.Cash);
        Assert.True(sim.State.Rules.OwnsTowTruck);
        Assert.False(new BuyTowTruckCommand().Execute(sim).Succeeded);
        Assert.Equal(cash - StoreLoans.TowTruckPrice, sim.Ledger.Cash);

        var loan = SellOne(sim, out _, CreditGrade.Bad);
        loan.Stopped = true;
        Days(sim, 8);

        Assert.NotEqual(LoanStatus.Towing, loan.Status);
        Assert.NotEqual(LoanStatus.Open, loan.Status);
        Assert.Contains(sim.Ledger.Entries, e => e.Category == LedgerCategory.Repossession && e.Amount == -StoreLoans.OwnTruckFee);
    }

    [Fact]
    public void A_truck_costs_more_than_the_store_can_always_afford()
    {
        var sim = TestContent.NewGame(5);
        sim.Ledger.Post(sim.Clock.Tick, sim.Clock.DayIndex, LedgerCategory.Other, -(sim.Ledger.Cash - 100), "spent");

        Assert.False(new BuyTowTruckCommand().Execute(sim).Succeeded);
        Assert.False(sim.State.Rules.OwnsTowTruck);
    }

    [Fact]
    public void A_truck_pays_for_itself_within_a_dozen_or_so_repossessions()
    {
        Assert.InRange(StoreLoans.TowTruckPrice / (double)(StoreLoans.RepossessionFee - StoreLoans.OwnTruckFee), 5, 15);
    }

    [Fact]
    public void Owned_tow_truck_is_a_real_service_vehicle_with_rough_and_good_options()
    {
        var sim = Lender(CreditGrade.Bad, 10);
        long cash = sim.Ledger.Cash;
        Assert.True(new BuyTowTruckCommand(GoodCondition: false).Execute(sim).Succeeded);
        Assert.Equal(cash - StoreLoans.RoughTowTruckPrice, sim.Ledger.Cash);
        var truck = sim.FindTowTruck();
        Assert.NotNull(truck);
        Assert.True(truck!.IsServiceVehicle);
        Assert.Equal("tow_truck", truck.ServiceRole);
        Assert.False(sim.IsForSale(truck));
        Assert.False(sim.CanPutOnSale(truck));
        Assert.False(new SetStickerPriceCommand(truck.Id, 4_000).Execute(sim).Succeeded);
        Assert.False(new ConsignCarCommand(truck.Id, 0).Execute(sim).Succeeded);
        Assert.InRange(truck.Condition, 25, 65);

        string json = SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
        Assert.Equal(json, SaveSerializer.Serialize(loaded.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
        Assert.NotNull(loaded.FindTowTruck());

        // Selling the truck wholesales it and clears ownership so another can be bought.
        Assert.True(new WholesaleCarCommand(truck.Id).Execute(sim).Succeeded);
        Assert.Null(sim.FindTowTruck());
        Assert.False(sim.State.Rules.OwnsTowTruck);
        Assert.True(new BuyTowTruckCommand(GoodCondition: true).Execute(sim).Succeeded);
        Assert.InRange(sim.FindTowTruck()!.Condition, 70, 95);
    }

    [Fact]
    public void Tow_truck_dispatches_porter_and_falls_back_when_broken_down()
    {
        var sim = Lender(CreditGrade.Bad, 10);
        Assert.True(new BuyTowTruckCommand(GoodCondition: true).Execute(sim).Succeeded);
        var truck = sim.FindTowTruck()!;
        int startMiles = truck.ActualMileage;

        var loan = SellOne(sim, out _, CreditGrade.Bad);
        InventoryTests.Run(sim, new HireCommand(sim.State.Candidates.First(c => c.Role == "porter").Id));
        var porter = sim.Staff.First(s => s.Role == "porter");
        int startMoved = porter.CarsMoved;
        loan.Stopped = true;
        loan.NextDueDay = sim.Today;
        StoreLoans.CollectDaily(sim);
        loan.NextDueDay = sim.Today;
        StoreLoans.CollectDaily(sim);

        Assert.True(truck.ActualMileage > startMiles);
        Assert.Equal(startMoved + 1, porter.CarsMoved);
        Assert.Contains(sim.Ledger.Entries, e => e.Category == LedgerCategory.Repossession && e.Amount == -StoreLoans.OwnTruckFee);

        // If the tow truck breaks down, repossession falls back to the hired tow company.
        truck.BatteryFlat = true;
        Assert.False(sim.CanDispatchTowTruck(out _));
        var loan2 = SellOne(sim, out _, CreditGrade.Bad);
        loan2.Stopped = true;
        loan2.NextDueDay = sim.Today;
        StoreLoans.CollectDaily(sim);
        loan2.NextDueDay = sim.Today;
        StoreLoans.CollectDaily(sim);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        Assert.Equal(LoanStatus.Towing, loan2.Status);
        Assert.Contains(events, e => e is TowTruckUnavailable);
        Assert.Contains(sim.Ledger.Entries, e => e.Category == LedgerCategory.Repossession && e.Amount == -StoreLoans.RepossessionFee);
    }

    [Fact]
    public void Rougher_borrowers_wreck_more_cars_and_a_tow_in_progress_survives_a_save()
    {
        Assert.True(StoreLoans.RoughHandlingChance(CreditGrade.Fair) < StoreLoans.RoughHandlingChance(CreditGrade.Shaky));
        Assert.True(StoreLoans.RoughHandlingChance(CreditGrade.Shaky) < StoreLoans.RoughHandlingChance(CreditGrade.Bad));

        for (ulong seed = 1; seed <= 30; seed++)
        {
            var sim = TestContent.NewGame(seed);
            sim.State.Rules.MinSaleCondition = 0;
            InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));
            var loan = SellOne(sim, out var car, CreditGrade.Bad);
            loan.Stopped = true;
            Days(sim, 8);
            if (loan.Status != LoanStatus.Towing) continue;

            string json = SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
            var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
            Assert.Equal(json, SaveSerializer.Serialize(loaded.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
            var towing = Assert.Single(loaded.Loans);
            Assert.Equal((LoanStatus.Towing, loan.PickupDay, loan.Owed), (towing.Status, towing.PickupDay, towing.Owed));
            Days(loaded, 4);
            Assert.NotEqual(LoanStatus.Towing, towing.Status);
            return;
        }

        Assert.Fail("No loan was being towed in thirty careers.");
    }

    /// <summary>A used car a typical shopper could be looking at, bought at auction price on the car loan.</summary>
    internal static Car AddUsedCar(Simulation sim)
    {
        Car car;
        do
        {
            car = CarFactory.Create(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), sim.Clock.CurrentDate.Year);
        }
        while (sim.Guide.Retail(car) > sim.TypicalBuyerBudget);

        sim.AcquireCar(car, sim.Guide.AuctionWholesale(car), "auction");
        return car;
    }

    internal static Person Borrower(Simulation sim, CreditGrade credit, int canPutDown = 40)
    {
        var door = new Grid.TileCoord(sim.World.LotBounds.X + 1, sim.World.LotBounds.Bottom);
        var person = sim.AddPerson(PersonKind.Customer, door.Center);
        person.Customer = new CustomerMind
        {
            Budget = 5_000,
            WantedDemographic = null,
            PatienceMinutes = 60,
            Haggle = HaggleStyle.Normal,
            CarsToBrowse = 3,
            Entrance = door,
            Credit = credit,
            CreditScore = StoreLoans.DefaultScoreFor(credit),
            CanPutDown = canPutDown,
        };
        return person;
    }

    /// <summary>Runs one loan to its end, a due date at a time, and returns the value of any car that came back.</summary>
    internal static long RunOut(Simulation sim, StoreLoan loan)
    {
        while (loan.Status is LoanStatus.Open or LoanStatus.Towing)
        {
            loan.NextDueDay = sim.Today;
            loan.PickupDay = Math.Min(loan.PickupDay, sim.Today);
            StoreLoans.CollectDaily(sim);
        }

        return loan.Status == LoanStatus.Repossessed ? sim.FindCar(loan.CarId)!.PurchaseCost : 0;
    }
}
