using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;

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

    public string? LiveAuctionBlock => LiveAuction is { Finished: false } ? "Finish the live auction first." : null;

    public AuctionLot? FindLot(int lotId) => State.Auction.Lots.FirstOrDefault(l => l.Id == lotId);

    /// <summary>Whether a public bid price fits the store's parking, credit and cash. No rival limits are used.</summary>
    public string? AuctionPurchaseBlock(long price, AuctionHouseKind house = AuctionHouseKind.Local)
    {
        if (State.Rules.Bankrupt) return "The bank has stopped lending you money for cars.";
        if (ParkingRoom == 0) return NoParkingRoom;
        if (!State.Rules.Sandbox && price > Ledger.FloorplanAvailable)
            return $"The bank will only lend you ${Ledger.FloorplanAvailable:N0} more.";
        long fee = BuyerFeeFor(price, house);
        return CanAfford(fee) ? null : $"You need ${fee:N0} cash for the buyer's fee.";
    }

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

        if (!IsAuctionHouseUnlocked(lot.House))
        {
            return CommandResult.Fail($"The {AuctionHouses.Profile(lot.House).Name.ToLowerInvariant()} isn't unlocked yet.");
        }

        if (State.Rules.Bankrupt)
        {
            return CommandResult.Fail("The bank has stopped lending you money for cars.");
        }

        if (ParkingRoom == 0)
        {
            return CommandResult.Fail(NoParkingRoom);
        }

        var car = State.AuctionCars[lot.CarId];
        var run = new AuctionRun
        {
            LotId = lot.Id,
            Price = lot.OpeningBid,
        };
        run.MutableBidders.AddRange(lot.Rivals.Select(r => new AuctionRun.Bidder { Rival = r }));
        run.MutableLog.Add($"Next up: {Describe(car)}. Who'll start me at ${lot.OpeningBid:N0}?");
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
        foreach (var entry in run.Bidders
                     .Select((b, idx) => (Bidder: b, Index: idx))
                     .Where(x => x.Bidder.Mood != RivalMood.Out && x.Index != run.LeaderBidderIndex && x.Bidder.ActAt >= 0 && x.Bidder.ActAt <= run.Beat)
                     .OrderBy(x => x.Bidder.ActAt)
                     .ToList())
        {
            var bidder = entry.Bidder;
            if (!bidder.WillBid || run.NextBid > bidder.Rival.MaxBid)
            {
                bidder.Mood = RivalMood.Out;
                bidder.ActAt = -1;
                run.MutableLog.Add($"{bidder.Rival.Name} shakes their head.");
                continue;
            }

            // One bid per beat: the quickest hand wins it.
            run.Price = run.NextBid;
            run.HasBid = true;
            if (run.LeaderBidderIndex >= 0)
            {
                run.Bidders[run.LeaderBidderIndex].Mood = RivalMood.Eager;
            }

            run.LeaderBidderIndex = entry.Index;
            bidder.Mood = RivalMood.Leading;
            run.LastBidBeat = run.Beat;
            run.MutableLog.Add($"{bidder.Rival.Name}: ${run.Price:N0}");
            for (int i = 0; i < run.Bidders.Count; i++)
            {
                if (i != entry.Index && run.Bidders[i].Mood != RivalMood.Out)
                {
                    run.Bidders[i].ActAt = -1;
                }
            }

            break;
        }

        DecideRivals(run);

        int quiet = run.Beat - run.LastBidBeat;
        if (quiet == AuctionRun.BeatsPerCall)
        {
            run.MutableLog.Add(run.HasBid ? $"Going once at ${run.Price:N0}..." : $"${run.Price:N0}, anyone? Going once...");
        }
        else if (quiet == AuctionRun.BeatsPerCall * 2)
        {
            run.MutableLog.Add("Going twice...");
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

        long price = run.PriceForBid(steps);
        var lot = FindLot(run.LotId)!;
        if (AuctionPurchaseBlock(price, lot.House) is { } reason) return CommandResult.Fail(reason);

        run.Price = price;
        run.HasBid = true;
        if (run.LeaderBidderIndex >= 0)
        {
            run.Bidders[run.LeaderBidderIndex].Mood = RivalMood.Eager;
        }

        run.LeaderBidderIndex = -1;
        run.LastBidBeat = run.Beat;
        run.MutableLog.Add(steps > 1 ? $"You jump to ${price:N0}!" : $"You: ${price:N0}");

        var rng = State.Random;
        foreach (var bidder in run.Bidders.Where(b => b.Mood != RivalMood.Out))
        {
            bidder.ActAt = -1;
            if (steps > 1 && price <= bidder.Rival.MaxBid && rng.Chance((1 - bidder.Rival.Nerve) * 0.6))
            {
                bidder.Mood = RivalMood.Out;
                run.MutableLog.Add($"{bidder.Rival.Name} folds.");
            }
        }

        DecideRivals(run);
        return CommandResult.Ok;
    }

    /// <summary>The room settles the sale right away. The player's existing bid still stands.</summary>
    internal void AuctionPass()
    {
        if (LiveAuction is not { Finished: false } run)
        {
            return;
        }

        if (!run.PlayerOut)
        {
            run.PlayerOut = true;
            run.MutableLog.Add(run.PlayerLeads ? "You stop bidding. Your bid stands." : "You drop out.");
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
        for (int i = 0; i < run.Bidders.Count; i++)
        {
            var bidder = run.Bidders[i];
            if (bidder.Mood == RivalMood.Out || i == run.LeaderBidderIndex || bidder.ActAt >= 0)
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
        var lot = FindLot(run.LotId)!;
        if (!run.HasBid)
        {
            lot.Status = LotStatus.Lost;
            lot.SoldFor = 0;
            run.MutableLog.Add("No bids. The car is pulled from the sale.");
            Publish(new AuctionLost(Clock.Tick, lot.Id, 0));
            return;
        }

        lot.SoldFor = run.Price;
        if (run.PlayerLeads)
        {
            lot.Status = LotStatus.Won;
            var car = State.AuctionCars[lot.CarId];
            CompleteAuctionPurchase(lot, car, run.Price);
            run.MutableLog.Add($"SOLD to you for ${run.Price:N0}!");
        }
        else
        {
            lot.Status = LotStatus.Lost;
            lot.SoldTo = run.LeaderName;
            RecordRivalBuy(lot.SoldTo, State.AuctionCars[lot.CarId], run.Price, beatPlayer: true);
            run.MutableLog.Add($"SOLD to {lot.SoldTo} for ${run.Price:N0}.");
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

        if (!IsAuctionHouseUnlocked(lot.House))
        {
            return CommandResult.Fail($"The {AuctionHouses.Profile(lot.House).Name.ToLowerInvariant()} isn't unlocked yet.");
        }

        if (!AuctionHouses.Profile(lot.House).AllowsInspection)
        {
            return CommandResult.Fail("This house sells cars as-is with no pre-sale inspections.");
        }

        if (lot.Inspected)
        {
            return CommandResult.Fail("You've already had it inspected.");
        }

        long cost = InspectionCostFor(lot.House);
        if (!CanAfford(cost))
        {
            return CommandResult.Fail($"An inspection costs ${cost:N0}.");
        }

        var car = State.AuctionCars[lot.CarId];
        Pay(LedgerCategory.AuctionFees, cost, $"Inspection: {Describe(car)}");
        lot.Inspected = true;
        int found = 0;
        foreach (var defect in car.Defects.Where(d => !d.Known))
        {
            if (State.Random.Chance(0.8))
            {
                defect.Known = true;
                found++;
            }
        }

        var symptomsFound = SymptomEngine.ObserveOnAuctionPreview(Content, car, State.Random, inspectorSkill: 0.80);
        Publish(new LotInspected(Clock.Tick, lot.Id, found, symptomsFound.Count));
        return CommandResult.Ok;
    }
}
