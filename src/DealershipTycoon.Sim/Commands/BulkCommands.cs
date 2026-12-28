using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Commands;

/// <summary>
/// The things a player does to several cars at once. Each runs the single-car action for every car in the list,
/// keeps going past cars that can't take it, and reports once: <see cref="BulkActionStarted"/>, the usual per-car
/// events, then <see cref="BulkActionFinished"/> with what was done and why the rest were skipped. That summary is
/// the whole report, so the command itself is refused only for an empty list or a bad setting.
/// </summary>
public static class BulkAction
{
    public const string Recon = "recon";
    public const string FullInspection = "full_inspection";
    public const string ApproveRepairs = "approve_repairs";
    public const string SkipRepairs = "skip_repairs";
    public const string PriceAtGuide = "price_at_guide";
    public const string Wholesale = "wholesale";
    public const string AutoWholesale = "auto_wholesale";
    public const string Auction = "auction";
    public const string Bid = "bid";
    public const string Inspect = "inspect";
    public const string JumpStart = "jump_start";
    public const string TakeBack = "take_back";
    public const string FactoryOrder = "factory_order";
    public const string Warranty = "warranty";
    public const string AsIs = "as_is";
    public const string Move = "move";
    public const string LeaveRepairLine = "leave_repair_line";
    public const string TakeOffSale = "take_off_sale";
    public const string PutOnSale = "put_on_sale";

    internal static CommandResult Run(Simulation sim, string action, IReadOnlyList<int> ids, Func<int, CommandResult> each)
    {
        ids = ids.Distinct().ToList();
        if (ids.Count == 0)
        {
            return CommandResult.Fail("Pick some cars first.");
        }

        sim.Publish(new BulkActionStarted(sim.Clock.Tick, action, ids.Count));
        int done = 0;
        var skipped = new List<BulkSkip>();
        foreach (int id in ids)
        {
            var result = each(id);
            if (result.Succeeded)
            {
                done++;
            }
            else
            {
                skipped.Add(new BulkSkip(id, result.Error ?? "Not allowed."));
            }
        }

        sim.Publish(new BulkActionFinished(sim.Clock.Tick, action, done, skipped));
        return CommandResult.Ok;
    }
}

/// <summary>Moves cars into the chosen empty space and nearby vacant spaces of the same type on its floor.</summary>
public sealed record MoveCarsCommand(IReadOnlyList<int> CarIds, int FirstStallId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var first = sim.World.FindStall(FirstStallId);
        if (first is not { IsFree: true })
            return BulkAction.Run(sim, BulkAction.Move, CarIds, _ => CommandResult.Fail("The chosen parking space is no longer empty."));

        // Take a snapshot so a space freed by this order cannot become another destination in the same order.
        var targets = ParkingTargets(sim, first, CarIds.Count).ToArray();
        int next = 0;
        return BulkAction.Run(sim, BulkAction.Move, CarIds, id =>
        {
            if (MoveCarCommand.ParkingBlock(sim.FindCar(id)) is { } reason) return CommandResult.Fail(reason);
            if (next >= targets.Length) return CommandResult.Fail("No more empty spaces of this type on this floor.");

            return new MoveCarCommand(id, targets[next++].Id).Execute(sim);
        });
    }

    public static int CountMovable(Simulation sim, IEnumerable<int> ids) =>
        ids.Count(id => MoveCarCommand.ParkingBlock(sim.FindCar(id)) is null);

    public static IEnumerable<ParkingStall> ParkingTargets(Simulation sim, ParkingStall first, int count) =>
        sim.World.Floors[first.Level].Stalls
            .Where(s => s.IsFree && s.Role == first.Role)
            .OrderByDescending(s => s.Id == first.Id)
            .ThenBy(s => s.Center.DistanceSquaredTo(first.Center))
            .ThenBy(s => s.Id)
            .Take(count);
}

/// <summary>Queues several cars for inspection and repairs (or a full inspection).</summary>
public sealed record SendCarsToReconCommand(IReadOnlyList<int> CarIds, bool DeepTeardown = false) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, DeepTeardown ? BulkAction.FullInspection : BulkAction.Recon, CarIds, id => sim.QueueRecon(id, DeepTeardown));
}

