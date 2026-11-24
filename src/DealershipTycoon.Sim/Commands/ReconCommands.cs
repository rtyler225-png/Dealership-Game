namespace DealershipTycoon.Sim.Commands;

/// <summary>Queues a car for reconditioning: inspection, repairs of known defects, and a detail.</summary>
public sealed record SendToReconCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.QueueRecon(CarId);
}
