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

/// <summary>What the store offers for trade-ins and which cars it turns down.</summary>
public sealed record SetTradeInTermsCommand(int OfferPercent, int MinCondition, int MaxMiles, bool RefuseUpsideDown) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (OfferPercent < Simulation.MinTradeInOfferPercent || OfferPercent > Simulation.MaxTradeInOfferPercent)
        {
            return CommandResult.Fail($"Offer between {Simulation.MinTradeInOfferPercent}% and {Simulation.MaxTradeInOfferPercent}% of the guide value.");
        }

        if (MinCondition is < 0 or > 100 || MaxMiles < 0)
        {
            return CommandResult.Fail("That limit isn't possible.");
        }

        var rules = sim.State.Rules;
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

/// <summary>Marks all guided tutorial steps done without unlocking career milestones.</summary>
public sealed record SkipTutorialCommand : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        sim.SkipTutorial();
        return CommandResult.Ok;
    }
}

/// <summary>Completes an explicitly confirmable walkthrough step (such as reviewing starter stock).</summary>
public sealed record CompleteTutorialStepCommand(string GoalId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (GoalId != Systems.Goals.CheckStock)
        {
            return CommandResult.Fail("That tutorial step completes through gameplay.");
        }

        sim.CompleteGoal(GoalId);
        return CommandResult.Ok;
    }
}
