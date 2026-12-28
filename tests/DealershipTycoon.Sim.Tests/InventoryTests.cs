using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class InventoryTests
{
    internal static List<SimEvent> Run(Simulation sim, params ISimCommand[] commands)
    {
        foreach (var command in commands)
        {
            sim.Commands.Enqueue(command);
        }

        sim.ProcessCommands();
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        return events;
    }

    internal static void AddStalls(Simulation sim, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var events = Run(sim, new PlaceStallCommand(0, new TileCoord(10 + i * 3, 29), GridRotation.R180));
            Assert.Empty(events.OfType<CommandRejected>());
        }
    }

    /// <summary>Wins a lot by bidding well over the rivals.</summary>
    internal static Car BuyCar(Simulation sim, int lotIndex = 0)
    {
        var lot = sim.State.Auction.Lots.Where(l => l.Status == LotStatus.Open).ElementAt(lotIndex);
        var events = Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid + 500));
        Assert.Contains(events, e => e is AuctionWon);
        return sim.FindCar(lot.CarId)!;
    }

    [Fact]
    public void A_car_counts_as_priced_high_once_its_asking_price_passes_the_guide_by_over_twelve_percent()
    {
        var sim = CustomerTests.StockedLot(cars: 1);
        var car = sim.Cars.Values.Single();
        long guide = sim.Guide.Retail(car);

        car.StickerPrice = guide + guide / 10;
        Assert.False(sim.Guide.IsPricedHigh(car));

        car.StickerPrice = guide + guide / 5;
        Assert.True(sim.Guide.IsPricedHigh(car));
    }

    [Fact]
    public void New_game_posts_an_auction_list_of_plausible_1985_cars()
    {
        var sim = TestContent.NewGame();
        var lots = sim.State.Auction.Lots;

        Assert.Equal(12, lots.Count);
        foreach (var lot in lots)
        {
            var car = sim.FindAnyCar(lot.CarId)!;
            Assert.InRange(car.Year, 1975, 1985);
            Assert.InRange(lot.Grade, 1.0, 5.0);
            Assert.InRange(sim.Guide.Retail(car), 300, 15_000);
            Assert.InRange(lot.RivalTopBid, 100, 12_000);
        }
    }

    [Fact]
    public void Winning_a_bid_pays_one_increment_over_the_rivals_on_the_floorplan()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 2);
        long cash = sim.Ledger.Cash;
        var lot = sim.State.Auction.Lots[0];

        var events = Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid + 1000));

        var won = Assert.Single(events.OfType<AuctionWon>());
        Assert.Equal(Math.Max(lot.OpeningBid, lot.RivalTopBid + AuctionHouse.Step(lot.RivalTopBid)), won.Price);
        Assert.Equal(won.Price, sim.Ledger.FloorplanBalance);
        Assert.Equal(cash - sim.BuyerFeeFor(won.Price), sim.Ledger.Cash);

        var car = sim.FindCar(lot.CarId)!;
        Assert.Equal(CarStatus.OnStall, car.Status);
        Assert.NotEqual(0, car.StallId);
        Assert.True(car.StickerPrice > sim.Guide.Retail(car));
    }

    [Fact]
    public void Losing_a_bid_closes_the_lot()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 1);
        var lot = sim.State.Auction.Lots[0];

        var events = Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid));
        Assert.Single(events.OfType<AuctionLost>());
        Assert.Equal(LotStatus.Lost, lot.Status);

        events = Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid * 2));
        Assert.Single(events.OfType<CommandRejected>());
    }

    [Fact]
    public void You_cant_bid_without_a_parking_space_for_the_car()
    {
        var sim = TestContent.NewGame();
        var lot = sim.State.Auction.Lots[0];

        foreach (ISimCommand bid in new ISimCommand[] { new PlaceBidCommand(lot.Id, 20_000), new StartAuctionCommand(lot.Id) })
        {
            var rejected = Assert.IsType<CommandRejected>(Assert.Single(Run(sim, bid)));
            Assert.Equal(Simulation.NoParkingRoom, rejected.Reason);
        }

        Assert.Equal(LotStatus.Open, lot.Status);
        Assert.Empty(sim.Cars);
        Assert.Null(sim.LiveAuction);
    }

    [Fact]
    public void Bulk_bidding_stops_when_the_spaces_are_full_and_a_car_sent_to_auction_frees_one()
    {
        var sim = TestContent.NewGame();
        sim.State.Rules.Sandbox = true;
        AddStalls(sim, 2);

        var events = sim.State.Auction.Lots.Take(4).ToList()
            .SelectMany(l => Run(sim, new PlaceBidCommand(l.Id, l.RivalTopBid + 500)))
            .ToList();

        Assert.Equal(2, events.OfType<AuctionWon>().Count());
        Assert.Equal(2, events.OfType<CommandRejected>().Count(r => r.Reason == Simulation.NoParkingRoom));
        Assert.Equal(0, sim.ParkingRoom);
        Assert.Equal(2, sim.State.Auction.Lots.Take(4).Count(l => l.Status == LotStatus.Open));

        Assert.Empty(Run(sim, new ConsignCarCommand(sim.Cars.Values.First().Id, 0)).OfType<CommandRejected>());

        Assert.Equal(1, sim.ParkingRoom);
    }

    [Fact]
    public void A_car_that_takes_the_last_space_during_a_live_sale_stops_your_bidding()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 1);
        Run(sim, new StartAuctionCommand(sim.State.Auction.Lots[0].Id));
        sim.AcquireCar(new Car(sim.State.NewId(), "kaito_matsu", 1980, 60_000, 60, "white", []), 500, "trade-in");

        var events = Run(sim, new AuctionBidCommand());

        Assert.Contains(events.OfType<CommandRejected>(), r => r.Reason == Simulation.NoParkingRoom);
        Assert.False(sim.LiveAuction!.PlayerLeads);
    }

    [Fact]
    public void Car_without_a_free_stall_waits_off_site()
    {
        var sim = TestContent.NewGame();
        var car = new Car(sim.State.NewId(), "kaito_matsu", 1980, 60_000, 60, "white", []);

        sim.AcquireCar(car, 500, "trade-in");
        var events = new List<SimEvent>();
        sim.DrainEvents(events);

        Assert.Contains(events, e => e is CarNeedsStall);
        Assert.Equal(CarStatus.AwaitingStall, car.Status);
    }

    [Fact]
    public void Floorplan_limit_stops_bids()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 1);
        sim.Ledger.FloorplanLimit = 500;
        var lot = sim.State.Auction.Lots.First(l => l.RivalTopBid > 600);

        var events = Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid + 100));

        Assert.Contains("lend you", Assert.IsType<CommandRejected>(Assert.Single(events)).Reason);
        Assert.Equal(LotStatus.Open, lot.Status);
    }

    [Fact]
    public void Cash_outlook_matches_a_week_of_bills_with_a_closed_day_and_a_loan_paydown()
    {
        var sim = CustomerTests.StockedLot(cars: 1);
        StaffTests.BuildStore(sim);
        StaffTests.Hire(sim, "salesperson");
        var car = sim.Cars.Values.Single();
        var stall = sim.World.FindStall(car.StallId)!;
        Run(sim, new BuildEdgesCommand(0, EdgeCoord.Between(
            new TileCoord(stall.Rect.X, stall.Rect.Y),
            new TileCoord(stall.Rect.X + stall.Rect.Width, stall.Rect.Y + stall.Rect.Height)), EdgeKind.Wall));
        Assert.Equal(0, Systems.TheftSystem.RiskFor(sim, car));
        sim.State.Rules.Sandbox = false;
        sim.State.Rules.FreezeMarket = true;
        sim.State.Rules.AutoBuyPrivateCars = false; // Isolate scheduled bills from discretionary purchases.
        car.AcquiredDay = sim.Today - sim.Content.Balance.Floorplan.CurtailmentDays + 1;
        Run(sim, new SetStickerPriceCommand(car.Id, 1_000_000));
        long initialCash = sim.Ledger.Cash;

        var outlook = sim.GetCashOutlook();
        var schedule = sim.UpcomingBills();
        Assert.Equal(sim.NextBillingDay, sim.UpcomingPaydownDay(car));
        Assert.Equal(outlook.LoanPaydowns, schedule[0].LoanPaydowns);
        Assert.Equal(outlook.Interest, schedule.Sum(d => d.Interest));
        Assert.Equal(outlook.Bills, schedule.Sum(d => d.Bills));
        Assert.Equal(outlook.CashAfterBills, schedule[^1].CashAfterBills);

        Assert.Equal(sim.Staff.Single().DailyWage * 6, outlook.Wages);
        Assert.True(outlook.LoanPaydowns > 0);
        Assert.True(outlook.Interest > 0);
        for (int i = 0; i < Economy.CashOutlook.Days * SimTime.TicksPerDay; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
            if ((i + 1) % SimTime.TicksPerDay == 0)
                Assert.Equal(schedule[i / SimTime.TicksPerDay].CashAfterBills, sim.Ledger.Cash);
        }

        Assert.Equal(outlook.Bills, initialCash - sim.Ledger.Cash);
        Assert.Null(sim.UpcomingPaydownDay(car));
    }

    [Fact]
    public void Bills_start_at_unprocessed_midnight_and_include_repeat_installments_on_short_calendars()
    {
        var save = TestContent.NewGame().CreateSave();
        var sim = Simulation.FromSave(TestContent.Database, save with
        {
            Clock = save.Clock with { Tick = SimTime.TicksPerDay, DaysPerMonth = 4 },
        });
        sim.State.Rules.Sandbox = false;
        Economy.BankLoan Loan(int id, int day) => new()
        {
            Id = id, Purpose = Economy.BankLoanPurpose.General, Principal = 150, RemainingBalance = 150,
            Apr = 0, TermPayments = 2, PaymentAmount = 100, OriginatedDay = 0, NextDueDay = day,
        };
        sim.State.MutableBankLoans.Add(Loan(1, sim.Today));
        sim.State.MutableBankLoans.Add(Loan(2, sim.Today + 7));
        var week = sim.UpcomingBills();
        Assert.Equal(new long[] { 100, 0, 0, 0, 50, 0, 0 }, week.Select(d => d.BankLoanPayments));
        Assert.Equal(150, sim.GetCashOutlook().BankLoanPayments);
        Assert.Equal(150, sim.State.BankLoans[0].RemainingBalance);
        sim.Tick();
        Assert.Equal(new long[] { 0, 0, 0, 50, 0, 0, 100 }, sim.UpcomingBills().Select(d => d.BankLoanPayments));
        sim.State.Rules.Sandbox = true;
        Assert.All(sim.UpcomingBills(), day => Assert.Equal(0, day.Bills));
    }

    [Fact]
    public void Midnight_charges_interest_and_curtailment_is_due_later()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 1);
        var car = BuyCar(sim);
        long owed = car.FloorplanOwed;
        car.StickerPrice = 900_000; // nobody buys it before midnight

        // Run to the first midnight.
        while (sim.Clock.DayIndex == 0)
        {
            sim.Tick();
        }

        sim.Tick();
        var events = new List<SimEvent>();
        sim.DrainEvents(events);

        var charges = Assert.Single(events.OfType<DailyCharges>());
        Assert.Equal((long)Math.Round(owed * sim.Content.Balance.Floorplan.DailyInterestRate), charges.Interest);
        Assert.True(charges.Upkeep > 0);
        Assert.Equal(charges.Interest, car.InterestPaid);

        // Jump the car's age past the curtailment date.
        car.AcquiredDay = sim.Today - sim.Content.Balance.Floorplan.CurtailmentDays;
        RunToNextMidnight(sim);
        Assert.True(car.CurtailmentPaid);
        Assert.True(car.FloorplanOwed < owed);
        Assert.Equal(car.FloorplanOwed, sim.Ledger.FloorplanBalance);
    }

    [Fact]
    public void Wholesale_pays_off_the_floorplan_and_frees_the_stall()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 1);
        var car = BuyCar(sim);
        var stall = sim.World.FindStall(car.StallId)!;
        long cash = sim.Ledger.Cash;
        long wholesale = sim.Guide.Wholesale(car);

        var events = Run(sim, new WholesaleCarCommand(car.Id));

        var sold = Assert.Single(events.OfType<CarWholesaled>());
        Assert.Empty(sim.Cars);
        Assert.Equal(0, sim.Ledger.FloorplanBalance);
        Assert.True(stall.IsFree);
        Assert.Equal(cash + wholesale - car.PurchaseCost, sim.Ledger.Cash);
        Assert.Equal(wholesale - car.PurchaseCost - sim.BuyerFeeFor(car.PurchaseCost), sold.Profit);
    }

    [Fact]
    public void Moving_without_a_porter_is_instant_and_needs_a_free_stall()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 3);
        var a = BuyCar(sim, 0);
        var b = BuyCar(sim, 0);
        var empty = sim.World.Ground.Stalls.Single(s => s.IsFree);

        Assert.Contains(Run(sim, new MoveCarCommand(a.Id, b.StallId)), e => e is CommandRejected);
        Run(sim, new MoveCarCommand(a.Id, empty.Id));

        Assert.Equal(empty.Id, a.StallId);
        Assert.Equal(a.Id, empty.CarId);
        Assert.Equal(1, sim.World.Ground.Stalls.Count(s => s.IsFree));
    }

    [Fact]
    public void Pricing_tools_set_stickers()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 1);
        var car = BuyCar(sim);

        Run(sim, new SetStickerPriceCommand(car.Id, 4995));
        Assert.Equal(4995, car.StickerPrice);

        Run(sim, new PriceAllAtGuideCommand(0));
        Assert.Equal(MarketGuide.StickerFor(sim.Guide.Retail(car), 0), car.StickerPrice);
        Assert.EndsWith("95", car.StickerPrice.ToString());
    }

    [Fact]
    public void Guide_values_newer_cleaner_cars_higher()
    {
        var sim = TestContent.NewGame();
        var older = new Car(1, "kaito_matsu", 1980, 60_000, 60, "white", []);
        var newer = new Car(2, "kaito_matsu", 1984, 15_000, 85, "white", []);
        var withKnownDefect = new Car(3, "kaito_matsu", 1984, 15_000, 85, "white", [new CarDefect("slipping_transmission", true)]);

        Assert.True(sim.Guide.Retail(newer) > sim.Guide.Retail(older));
        Assert.True(sim.Guide.Retail(withKnownDefect) < sim.Guide.Retail(newer));
        Assert.True(sim.Guide.Wholesale(newer) < sim.Guide.Retail(newer));
    }

    [Fact]
    public void A_new_auction_list_comes_out_semi_monthly()
    {
        var sim = TestContent.NewGame();
        var firstIds = sim.State.Auction.Lots.Select(l => l.Id).ToList();

        // Day 4 is short-month Day 5/8 (mid-month auction), and Day 8 is next month's Day 1/8.
        for (int i = 0; i < SimTime.TicksPerDay * 4; i++)
        {
            sim.Tick();
        }

        Assert.Equal(4, sim.State.Auction.ListDay);
        var midMonthIds = sim.State.Auction.Lots.Select(l => l.Id).ToList();
        Assert.DoesNotContain(sim.State.Auction.Lots, l => firstIds.Contains(l.Id));

        for (int i = 0; i < SimTime.TicksPerDay * 4; i++)
        {
            sim.Tick();
        }

        Assert.Equal(8, sim.State.Auction.ListDay);
        Assert.DoesNotContain(sim.State.Auction.Lots, l => midMonthIds.Contains(l.Id));
    }

    [Fact]
    public void Ten_days_of_negative_cash_warn_and_thirty_bankrupt()
    {
        var sim = TestContent.NewGame();
        sim.Ledger.Post(0, 0, Economy.LedgerCategory.Other, -sim.Ledger.Cash - 1000, "test: overdraw");
        var events = new List<SimEvent>();
        for (int day = 0; day < 31; day++)
        {
            RunToNextMidnight(sim, events);
        }

        Assert.Contains(events, e => e is CashNegative { Days: 1 });
        Assert.Single(events.OfType<WentBankrupt>());
        Assert.True(sim.State.Rules.Bankrupt);
    }

    [Fact]
    public void Cars_and_auction_survive_save_and_load()
    {
        var sim = TestContent.NewGame();
        AddStalls(sim, 1);
        var car = BuyCar(sim);
        sim.AcquireCar(new Car(sim.State.NewId(), "kaito_matsu", 1980, 60_000, 60, "white", []), 500, "trade-in"); // no stall left: waits off-site

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        Assert.Equal(2, loaded.Cars.Count);
        var again = loaded.FindCar(car.Id)!;
        Assert.Equal(car.StickerPrice, again.StickerPrice);
        Assert.Equal(car.Defects.Count, again.Defects.Count);
        Assert.Equal(CarStatus.OnStall, again.Status);
        Assert.Equal(again.Id, loaded.World.FindStall(again.StallId)!.CarId);
        Assert.Equal(sim.State.Auction.Lots.Select(l => (l.Id, l.Status)), loaded.State.Auction.Lots.Select(l => (l.Id, l.Status)));
        Assert.Equal(sim.Ledger.FloorplanBalance, loaded.Ledger.FloorplanBalance);
    }

    internal static void RunToNextMidnight(Simulation sim, List<SimEvent>? events = null)
    {
        int day = sim.Clock.DayIndex;
        while (sim.Clock.DayIndex == day)
        {
            sim.Tick();
        }

        sim.Tick(); // the midnight tick runs the daily system
        if (events is not null)
        {
            sim.DrainEvents(events);
        }
        else
        {
            sim.DrainEvents([]);
        }
    }
}
