using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

/// <summary>The live auction: rivals with limits, tells, jump bids, inspections.</summary>
public class AuctionTests
{
    /// <summary>
    /// Runs one lot live. <paramref name="decide"/> looks at the sale each beat and returns how many steps to bid,
    /// or 0 to wait. Returns the events and every mood seen.
    /// </summary>
    private static (List<SimEvent> Events, HashSet<(string Name, RivalMood Mood)> Seen) RunLive(Simulation sim, AuctionLot lot, Func<AuctionRun, int> decide)
    {
        var events = InventoryTests.Run(sim, new StartAuctionCommand(lot.Id));
        Assert.Empty(events.OfType<CommandRejected>());
        var seen = new HashSet<(string, RivalMood)>();
        for (int i = 0; i < 3000 && sim.LiveAuction is { Finished: false } run; i++)
        {
            foreach (var b in run.Bidders)
            {
                seen.Add((b.Rival.Name, b.Mood));
            }

            int steps = run.PlayerLeads ? 0 : decide(run);
            if (steps > 0)
            {
                sim.Commands.Enqueue(new AuctionBidCommand(steps));
            }

            sim.Commands.Enqueue(new AuctionBeatCommand());
            sim.ProcessCommands();
            sim.DrainEvents(events);
        }

        Assert.True(sim.LiveAuction!.Finished);
        return (events, seen);
    }

    [Fact]
    public void Each_lot_has_two_to_four_named_rivals_and_opens_below_their_limits()
    {
        var sim = TestContent.NewGame();
        foreach (var lot in sim.State.Auction.Lots)
        {
            Assert.InRange(lot.Rivals.Count, 2, 4);
            Assert.Equal(lot.Rivals.Count, lot.Rivals.Select(r => r.Name).Distinct().Count());
            Assert.True(lot.OpeningBid < lot.Rivals.Min(r => r.MaxBid), $"opening {lot.OpeningBid} vs lowest limit {lot.Rivals.Min(r => r.MaxBid)}");
        }
    }

