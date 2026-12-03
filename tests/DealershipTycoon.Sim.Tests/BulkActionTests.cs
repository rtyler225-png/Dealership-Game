using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class BulkActionTests
{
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
        Assert.Contains(finished.Skipped, s => s.Id == cars[0].Id && s.Reason.Contains("already in recon"));
        Assert.Contains(finished.Skipped, s => s.Id == cars[1].Id && s.Reason.Contains("approve"));
        Assert.Equal(2, events.OfType<ReconQueued>().Count());
        Assert.DoesNotContain(events, e => e is CommandRejected);
        Assert.All(cars.Skip(2), c => Assert.Equal(CarStatus.InRecon, c.Status));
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
        Assert.False(new PriceCarsAtGuideCommand([cars[0].Id], 5).Execute(sim).Succeeded);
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
        Assert.False(new PlaceBidsCommand([1], 5).Execute(TestContent.NewGame()).Succeeded);
    }
}
