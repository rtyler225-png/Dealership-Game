namespace DealershipTycoon.Sim.Commands;

public sealed record SetAuctionBuyingRuleCommand(Inventory.AuctionBuyingRule Rule) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!Rule.Valid) return CommandResult.Fail("Check the auction age, mileage and grade limits.");
        sim.State.Rules.AuctionBuying = Rule;
        return CommandResult.Ok;
    }
}

// The live auction. The auction screen starts a lot, sends a beat every quarter of a real second while it runs,
// and the player's bids, jump bids and drop-outs. Commands keep it replayable: same seed, same commands, same sale.

/// <summary>Puts a lot on the block. Only one runs at a time.</summary>
public sealed record StartAuctionCommand(int LotId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.StartAuction(LotId);
}

/// <summary>One tick of the auctioneer's clock (a quarter of a real second).</summary>
public sealed record AuctionBeatCommand : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        sim.AuctionBeat();
        return CommandResult.Ok;
    }
}

/// <summary>Raises the bid one step, or <paramref name="Steps"/> steps at once (a jump bid that can scare off nervous dealers).</summary>
public sealed record AuctionBidCommand(int Steps = 1) : ISimCommand
{
    public const int JumpSteps = 3;

    public CommandResult Execute(Simulation sim) => Steps < 1
        ? CommandResult.Fail("That's not a bid.")
        : sim.AuctionBid(Steps);
}

/// <summary>Drops out of the lot on the block; the other dealers settle it at once.</summary>
public sealed record AuctionPassCommand : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        sim.AuctionPass();
        return CommandResult.Ok;
    }
}

/// <summary>Takes one of the store's cars to the next auction sale. It sells to the room unless bidding stays under <paramref name="Reserve"/> (0 = no reserve).</summary>
public sealed record ConsignCarCommand(int CarId, long Reserve) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.ConsignCar(CarId, Reserve);
}

/// <summary>Brings a consigned car back to the lot before its sale.</summary>
public sealed record WithdrawConsignmentCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.WithdrawConsignment(CarId);
}

/// <summary>Sends an auction purchase back through arbitration for a serious problem the auction didn't announce.</summary>
public sealed record FileArbitrationCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.FileArbitration(CarId);
}

/// <summary>Pays for a pre-sale inspection of a lot, which can turn up problems the auction didn't announce.</summary>
public sealed record InspectLotCommand(int LotId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.InspectLot(LotId);
}
