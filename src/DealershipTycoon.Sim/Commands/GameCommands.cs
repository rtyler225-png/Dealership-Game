namespace DealershipTycoon.Sim.Commands;

/// <summary>Turns sandbox mode (unlimited cash, no bankruptcy) on or off.</summary>
public sealed record SetSandboxCommand(bool Enabled) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        sim.State.Rules.Sandbox = Enabled;
        if (Enabled)
        {
            sim.State.Rules.EverSandbox = true;
            sim.State.Rules.Bankrupt = false;
            sim.Ledger.DaysNegativeCash = 0;
        }

        return CommandResult.Ok;
    }
}

/// <summary>How the store takes trade-ins: what to do with an accepted car, what to offer, and which cars to turn down.</summary>
public sealed record SetTradeInTermsCommand(Deals.TradeInPlan Plan, int OfferPercent, int MinCondition, int MaxMiles, bool RefuseUpsideDown) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (Plan == Deals.TradeInPlan.Decline)
        {
            return CommandResult.Fail("To turn trade-ins down, switch them off.");
        }

        if (OfferPercent < Simulation.MinTradeInOfferPercent || OfferPercent > Simulation.MaxTradeInOfferPercent)
        {
            return CommandResult.Fail($"Offer between {Simulation.MinTradeInOfferPercent}% and {Simulation.MaxTradeInOfferPercent}% of the guide value.");
        }

        if (MinCondition is < 0 or > 100 || MaxMiles < 0)
        {
            return CommandResult.Fail("That limit isn't possible.");
        }

        var rules = sim.State.Rules;
        rules.DefaultTradeInPlan = Plan;
        rules.TradeInOfferPercent = OfferPercent;
        rules.TradeInMinCondition = MinCondition;
        rules.TradeInMaxMiles = MaxMiles;
        rules.RefuseUpsideDownTradeIns = RefuseUpsideDown;
        return CommandResult.Ok;
    }
}

/// <summary>Whether salespeople accept trade-ins on deals by default.</summary>
public sealed record SetTradeInPolicyCommand(bool AcceptTradeIns) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        sim.State.Rules.AcceptTradeIns = AcceptTradeIns;
        return CommandResult.Ok;
    }
}
