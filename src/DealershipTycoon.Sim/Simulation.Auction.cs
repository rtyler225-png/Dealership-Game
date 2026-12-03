using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim;

// The live auction: one lot at a time goes on the block and the room bids it up, beat by beat.
//
// Each rival answers a new high bid after a delay that shows how they feel about the price: quick while it's far
// below their limit, slower as it gets close, and near the limit slow enough that the hammer can fall first.
// Past their limit they shake their head. The player reads those tells to decide how far to go. A jump bid (three
// steps at once) can make low-nerve dealers fold below their limit.
public sealed partial class Simulation
{
    /// <summary>The lot on the block right now (or the last one, until the next starts).</summary>
    public AuctionRun? LiveAuction { get; private set; }

    public AuctionLot? FindLot(int lotId) => State.Auction.Lots.FirstOrDefault(l => l.Id == lotId);

    internal CommandResult StartAuction(int lotId)
    {
        if (LiveAuction is { Finished: false })
        {
            return CommandResult.Fail("Another car is on the block.");
        }

        if (FindLot(lotId) is not { Status: LotStatus.Open } lot)
        {
            return CommandResult.Fail("That lot isn't up for bidding anymore.");
        }

        if (State.Rules.Bankrupt)
        {
            return CommandResult.Fail("The bank has closed your floorplan line.");
        }

        var run = new AuctionRun
        {
            Lot = lot,
            Bidders = lot.Rivals.Select(r => new AuctionRun.Bidder { Rival = r }).ToList(),
            Price = lot.OpeningBid,
        };
        run.Log.Add($"Next up: {Describe(lot.Car)}. Who'll start me at ${lot.OpeningBid:N0}?");
        LiveAuction = run;
        DecideRivals(run);
        return CommandResult.Ok;
    }

    /// <summary>The auctioneer's clock: a quarter of a real second. Rivals act, then the calls advance.</summary>
    internal void AuctionBeat()
    {
        if (LiveAuction is not { Finished: false } run)
        {
            return;
        }

        run.Beat++;
        foreach (var bidder in run.Bidders
                     .Where(b => b.Mood != RivalMood.Out && b != run.Leader && b.ActAt >= 0 && b.ActAt <= run.Beat)
                     .OrderBy(b => b.ActAt).ToList())
        {
            if (!bidder.WillBid || run.NextBid > bidder.Rival.MaxBid)
            {
                bidder.Mood = RivalMood.Out;
                bidder.ActAt = -1;
                run.Log.Add($"{bidder.Rival.Name} shakes their head.");
                continue;
            }

            // One bid per beat: the quickest hand wins it.
            run.Price = run.NextBid;
            run.HasBid = true;
            if (run.Leader is { } previous)
            {
                previous.Mood = RivalMood.Eager;
            }

            run.Leader = bidder;
            bidder.Mood = RivalMood.Leading;
            run.LastBidBeat = run.Beat;
            run.Log.Add($"{bidder.Rival.Name}: ${run.Price:N0}");
            foreach (var other in run.Bidders.Where(b => b != bidder && b.Mood != RivalMood.Out))
            {
                other.ActAt = -1;
            }

            break;
        }

        DecideRivals(run);

        int quiet = run.Beat - run.LastBidBeat;
        if (quiet == AuctionRun.BeatsPerCall)
        {
            run.Log.Add(run.HasBid ? $"Going once at ${run.Price:N0}..." : $"${run.Price:N0}, anyone? Going once...");
        }
        else if (quiet == AuctionRun.BeatsPerCall * 2)
        {
            run.Log.Add("Going twice...");
        }
        else if (quiet >= AuctionRun.BeatsPerCall * 3)
        {
            Hammer(run);
        }
    }

    /// <summary>The player raises the bid by one step, or jumps several steps at once.</summary>
    internal CommandResult AuctionBid(int steps)
    {
        if (LiveAuction is not { Finished: false } run)
        {
            return CommandResult.Fail("Nothing is on the block.");
        }

        if (run.PlayerOut)
        {
            return CommandResult.Fail("You've dropped out of this one.");
        }

        if (run.PlayerLeads)
        {
            return CommandResult.Fail("You already have the high bid.");
        }

        long price = run.NextBid;
        for (int i = 1; i < steps; i++)
        {
            price += AuctionHouse.Step(price);
        }

        long fee = Content.Balance.Auction.BuyerFee;
        if (!State.Rules.Sandbox && price > Ledger.FloorplanAvailable)
        {
            return CommandResult.Fail($"Your floorplan line only has ${Ledger.FloorplanAvailable:N0} left.");
        }

        if (!CanAfford(fee))
        {
            return CommandResult.Fail($"You need ${fee:N0} cash for the buyer's fee.");
        }

        run.Price = price;
        run.HasBid = true;
        if (run.Leader is { } previous)
        {
            previous.Mood = RivalMood.Eager;
        }

        run.Leader = null;
        run.LastBidBeat = run.Beat;
        run.Log.Add(steps > 1 ? $"You jump to ${price:N0}!" : $"You: ${price:N0}");

        var rng = State.Random;
        foreach (var bidder in run.Bidders.Where(b => b.Mood != RivalMood.Out))
        {
            bidder.ActAt = -1;
            if (steps > 1 && price <= bidder.Rival.MaxBid && rng.Chance((1 - bidder.Rival.Nerve) * 0.6))
            {
                bidder.Mood = RivalMood.Out;
                run.Log.Add($"{bidder.Rival.Name} folds.");
            }
        }

        DecideRivals(run);
        return CommandResult.Ok;
    }