    [Fact]
    public void Sitting_on_your_hands_lets_a_rival_buy_it_at_or_below_the_top_limit()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 1);
        var lot = sim.State.Auction.Lots[0];

        var (events, _) = RunLive(sim, lot, _ => 0);

        Assert.Equal(LotStatus.Lost, lot.Status);
        Assert.Contains(lot.SoldTo, lot.Rivals.Select(r => r.Name));
        Assert.InRange(lot.SoldFor, lot.OpeningBid, lot.RivalTopBid);
        Assert.Contains(events, e => e is AuctionLost);
    }

    [Fact]
    public void Outbidding_the_room_wins_the_car_on_the_floorplan_and_rivals_hesitate_before_they_quit()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 2);
        var lot = sim.State.Auction.Lots[1];
        long cash = sim.Ledger.Cash;

        var (events, seen) = RunLive(sim, lot, run => run.NextBid <= lot.RivalTopBid + 1000 ? 1 : 0);

        Assert.Equal(LotStatus.Won, lot.Status);
        Assert.True(lot.SoldFor <= lot.RivalTopBid + AuctionHouse.Step(lot.RivalTopBid), $"paid {lot.SoldFor}, top limit {lot.RivalTopBid}");
        var won = Assert.Single(events.OfType<AuctionWon>());
        Assert.Equal(lot.SoldFor, won.Price);
        Assert.Equal(won.Price, sim.Ledger.FloorplanBalance);
        Assert.Equal(cash - sim.BuyerFeeFor(won.Price), sim.Ledger.Cash);
        var bought = Assert.IsType<Car>(sim.FindCar(lot.CarId));
        Assert.Equal(sim.BuyerFeeFor(won.Price), bought.AuctionBuyerFee);
        Assert.Equal(won.Price + bought.AuctionBuyerFee, bought.TotalInvested);

        // The top rival shows nerves near their limit (they then drop out, or hesitate past the hammer).
        var top = lot.Rivals.MaxBy(r => r.MaxBid)!;
        Assert.Contains((top.Name, RivalMood.Hesitating), seen);
    }

    [Fact]
    public void Reading_the_room_sometimes_wins_below_the_top_rivals_limit()
    {
        // Strategy: bid one step whenever outbid, stop at 97% of the top limit. Hesitant rivals sometimes miss the
        // hammer, and a jump bid near the end can make nervous ones fold.
        int bargains = 0, lots = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var sim = TestContent.NewGame(seed);
            sim.State.Rules.Sandbox = true;
            InventoryTests.Run(sim, new Commands.PaintFloorCommand(0, new Grid.TileRect(8, 20, 40, 15), "asphalt"));
            InventoryTests.AddStalls(sim, sim.State.Auction.Lots.Count);
            foreach (var lot in sim.State.Auction.Lots)
            {
                long stop = (long)(lot.RivalTopBid * 0.97);
                RunLive(sim, lot, run => run.NextBid > stop ? 0
                    : run.Calls >= 1 && run.NextBid < stop * 0.9 ? AuctionBidCommand.JumpSteps
                    : 1);
                lots++;
                if (lot.Status == LotStatus.Won && lot.SoldFor < lot.RivalTopBid)
                {
                    bargains++;
                }
            }
        }

        Assert.True(bargains > 0, $"no bargains in {lots} lots");
        Assert.True(bargains < lots, "every lot was a bargain: rivals are too timid");
    }

    [Fact]
    public void A_new_list_settles_the_car_still_on_the_block()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 1);
        var lot = sim.State.Auction.Lots[0];
        InventoryTests.Run(sim, new StartAuctionCommand(lot.Id), new AuctionBidCommand());

        // Nothing beats the auctioneer's clock here, so days pass with the car still up.
        var firstList = sim.State.Auction.ListDay;
        while (sim.State.Auction.ListDay == firstList)
        {
            sim.Tick();
        }

        Assert.True(sim.LiveAuction!.Finished);
        Assert.NotEqual(LotStatus.Open, lot.Status);
        InventoryTests.Run(sim, new AuctionBeatCommand(), new AuctionPassCommand());
    }

    [Fact]
    public void You_cant_bid_past_your_floorplan_line_or_against_yourself()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 1);
        var lot = sim.State.Auction.Lots[0];
        sim.Ledger.FloorplanBalance = sim.Ledger.FloorplanLimit - (lot.OpeningBid - 100);
        InventoryTests.Run(sim, new StartAuctionCommand(lot.Id));

        var rejected = InventoryTests.Run(sim, new AuctionBidCommand()).OfType<CommandRejected>();
        Assert.Contains("lend you", Assert.Single(rejected).Reason);

        sim.Ledger.FloorplanBalance = 0;
        InventoryTests.Run(sim, new AuctionBidCommand());
        Assert.True(sim.LiveAuction!.PlayerLeads);
        var again = InventoryTests.Run(sim, new AuctionBidCommand()).OfType<CommandRejected>();
        Assert.Contains("high bid", Assert.Single(again).Reason);
    }

    [Fact]
    public void A_max_bid_cannot_win_above_the_entered_limit_even_when_no_rival_bids()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 1);
        var original = sim.State.Auction.Lots[0];
        var lot = new AuctionLot(original.Id, original.CarId, original.Grade, [], openingBid: 2000);
        sim.State.Auction.MutableLots[0] = lot;
        long cash = sim.Ledger.Cash;

        var rejected = InventoryTests.Run(sim, new PlaceBidCommand(lot.Id, 1975));
        Assert.Contains("Bidding opens", Assert.Single(rejected.OfType<CommandRejected>()).Reason);
        Assert.Equal(LotStatus.Open, lot.Status);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Empty(sim.Cars);

        var won = InventoryTests.Run(sim, new PlaceBidCommand(lot.Id, 2000));
        Assert.Equal(2000, Assert.Single(won.OfType<AuctionWon>()).Price);
    }

    [Fact]
    public void A_live_high_bid_keeps_its_parking_credit_and_cash_until_the_sale_finishes()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 1);
        var original = sim.State.Auction.Lots[0];
        var lot = new AuctionLot(original.Id, original.CarId, original.Grade, [], openingBid: 2000);
        sim.State.Auction.MutableLots[0] = lot;
        var other = sim.State.Auction.Lots[1];
        long cash = sim.Ledger.Cash;

        InventoryTests.Run(sim, new StartAuctionCommand(lot.Id));
        Assert.Throws<InvalidOperationException>(() => sim.CreateSave());
        Assert.Empty(InventoryTests.Run(sim, new AuctionBidCommand()).OfType<CommandRejected>());
        Assert.True(sim.LiveAuction!.PlayerLeads);

        var demolition = InventoryTests.Run(sim, new DemolishAtCommand(0, new TileCoord(10, 29)));
        var competing = InventoryTests.Run(sim, new PlaceBidCommand(other.Id, other.RivalTopBid + 500));
        Assert.Contains("high bid", Assert.Single(demolition.OfType<CommandRejected>()).Reason);
        Assert.Contains("high bid", Assert.Single(competing.OfType<CommandRejected>()).Reason);
        Assert.Equal(1, sim.ParkingRoom);
        Assert.Equal(LotStatus.Open, other.Status);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Equal(0, sim.Ledger.FloorplanBalance);

        var result = InventoryTests.Run(sim, new AuctionPassCommand());
        Assert.Equal(2000, Assert.Single(result.OfType<AuctionWon>()).Price);
        Assert.Equal(LotStatus.Won, lot.Status);
        Assert.Equal(cash - sim.BuyerFeeFor(2000), sim.Ledger.Cash);
        Assert.Equal(2000, sim.Ledger.FloorplanBalance);
        Assert.Equal(0, sim.ParkingRoom);

        var loaded = Simulation.FromSave(TestContent.Database, sim.CreateSave());
        Assert.NotNull(loaded.FindCar(lot.CarId));
        Assert.Equal(LotStatus.Won, loaded.FindLot(lot.Id)!.Status);
    }

    [Fact]
    public void Dropping_out_settles_the_lot_at_once_and_frees_the_block()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 1);
        var first = sim.State.Auction.Lots[0];
        InventoryTests.Run(sim, new StartAuctionCommand(first.Id));
        var blocked = InventoryTests.Run(sim, new StartAuctionCommand(sim.State.Auction.Lots[1].Id)).OfType<CommandRejected>();
        Assert.Single(blocked);

        InventoryTests.Run(sim, new AuctionPassCommand());

        Assert.True(sim.LiveAuction!.Finished);
        Assert.Equal(LotStatus.Lost, first.Status);
        Assert.Empty(InventoryTests.Run(sim, new StartAuctionCommand(sim.State.Auction.Lots[1].Id)).OfType<CommandRejected>());
    }

    [Fact]
    public void An_inspection_costs_cash_can_turn_up_hidden_problems_and_happens_once()
    {
        var sim = TestContent.NewGame();
        var lot = sim.State.Auction.Lots.OrderByDescending(l => sim.FindAnyCar(l.CarId)!.Defects.Count(d => !d.Known)).First();
        var car = sim.FindAnyCar(lot.CarId)!;
        int hidden = car.Defects.Count(d => !d.Known);
        Assert.True(hidden > 0);
        long cash = sim.Ledger.Cash;

        var events = InventoryTests.Run(sim, new InspectLotCommand(lot.Id));

        var inspected = Assert.Single(events.OfType<LotInspected>());
        Assert.Equal(hidden - car.Defects.Count(d => !d.Known), inspected.Found);
        Assert.True(lot.Inspected);
        Assert.Equal(cash - sim.Content.Balance.Auction.InspectionCost, sim.Ledger.Cash);
        Assert.Single(InventoryTests.Run(sim, new InspectLotCommand(lot.Id)).OfType<CommandRejected>());
    }

    [Fact]
    public void The_same_seed_and_the_same_bids_give_the_same_sale()
    {
        long Sale(ulong seed)
        {
            var sim = TestContent.NewGame(seed);
            sim.State.Rules.Sandbox = true;
            InventoryTests.AddStalls(sim, 1);
            var lot = sim.State.Auction.Lots[2];
            RunLive(sim, lot, run => run.NextBid < lot.RivalTopBid * 0.95 ? 1 : 0);
            return lot.SoldFor * 10 + (int)lot.Status;
        }

        Assert.Equal(Sale(21), Sale(21));
    }

    [Fact]
    public void Rivals_and_inspections_survive_a_save()
    {
        var sim = TestContent.NewGame();
        var lot = sim.State.Auction.Lots[0];
        InventoryTests.Run(sim, new InspectLotCommand(lot.Id));

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        var again = loaded.FindLot(lot.Id)!;
        Assert.True(again.Inspected);
        Assert.Equal(lot.OpeningBid, again.OpeningBid);
        Assert.Equal(lot.Rivals, again.Rivals);
    }
}
