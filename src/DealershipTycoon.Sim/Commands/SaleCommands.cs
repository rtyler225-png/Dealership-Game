using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Stops shoppers buying a car, and has it moved out of its For sale space if there's somewhere to put it.</summary>
public sealed record TakeCarOffSaleCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.TakeOffSale(CarId);
}

/// <summary>Offers a car to shoppers again, and has it moved to a For sale space if one is free.</summary>
public sealed record PutCarOnSaleCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.PutOnSale(CarId);
}

public sealed record TakeCarsOffSaleCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => BulkAction.Run(sim, BulkAction.TakeOffSale, CarIds, sim.TakeOffSale);
}

public sealed record PutCarsOnSaleCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => BulkAction.Run(sim, BulkAction.PutOnSale, CarIds, sim.PutOnSale);
}

/// <summary>Sets what several parking spaces are for. Free; the cars in them stay where they are.</summary>
public sealed record SetStallRoleCommand(IReadOnlyList<int> StallIds, StallRole Role) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (Role is not (StallRole.Display or StallRole.ServiceQueue or StallRole.OffSale))
        {
            return CommandResult.Fail("That isn't a kind of parking space.");
        }

        var stalls = StallIds.Select(sim.World.FindStall).OfType<ParkingStall>().ToList();
        if (stalls.Count == 0)
        {
            return CommandResult.Fail("There are no parking spaces there.");
        }

        foreach (var stall in stalls)
        {
            sim.World.Floors[stall.Level].SetStallRole(stall, Role);
        }

        return CommandResult.Ok;
    }
}