    /// <summary>The player drops out; the room settles it among themselves right away.</summary>
    internal void AuctionPass()
    {
        if (LiveAuction is not { Finished: false } run)
        {
            return;
        }

        if (!run.PlayerOut)
        {
            run.PlayerOut = true;
            run.Log.Add("You drop out.");
        }

        for (int i = 0; i < 2000 && !run.Finished; i++)
        {
            AuctionBeat();
        }
    }

    /// <summary>Each rival who hasn't decided picks when to answer the current price, or to give up.</summary>
    private void DecideRivals(AuctionRun run)
    {
        var rng = State.Random;
        long next = run.NextBid;
        foreach (var bidder in run.Bidders)
        {
            if (bidder.Mood == RivalMood.Out || bidder == run.Leader || bidder.ActAt >= 0)
            {
                continue;
            }

            long max = bidder.Rival.MaxBid;
            if (next > max)
            {
                bidder.WillBid = false;
                bidder.Mood = RivalMood.Hesitating;
                bidder.ActAt = run.Beat + rng.Range(2, 6);
                continue;
            }

            double ratio = (double)next / Math.Max(1, max);
            bidder.WillBid = true;
            (bidder.Mood, bidder.ActAt) = ratio switch
            {
                < 0.75 => (RivalMood.Eager, run.Beat + rng.Range(1, 4)),
                < 0.92 => (RivalMood.Thinking, run.Beat + rng.Range(3, 9)),
                // Near the limit they can take so long the hammer falls first (three calls are 24 beats).
                _ => (RivalMood.Hesitating, run.Beat + rng.Range(7, 28)),
            };
        }
    }

    private void Hammer(AuctionRun run)
    {
        run.Finished = true;
        var lot = run.Lot;
        if (!run.HasBid)
        {
            lot.Status = LotStatus.Lost;
            lot.SoldFor = 0;
            run.Log.Add("No bids. The car is pulled from the sale.");
            Publish(new AuctionLost(Clock.Tick, lot.Id, 0));
            return;
        }

        lot.SoldFor = run.Price;
        if (run.PlayerLeads)
        {
            lot.Status = LotStatus.Won;
            long fee = Content.Balance.Auction.BuyerFee;
            Pay(LedgerCategory.AuctionFees, fee, $"Buyer fee: {Describe(lot.Car)}");
            AcquireCar(lot.Car, run.Price, "auction");
            run.Log.Add($"SOLD to you for ${run.Price:N0}!");
            Publish(new AuctionWon(Clock.Tick, lot.Id, lot.Car.Id, run.Price));
        }
        else
        {
            lot.Status = LotStatus.Lost;
            lot.SoldTo = run.Leader!.Rival.Name;
            run.Log.Add($"SOLD to {lot.SoldTo} for ${run.Price:N0}.");
            Publish(new AuctionLost(Clock.Tick, lot.Id, run.Price));
        }
    }

    /// <summary>Pays for an inspection: each hidden problem has a good chance of being found. The other dealers don't learn it.</summary>
    internal CommandResult InspectLot(int lotId)
    {
        if (FindLot(lotId) is not { Status: LotStatus.Open } lot)
        {
            return CommandResult.Fail("That lot isn't up for bidding anymore.");
        }

        if (lot.Inspected)
        {
            return CommandResult.Fail("You've already had it inspected.");
        }

        long cost = Content.Balance.Auction.InspectionCost;
        if (!CanAfford(cost))
        {
            return CommandResult.Fail($"An inspection costs ${cost:N0}.");
        }

        Pay(LedgerCategory.AuctionFees, cost, $"Inspection: {Describe(lot.Car)}");
        lot.Inspected = true;
        int found = 0;
        foreach (var defect in lot.Car.Defects.Where(d => !d.Known))
        {
            if (State.Random.Chance(0.8))
            {
                defect.Known = true;
                found++;
            }
        }

        Publish(new LotInspected(Clock.Tick, lot.Id, found));
        return CommandResult.Ok;
    }
}
