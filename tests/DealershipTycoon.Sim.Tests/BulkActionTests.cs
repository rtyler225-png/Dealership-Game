using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class BulkActionTests
{
    [Fact]
    public void Repair_batch_fits_high_advantage_first_skipping_losses_and_expensive_jobs()
    {
        static RepairBatchQuote Job(int id, long cost, long gain) => new(id, cost, cost, gain, 0, "");
        RepairBatchQuote[] jobs = [Job(1, 250, 10), Job(2, 500, 30), Job(3, 80, 5), Job(4, 400, 20), Job(5, 1, -1)];
        Assert.Equal(new[] { 4, 3 }, RepairBatchQuote.Fit(jobs, 490).Select(q => q.CarId));
    }

    [Fact]
    public void Repair_batch_validates_every_quote_against_cash_and_limits_before_any_approval()
    {
        var sim = CustomerTests.StockedLot(3);
        sim.State.Rules.Sandbox = false;
        var cars = sim.Cars.Values.ToArray();
        foreach (var car in cars)
        {
            var plan = car.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
            plan.MutableItems.Add(new ReconPlanItem(PartId.Tires, RepairTier.Oem, 400, 1, 0));
            plan.MutableItems.Add(new ReconPlanItem(PartId.Battery, RepairTier.Skip, 200, 1, 0));
        }
        long cash = sim.Ledger.Cash;
        long clean = (long)sim.Content.Balance.Staff.DetailCost;
        var rows = cars.Take(2).Select(c => RepairBatchQuote.For(sim, c.Id)!).ToArray();
        Assert.Equal(400 + clean, rows[0].Estimate);
        Assert.Equal(500 + clean, rows[0].Ceiling);
        long cap = rows.Sum(q => q.Ceiling);
        Assert.True(cash > cap);
        Assert.False(new ApproveQuotedRepairsCommand(rows, cap - 1, 0).Execute(sim).Succeeded);
        Assert.False(new ApproveQuotedRepairsCommand(rows, cap, cash - cap + 1).Execute(sim).Succeeded);
        var approve = new ApproveQuotedRepairsCommand(rows, cap, cash - cap);
        var item = cars[1].ActiveReconPlan!.Items[0];
        item.Tier = RepairTier.Salvage;
        Assert.False(approve.Execute(sim).Succeeded);
        item.Tier = RepairTier.Oem;
        Assert.All(cars, c => Assert.True(c.ActiveReconPlan!.AwaitingApproval));
        Assert.True(approve.Execute(sim).Succeeded);
        Assert.All(cars.Take(2), c => Assert.False(c.ActiveReconPlan!.AwaitingApproval));
        Assert.True(cars[2].ActiveReconPlan!.AwaitingApproval);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.False(approve.Execute(sim).Succeeded);
    }

    private static Simulation Demo()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        sim.DrainEvents([]);
        return sim;
    }

    private static List<SimEvent> Drain(Simulation sim)
    {
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        return events;
    }

    [Fact]
    public void Bulk_move_uses_only_initially_empty_matching_spaces_and_skips_unavailable_cars()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(4).ToArray();
        var free = sim.World.Ground.Stalls.Where(s => s.IsFree).ToArray();
        Assert.True(free.Length >= 4);
        var first = free[1];
        var next = free[0];
        free[2].ReservedForCarId = cars[3].Id;
        foreach (var space in free.Skip(3)) space.Role = StallRole.DeliveryDropoff;
        cars[0].Status = CarStatus.InRecon;
        int thirdSource = cars[3].StallId;

        var events = InventoryTests.Run(sim, new MoveCarsCommand(
            [cars[0].Id, cars[1].Id, cars[1].Id, cars[2].Id, cars[3].Id], first.Id));

        var summary = Assert.Single(events.OfType<BulkActionFinished>());
        Assert.Equal(BulkAction.Move, summary.Action);
        Assert.Equal(2, summary.Done);
        Assert.Equal(2, summary.Skipped.Count);
        Assert.Contains(summary.Skipped, s => s.Id == cars[0].Id && s.Reason.Contains("in recon"));
        Assert.Contains(summary.Skipped, s => s.Id == cars[3].Id && s.Reason.Contains("No more empty spaces"));
        Assert.Equal(cars[1].Id, first.CarId);
        Assert.Equal(cars[2].Id, next.CarId);
        Assert.Equal(thirdSource, cars[3].StallId);
        Assert.Equal(cars[3].Id, free[2].ReservedForCarId);
    }

    [Fact]
    public void Bulk_move_keeps_the_group_in_place_if_the_anchor_was_taken()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToArray();
        var original = cars.Select(c => c.StallId).ToArray();
        var target = sim.World.Ground.Stalls.First(s => s.IsFree);
        target.ReservedForCarId = cars[0].Id;

        var events = InventoryTests.Run(sim, new MoveCarsCommand(cars.Select(c => c.Id).ToList(), target.Id));

        var summary = Assert.Single(events.OfType<BulkActionFinished>());
        Assert.Equal(0, summary.Done);
        Assert.Equal(2, summary.Skipped.Count);
        Assert.Equal(original, cars.Select(c => c.StallId));
        Assert.DoesNotContain(events, e => e is CarParked);
    }

    [Fact]
    public void Bulk_move_reserves_distinct_nearby_destinations_for_the_porter()
    {
        var sim = CustomerTests.StockedLot(cars: 2, markup: 0.75);
        StaffTests.Hire(sim, "porter");
        for (int tick = 0; tick < SimTime.TicksPerMinute * 70; tick++) sim.Tick();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToArray();
        Assert.Equal(2, cars.Length);
        var first = sim.World.Ground.Stalls.Last(s => s.IsFree);
        var nearby = sim.World.Ground.Stalls.Where(s => s.IsFree && s.Id != first.Id)
            .OrderBy(s => s.Center.DistanceSquaredTo(first.Center)).ThenBy(s => s.Id).First();

        var events = InventoryTests.Run(sim, new MoveCarsCommand(cars.Select(c => c.Id).ToList(), first.Id));

        Assert.Equal(2, Assert.Single(events.OfType<BulkActionFinished>()).Done);
        Assert.Equal(cars[0].Id, first.ReservedForCarId);
        Assert.Equal(cars[1].Id, nearby.ReservedForCarId);
        Assert.All(cars, car => Assert.Equal(CarStatus.Moving, car.Status));
        for (int tick = 0; tick < SimTime.TicksPerHour * 3 && cars.Any(c => c.Status == CarStatus.Moving); tick++) sim.Tick();
        Assert.Equal(cars[0].Id, first.CarId);
        Assert.Equal(cars[1].Id, nearby.CarId);
        Assert.Equal(0, first.ReservedForCarId);
        Assert.Equal(0, nearby.ReservedForCarId);
    }

    [Fact]
    public void Fix_up_queues_every_car_that_can_go_and_says_why_the_rest_were_skipped()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(4).ToList();
        Assert.Equal(4, cars.Count);
        Assert.True(new SendToReconCommand(cars[0].Id).Execute(sim).Succeeded); // already in the shop
        cars[1].ActiveReconPlan = new ReconPlan { AwaitingApproval = true };  // waiting on the player
        Drain(sim);

        var ids = cars.Select(c => c.Id).Append(cars[2].Id).ToList(); // a duplicate is ignored
        Assert.True(new SendCarsToReconCommand(ids).Execute(sim).Succeeded);

        var events = Drain(sim);
        Assert.IsType<BulkActionStarted>(events.First());
        var finished = Assert.IsType<BulkActionFinished>(events.Last());
        Assert.Equal(BulkAction.Recon, finished.Action);
        Assert.Equal(2, finished.Done);
        Assert.Equal(2, finished.Skipped.Count);
        Assert.Contains(finished.Skipped, s => s.Id == cars[0].Id && s.Reason.Contains("already in line"));
        Assert.Contains(finished.Skipped, s => s.Id == cars[1].Id && s.Reason.Contains("approve"));
        Assert.Equal(2, events.OfType<ReconQueued>().Count());
        Assert.DoesNotContain(events, e => e is CommandRejected);
        Assert.All(cars.Skip(2), c => Assert.Contains(c.Id, sim.State.ReconQueue));
    }

    [Fact]
    public void Approve_repairs_approves_only_the_plans_waiting_for_an_ok()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Take(3).ToList();
        cars[0].ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        cars[1].ActiveReconPlan = new ReconPlan { AwaitingApproval = true };

        new ApproveReconPlansCommand(cars.Select(c => c.Id).ToList()).Execute(sim);

        var finished = Drain(sim).OfType<BulkActionFinished>().Single();
        Assert.Equal(2, finished.Done);
        Assert.Equal(cars[2].Id, Assert.Single(finished.Skipped).Id);
        Assert.False(cars[0].ActiveReconPlan!.AwaitingApproval);
        Assert.Contains(cars[1].Id, sim.State.ReconQueue);
    }

    [Fact]
    public void Price_at_guide_reprices_only_the_picked_cars()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Take(3).ToList();
        foreach (var car in cars)
        {
            car.StickerPrice = 1;
        }

        new PriceCarsAtGuideCommand([cars[0].Id, cars[1].Id], 0.08).Execute(sim);

        Assert.Equal(MarketGuide.StickerFor(sim.Guide.Retail(cars[0]), 0.08), cars[0].StickerPrice);
        Assert.True(cars[1].StickerPrice > 1);
        Assert.Equal(1, cars[2].StickerPrice);
        Assert.True(new PriceCarsAtGuideCommand([cars[0].Id], 5).Execute(sim).Succeeded);
        Assert.False(new PriceCarsAtGuideCommand([cars[0].Id], 200).Execute(sim).Succeeded);
    }

    [Fact]
    public void Selling_several_to_dealers_removes_them_and_reports_once()
    {
        var sim = Demo();
        var ids = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(3).Select(c => c.Id).ToList();
        int before = sim.Cars.Count;

        Assert.True(new WholesaleCarsCommand(ids.Append(999_999).ToList()).Execute(sim).Succeeded);

        var events = Drain(sim);
        Assert.Equal(before - 3, sim.Cars.Count);
        Assert.Equal(3, events.OfType<CarWholesaled>().Count());
        var finished = events.OfType<BulkActionFinished>().Single();
        Assert.Equal(3, finished.Done);
        Assert.Equal(999_999, Assert.Single(finished.Skipped).Id);
    }

    [Fact]
    public void Auctioning_several_consigns_each_with_its_auction_value_as_the_minimum()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToList();
        var minimums = cars.ToDictionary(c => c.Id, c => sim.Guide.AuctionWholesale(c));

        new ConsignCarsCommand(cars.Select(c => c.Id).ToList()).Execute(sim);

        var consigned = Drain(sim).OfType<CarConsigned>().ToList();
        Assert.Equal(2, consigned.Count);
        Assert.All(consigned, c => Assert.Equal(minimums[c.CarId], c.Reserve));
    }

    [Fact]
    public void An_empty_pick_is_refused()
    {
        var sim = Demo();
        Assert.False(new SendCarsToReconCommand([]).Execute(sim).Succeeded);
        Assert.DoesNotContain(Drain(sim), e => e is BulkActionStarted);
    }

    [Fact]
    public void Bulk_bids_leave_a_max_bid_on_each_lot_and_report_wins_and_losses()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 6);
        sim.DrainEvents([]);
        var lots = sim.State.Auction.Lots.Where(l => l.Status == LotStatus.Open).Take(4).ToList();
        Assert.Equal(4, lots.Count);

        // 200% of what dealers pay should beat most rooms; a closed lot is skipped.
        var closed = lots[3];
        closed.Status = LotStatus.Lost;
        Assert.True(new PlaceBidsCommand(lots.Select(l => l.Id).ToList(), 2.0).Execute(sim).Succeeded);

        var events = Drain(sim);
        var finished = events.OfType<BulkActionFinished>().Single();
        Assert.Equal(BulkAction.Bid, finished.Action);
        Assert.Equal(3, finished.Done);
        Assert.Equal(closed.Id, Assert.Single(finished.Skipped).Id);
        Assert.Equal(3, events.Count(e => e is AuctionWon or AuctionLost));
        Assert.All(lots.Take(3), l => Assert.NotEqual(LotStatus.Open, l.Status));
        foreach (var won in events.OfType<AuctionWon>())
        {
            long max = PlaceBidsCommand.MaxBidFor(sim.Guide.AuctionWholesale(sim.FindAnyCar(won.CarId)!), 2.0);
            Assert.True(won.Price <= max);
        }
    }

    [Fact]
    public void Bulk_bid_max_is_rounded_to_25_dollars_and_never_under_100()
    {
        Assert.Equal(1_100, PlaceBidsCommand.MaxBidFor(1_000, 1.1));
        Assert.Equal(1_025, PlaceBidsCommand.MaxBidFor(1_030, 1.0));
        Assert.Equal(100, PlaceBidsCommand.MaxBidFor(50, 1.0));
        Assert.True(new PlaceBidsCommand([1], 5).Execute(TestContent.NewGame()).Succeeded);
        Assert.False(new PlaceBidsCommand([1], 200).Execute(TestContent.NewGame()).Succeeded);
    }

    [Theory]
    [InlineData(74, 0)]
    [InlineData(1075, 1000)]
    [InlineData(1100, 1000)]
    [InlineData(1101, 1001)]
    [InlineData(3149, 3000)]
    [InlineData(3151, 3001)]
    [InlineData(6200, 6000)]
    [InlineData(6201, 6001)]
    [InlineData(12000, 10000)]
    public void Batch_budget_respects_fee_steps(long available, long expected)
    {
        var sim = TestContent.NewGame();
        Assert.Equal(expected, PlaceBidsCommand.LimitHammer(sim, 10_000, available));
    }

    private static AuctionLot LotWithRival(Simulation sim, int index, long rival, long opening = 500)
    {
        var original = sim.State.Auction.Lots[index];
        var lot = new AuctionLot(original.Id, original.CarId, original.Grade,
            [new AuctionRival("Dealer", rival, 0.5)], opening);
        sim.State.Auction.MutableLots[index] = lot;
        return lot;
    }

    [Fact]
    public void Auction_reserves_limit_the_fee_band_and_recheck_cash_after_each_win()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 4);
        var first = LotWithRival(sim, 0, 990);
        var second = LotWithRival(sim, 1, 700);
        long cash = sim.Ledger.Cash;
        var batch = new PlaceBidsCommand([first.Id, second.Id], 100, CashReserve: cash - 75);
        Assert.Equal(1000, batch.Quote(sim, first, sim.FindAnyCar(first.CarId)!).Bid);
        Assert.Equal((2, 1, 1075L), batch.Preview(sim));
        Assert.True(batch.Execute(sim).Succeeded);
        Assert.Equal(LotStatus.Won, first.Status);
        Assert.Equal(LotStatus.Open, second.Status);
        Assert.Equal(batch.CashReserve, sim.Ledger.Cash);
        Assert.Equal((0, 0, 0L), batch.Preview(sim));
    }

    [Fact]
    public void Auction_loan_reserve_caps_bids_and_preserves_room_for_later_purchases()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 4);
        var first = LotWithRival(sim, 0, 700);
        var second = LotWithRival(sim, 1, 700);
        var order = new PlaceBidsCommand([first.Id, second.Id], 100, LoanReserve: sim.Ledger.FloorplanAvailable - 1100);
        Assert.Equal(1100, order.Quote(sim, first, sim.FindAnyCar(first.CarId)!).Bid);
        Assert.Equal(2, order.Preview(sim).Wins);
        Assert.True(order.Preview(sim).Ceiling <= 1300);
        Assert.False((order with { LoanReserve = -1 }).Execute(sim).Succeeded);
        Assert.False((order with { CashReserve = -1 }).Execute(sim).Succeeded);
        Assert.True(order.Execute(sim).Succeeded);
        Assert.Equal(725, first.SoldFor);
        Assert.Equal(LotStatus.Open, second.Status);
        Assert.True(sim.Ledger.FloorplanAvailable >= order.LoanReserve);
        Assert.True(new PlaceBidCommand(second.Id, 1000).Execute(sim).Succeeded);
    }

    [Fact]
    public void Only_wins_use_batch_limits_and_unused_money_flows_to_later_lots()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 5);
        var lost = LotWithRival(sim, 0, 20_000);
        var cheap = LotWithRival(sim, 1, 700);
        var expensive = LotWithRival(sim, 2, 1200, 1150);
        var final = LotWithRival(sim, 3, 990);
        var extra = LotWithRival(sim, 4, 700);
        long cash = sim.Ledger.Cash, loan = sim.Ledger.FloorplanBalance;
        var order = new PlaceBidsCommand([lost.Id, cheap.Id, cheap.Id, expensive.Id, final.Id, extra.Id], 100, Budget: 1875);
        Assert.True(order.Execute(sim).Succeeded);
        Assert.Equal(LotStatus.Lost, lost.Status);
        Assert.Equal(725, cheap.SoldFor);
        Assert.Equal(LotStatus.Open, expensive.Status);
        Assert.Equal(1000, final.SoldFor);
        Assert.Equal(LotStatus.Open, extra.Status);
        Assert.Equal(150, cash - sim.Ledger.Cash);
        Assert.Equal(1725, sim.Ledger.FloorplanBalance - loan);
        var report = Assert.Single(Drain(sim).OfType<BulkActionFinished>());
        Assert.Equal(3, report.Done);
        Assert.Equal(2, report.Skipped.Count);
    }

    [Fact]
    public void Purchase_count_follows_display_order_after_losses_and_stops_at_wins()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 4);
        var later = LotWithRival(sim, 0, 700);
        var first = LotWithRival(sim, 1, 750);
        var lost = LotWithRival(sim, 2, 500_000_000);
        Assert.True(new PlaceBidsCommand([lost.Id, first.Id, later.Id], 10, MaxCars: 1).Execute(sim).Succeeded);
        Assert.Equal(LotStatus.Lost, lost.Status);
        Assert.Equal(LotStatus.Won, first.Status);
        Assert.Equal(LotStatus.Open, later.Status);
    }

    [Fact]
    public void Gross_limit_uses_the_public_guide_and_buyer_fee_and_rejects_invalid_limits()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 3);
        int index = sim.State.Auction.MutableLots.FindIndex(l => sim.Guide.Retail(sim.FindAnyCar(l.CarId)!) > 2000);
        var lot = LotWithRival(sim, index, 995);
        var car = sim.FindAnyCar(lot.CarId)!;
        var order = new PlaceBidsCommand([lot.Id], 10, MinimumGross: sim.Guide.Retail(car) - 1075);
        Assert.Equal(1000, order.Quote(sim, lot, car).Bid);
        Assert.Equal(1000, order.Quote(sim, LotWithRival(sim, index, 30_000), car).Bid);
        sim.State.Auction.MutableLots[index] = lot;
        Assert.False((order with { MaxCars = -1 }).Execute(sim).Succeeded);
        Assert.False((order with { Budget = -1 }).Execute(sim).Succeeded);
        Assert.False((order with { MinimumGross = -1 }).Execute(sim).Succeeded);
        Assert.True((order with { MinimumGross = long.MaxValue }).Execute(sim).Succeeded);
        Assert.Equal(LotStatus.Open, lot.Status);
        Assert.True(order.Execute(sim).Succeeded);
        Assert.Equal(LotStatus.Won, lot.Status);
        Assert.Equal(order.MinimumGross, sim.Guide.Retail(car) - car.PurchaseCost - car.AuctionBuyerFee);
    }

    [Fact]
    public void Inspecting_several_lots_charges_each_once_and_skips_ones_already_inspected()
    {
        var sim = TestContent.NewGame();
        sim.DrainEvents([]);
        var lots = sim.State.Auction.Lots.Where(l => l.Status == LotStatus.Open).Take(3).ToList();
        lots[0].Inspected = true;
        long cash = sim.Ledger.Cash;

        new InspectLotsCommand(lots.Select(l => l.Id).ToList()).Execute(sim);

        var events = Drain(sim);
        var finished = events.OfType<BulkActionFinished>().Single();
        Assert.Equal(2, finished.Done);
        Assert.Equal(lots[0].Id, Assert.Single(finished.Skipped).Id);
        Assert.Equal(2, events.OfType<LotInspected>().Count());
        Assert.All(lots, l => Assert.True(l.Inspected));
        Assert.Equal(cash - 2 * sim.Content.Balance.Auction.InspectionCost, sim.Ledger.Cash);
    }

    [Fact]
    public void Jump_starting_several_only_counts_flat_batteries()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Take(3).ToList();
        cars[0].BatteryFlat = true;
        cars[1].BatteryFlat = true;
        cars[2].BatteryFlat = false;

        new JumpStartCarsCommand(cars.Select(c => c.Id).ToList()).Execute(sim);

        var finished = Drain(sim).OfType<BulkActionFinished>().Single();
        Assert.Equal(2, finished.Done);
        Assert.Contains("battery is fine", Assert.Single(finished.Skipped).Reason);
        Assert.All(cars, c => Assert.False(c.BatteryFlat));
    }

    [Fact]
    public void Taking_several_back_from_the_auction_returns_only_consigned_cars()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(3).ToList();
        new ConsignCarsCommand([cars[0].Id, cars[1].Id], NoMinimum: true).Execute(sim);
        Assert.All(cars.Take(2), c => Assert.Equal(CarStatus.Consigned, c.Status));
        Drain(sim);

        new WithdrawConsignmentsCommand(cars.Select(c => c.Id).ToList()).Execute(sim);

        var finished = Drain(sim).OfType<BulkActionFinished>().Single();
        Assert.Equal(2, finished.Done);
        Assert.Equal(cars[2].Id, Assert.Single(finished.Skipped).Id);
        Assert.All(cars.Take(2), c => Assert.NotEqual(CarStatus.Consigned, c.Status));
    }

    [Fact]
    public void Ordering_several_factory_cars_stops_when_the_parking_runs_out()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 8);
        sim.DrainEvents([]);
        var spec = sim.CurrentFactoryLineup().First();
        int free = sim.World.Floors.SelectMany(f => f.Stalls).Count(s => s.IsFree);
        int before = sim.Cars.Count;
        long loanRoom = sim.Ledger.FloorplanAvailable / OrderNewCarCommand.Invoice(spec);
        int expected = (int)Math.Min(free, loanRoom);
        Assert.True(expected > 0, "the scenario should have room for at least one factory car");
        int asked = Math.Min(OrderNewCarsCommand.MaxCount, expected + 2);

        Assert.True(new OrderNewCarsCommand(spec.Id, asked).Execute(sim).Succeeded);

        var finished = Drain(sim).OfType<BulkActionFinished>().Single();
        Assert.Equal(BulkAction.FactoryOrder, finished.Action);
        Assert.Equal(Math.Min(asked, expected), finished.Done);
        Assert.Equal(asked - finished.Done, finished.Skipped.Count);
        Assert.Equal(before + finished.Done, sim.Cars.Count);
        Assert.All(sim.Cars.Values.Skip(before), c => Assert.True(c.IsFactoryNew));
        Assert.False(new OrderNewCarsCommand(spec.Id, 0).Execute(sim).Succeeded);
    }

    [Fact]
    public void Consigned_cars_cannot_be_repriced_and_are_skipped_by_bulk_pricing()
    {
        var sim = Demo();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToList();
        var consigned = cars[0];
        var onLot = cars[1];
        consigned.StickerPrice = 4_321;
        onLot.StickerPrice = 1_234;
        new ConsignCarCommand(consigned.Id, 0).Execute(sim);
        Assert.Equal(CarStatus.Consigned, consigned.Status);
        Drain(sim);

        var single = new SetStickerPriceCommand(consigned.Id, 5_000).Execute(sim);
        Assert.False(single.Succeeded);
        Assert.Equal("It's away at the auction.", single.Error);
        Assert.Equal(4_321, consigned.StickerPrice);

        Assert.True(new PriceAllAtGuideCommand(0.05).Execute(sim).Succeeded);
        Assert.Equal(4_321, consigned.StickerPrice);
        Assert.Equal(MarketGuide.StickerFor(sim.Guide.Retail(onLot), 0.05), onLot.StickerPrice);

        onLot.StickerPrice = 1_500;
        Assert.True(new PriceCarsAtGuideCommand([consigned.Id, onLot.Id], 0.08).Execute(sim).Succeeded);
        var finished = Drain(sim).OfType<BulkActionFinished>().Single();
        Assert.Equal(BulkAction.PriceAtGuide, finished.Action);
        Assert.Equal(1, finished.Done);
        var skipped = Assert.Single(finished.Skipped);
        Assert.Equal(consigned.Id, skipped.Id);
        Assert.Equal("It's away at the auction.", skipped.Reason);
        Assert.Equal(4_321, consigned.StickerPrice);
        Assert.Equal(MarketGuide.StickerFor(sim.Guide.Retail(onLot), 0.08), onLot.StickerPrice);
    }
}
