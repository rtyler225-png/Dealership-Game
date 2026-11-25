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

/// <summary>Whether salespeople accept trade-ins on deals by default.</summary>
public sealed record SetTradeInPolicyCommand(bool AcceptTradeIns) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        sim.State.Rules.AcceptTradeIns = AcceptTradeIns;
        return CommandResult.Ok;
    }
}