/// <summary>Takes cars that no mechanic has started on out of the repair line, so they can be sold again.</summary>
public sealed record PullCarsFromRepairLineCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.LeaveRepairLine, CarIds, sim.PullFromRepairLine);
}

/// <summary>Drops the unfinished repair plans on several cars, so they can be sold as they are.</summary>
public sealed record SkipRepairsOnCarsCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.SkipRepairs, CarIds, sim.SkipRepairs);
}

/// <summary>Approves every repair plan that is waiting for the player's OK on these cars.</summary>
public sealed record ApproveReconPlansCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.ApproveRepairs, CarIds, id =>
            sim.FindCar(id) is { ActiveReconPlan.AwaitingApproval: true }
                ? sim.ApproveReconPlan(id)
                : CommandResult.Fail("No repairs are waiting for your OK."));
}

/// <summary>Sets these cars' asking prices to the guide price plus <see cref="Markup"/> (0.1 = 10% over guide).</summary>
public sealed record PriceCarsAtGuideCommand(IReadOnlyList<int> CarIds, double Markup) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!double.IsFinite(Markup) || Markup < -0.99 || Markup > 100.0)
        {
            return CommandResult.Fail("Pick a markup between -99% and +10,000%.");
        }

        return BulkAction.Run(sim, BulkAction.PriceAtGuide, CarIds, id =>
        {
            if (sim.FindCar(id) is not { } car)
            {
                return CommandResult.Fail("That car isn't in stock.");
            }

            if (car.Status == CarStatus.Consigned)
            {
                return CommandResult.Fail("It's away at the auction.");
            }

            sim.SetSticker(car, MarketGuide.StickerFor(sim.Guide.Retail(car), Markup));
            return CommandResult.Ok;
        });
    }
}

/// <summary>Sells several cars to wholesalers on the spot.</summary>
public sealed record WholesaleCarsCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.Wholesale, CarIds, id => new WholesaleCarCommand(id).Execute(sim));
}

/// <summary>Recheck the entire manual selection before selling any car at the displayed terms.</summary>
public sealed record SellQuotedCarsCommand(IReadOnlyList<Economy.DealerQuote> Quotes) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (Quotes.Count == 0 || Quotes.Any(q => sim.ManualDealerQuote(q.CarId) != q ||
                (Quotes.Count > 1 && q.ServiceVehicle)))
            return CommandResult.Fail("Availability or dealer terms changed. Review the selection again.");
        return new WholesaleCarsCommand(Quotes.Select(q => q.CarId).ToArray()).Execute(sim);
    }
}

/// <summary>Sends several cars to the next auction sale, each with its auction value as the minimum (or none).</summary>
public sealed record ConsignCarsCommand(IReadOnlyList<int> CarIds, bool NoMinimum = false) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.Auction, CarIds, id => sim.FindCar(id) is { } car
            ? sim.ConsignCar(id, NoMinimum ? 0 : sim.Guide.AuctionWholesale(car))
            : CommandResult.Fail("That car isn't in stock."));
}

