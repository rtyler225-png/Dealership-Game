using DealershipTycoon.Sim.Deals;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Inspects a walk-in private seller's car using the best available on-shift staff (or owner).</summary>
public sealed record AppraisePrivateOfferCommand(int OfferId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.AppraisePrivateOffer(OfferId);
}

/// <summary>Chooses whether to keep, repair, or wholesale a walk-in private seller's car if purchased.</summary>
public sealed record SetPrivateOfferPlanCommand(int OfferId, TradeInPlan Plan) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.SetPrivateOfferPlan(OfferId, Plan);
}

/// <summary>Makes an all-cash purchase offer to a walk-in private seller.</summary>
public sealed record OfferPrivatePurchaseCommand(int OfferId, long Price) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.OfferPrivatePurchase(OfferId, Price);
}

/// <summary>Politely declines a walk-in private seller's car and sends them on their way.</summary>
public sealed record DeclinePrivateOfferCommand(int OfferId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.DeclinePrivateOffer(OfferId);
}

public sealed record SetPrivateBuyingCommand(bool Enabled) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        sim.State.Rules.AutoBuyPrivateCars = Enabled;
        return CommandResult.Ok;
    }
}

public sealed record ControlPrivateOfferCommand(int OfferId, bool TakeOver) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindPrivateOffer(OfferId) is not { Status: PrivateOfferStatus.Open } offer)
            return CommandResult.Fail("That seller is no longer waiting.");
        offer.PlayerControlled = TakeOver;
        if (!TakeOver) offer.AcquisitionPlan = TradeInPlan.Keep;
        return CommandResult.Ok;
    }
}