/// <summary>
/// Leaves an absentee max bid on several auction lots, each at <see cref="PctOfDealerPrice"/> of what dealers usually
/// pay for that car (1.0 = 100%), rounded to $25. Lots resolve one after another in the order given, so the car loan
/// can run out partway (those lots are skipped with the reason).
/// </summary>
public sealed record PlaceBidsCommand(IReadOnlyList<int> LotIds, double PctOfDealerPrice,
    long Budget = 0, int MaxCars = 0, long MinimumGross = 0, long CashReserve = 0, long LoanReserve = 0) : ISimCommand
{
    /// <summary>
    /// Where the auction screen starts a max bid. A limit at the dealer price mostly wins the cars other dealers
    /// passed on (see <c>BalanceReport.Auction_strategies</c>).
    /// </summary>
    public const double DefaultPctOfDealerPrice = 1.1;

    public CommandResult Execute(Simulation sim)
    {
        if (!double.IsFinite(PctOfDealerPrice) || PctOfDealerPrice < 0.01 || PctOfDealerPrice > 100.0)
        {
            return CommandResult.Fail("Pick a max bid between 1% and 10,000% of what dealers usually pay.");
        }

        if (Budget < 0 || MaxCars < 0 || MinimumGross < 0 || CashReserve < 0 || LoanReserve < 0)
            return CommandResult.Fail("Purchase limits cannot be negative. Use zero for no limit.");

        int won = 0;
        long spent = 0;
        return BulkAction.Run(sim, BulkAction.Bid, LotIds, id =>
        {
            if (sim.FindLot(id) is not { Status: LotStatus.Open } lot || sim.FindAnyCar(lot.CarId) is not { } car)
                return CommandResult.Fail("That lot isn't up for bidding anymore.");
            if (MaxCars > 0 && won >= MaxCars) return CommandResult.Fail("Purchase count reached.");
            var quote = Quote(sim, lot, car, spent);
            if (quote.Block is { } reason) return CommandResult.Fail(reason);
            var result = new PlaceBidCommand(id, quote.Bid).Execute(sim);
            if (result.Succeeded && lot.Status == LotStatus.Won)
            {
                spent += lot.SoldFor + sim.BuyerFeeFor(lot.SoldFor, lot.House);
                won++;
            }
            return result;
        });
    }

    /// <summary>Public estimates only. Retail already accounts for known problems.</summary>
    public (long Bid, string? Block) Quote(Simulation sim, AuctionLot lot, Car car, long spent = 0)
    {
        if (!sim.IsAuctionHouseUnlocked(lot.House))
            return (0, $"The {AuctionHouses.Profile(lot.House).Name.ToLowerInvariant()} isn't unlocked yet.");
        if (sim.State.Rules.AuctionBuying.Block(lot, car, sim.Clock.CurrentDate.Year) is { } reason)
            return (0, reason);
        long bid = MaxBidFor(sim.Guide.AuctionWholesale(car), PctOfDealerPrice);
        if (bid < lot.OpeningBid) return (0, "Max bid below opening price.");
        if (MinimumGross > 0)
        {
            bid = LimitHammer(sim, bid, sim.Guide.Retail(car) - MinimumGross, lot.House);
            if (bid < lot.OpeningBid) return (0, "Below minimum projected gross.");
        }
        if (Budget > 0)
        {
            bid = LimitHammer(sim, bid, Budget - spent, lot.House);
            if (bid < lot.OpeningBid) return (0, "Not enough batch budget including fees.");
        }
        if (!sim.State.Rules.Sandbox)
        {
            var (cash, loan) = Spendable(sim);
            bid = Math.Min(bid, loan);
            if (bid < lot.OpeningBid) return (0, "Opening bid exceeds the available car loan after reserves.");
            if (sim.BuyerFeeFor(bid, lot.House) > cash)
            {
                // Stop before the first fee band that would draw on the cash reserve.
                long affordable = 0;
                foreach (var band in sim.Content.Balance.Auction.BuyerFeeBands)
                {
                    if (sim.BuyerFeeFor(band.UpTo, lot.House) > cash) break;
                    affordable = band.UpTo;
                }
                bid = Math.Min(bid, affordable);
                if (bid < lot.OpeningBid) return (0, "Not enough cash for the opening buyer fee after reserves.");
            }
        }
        return (bid, null);
    }

    public (long Cash, long Loan) Spendable(Simulation sim) =>
        (sim.Ledger.Cash > CashReserve ? sim.Ledger.Cash - CashReserve : 0,
            Math.Max(0, sim.Ledger.FloorplanAvailable - LoanReserve));

    /// <summary>Upper bounds using public opening bids and caps. Losses can leave room for later, pricier lots.</summary>
    public (int Eligible, int Wins, long Ceiling) Preview(Simulation sim)
    {
        var costs = new List<long>();
        var openings = new List<(long Price, long Fee)>();
        var picked = LotIds.ToHashSet();
        AuctionHouseKind feeHouse = AuctionHouseKind.Local;
        foreach (var lot in sim.State.Auction.Lots)
        {
            if (lot.Status != LotStatus.Open || !picked.Contains(lot.Id) || sim.FindAnyCar(lot.CarId) is not { } car) continue;
            var quote = Quote(sim, lot, car);
            if (quote.Block is not null) continue;
            costs.Add(quote.Bid + sim.BuyerFeeFor(quote.Bid, lot.House));
            openings.Add((lot.OpeningBid, sim.BuyerFeeFor(lot.OpeningBid, lot.House)));
            if (sim.BuyerFeeFor(100_000, lot.House) > sim.BuyerFeeFor(100_000, feeHouse)) feeHouse = lot.House;
        }
        if (sim.State.Rules.Bankrupt) return (costs.Count, 0, 0);
        int limit = Math.Min(sim.ParkingRoom, MaxCars > 0 ? MaxCars : costs.Count);
        var (cash, loan) = Spendable(sim);
        int wins = 0;
        long neededLoan = 0, neededFees = 0;
        foreach (var (opening, fee) in openings.OrderBy(o => o.Price + o.Fee).Take(limit))
        {
            neededLoan += opening;
            neededFees += fee;
            if (Budget > 0 && neededLoan + neededFees > Budget) break;
            if (!sim.State.Rules.Sandbox && (neededLoan > loan || neededFees > cash)) break;
            wins++;
        }
        long ceiling = costs.OrderDescending().Take(wins).Sum();
        if (Budget > 0) ceiling = Math.Min(ceiling, Budget);
        if (!sim.State.Rules.Sandbox)
            ceiling = Math.Min(ceiling, loan + Math.Min(cash, wins * sim.BuyerFeeFor(loan, feeHouse)));
        return (costs.Count, wins, ceiling);
    }

    // Cover every possible settlement up to the ceiling, including jumps between fee bands.
    internal static long LimitHammer(Simulation sim, long bid, long available, AuctionHouseKind house = AuctionHouseKind.Local)
    {
        if (available <= 0) return 0;
        long start = 1;
        foreach (var band in sim.Content.Balance.Auction.BuyerFeeBands)
        {
            if (band.UpTo < start) continue;
            long end = Math.Min(bid, band.UpTo);
            long affordable = available - sim.BuyerFeeFor(band.UpTo, house);
            if (affordable < end) return Math.Max(start - 1, affordable);
            if (end == bid) return bid;
            start = end + 1;
        }
        return Math.Clamp(available - sim.BuyerFeeFor(bid, house), start - 1, bid);
    }

    /// <summary>The max bid left on a car dealers usually pay <paramref name="dealerPrice"/> for.</summary>
    public static long MaxBidFor(long dealerPrice, double pct) => Math.Max(100, (long)Math.Round(dealerPrice * pct / 25.0) * 25);
}

/// <summary>Pays for a pre-sale inspection on several auction lots.</summary>
public sealed record InspectLotsCommand(IReadOnlyList<int> LotIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.Inspect, LotIds, sim.InspectLot);
}

/// <summary>Jump-starts every car in the list whose battery went flat.</summary>
public sealed record JumpStartCarsCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.JumpStart, CarIds, id => sim.FindCar(id) switch
        {
            null => CommandResult.Fail("That car isn't in stock."),
            { BatteryFlat: false } => CommandResult.Fail("Its battery is fine."),
            _ => sim.JumpStartCar(id),
        });
}

/// <summary>Brings several consigned cars back from the auction before their sale.</summary>
public sealed record WithdrawConsignmentsCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.TakeBack, CarIds, sim.WithdrawConsignment);
}

/// <summary>Orders <see cref="Count"/> of one factory model; stops being able to once the car loan, cash or parking runs out.</summary>
public sealed record OrderNewCarsCommand(string SpecId, int Count) : ISimCommand
{
    public const int MaxCount = 500;

    public CommandResult Execute(Simulation sim)
    {
        if (Count is < 1 or > MaxCount)
        {
            return CommandResult.Fail($"Order between 1 and {MaxCount} cars at a time.");
        }

        // The ids here just number the cars in the order (1, 2, 3...); each one is a separate factory order.
        return BulkAction.Run(sim, BulkAction.FactoryOrder, Enumerable.Range(1, Count).ToList(),
            _ => new OrderNewCarCommand(SpecId).Execute(sim));
    }
}

