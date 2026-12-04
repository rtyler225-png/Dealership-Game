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

/// <summary>Drops a repair plan that is waiting for the owner's OK or for parts, so the car can be sold as it is.</summary>
public sealed record SkipRepairsCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.SkipRepairs(CarId);
}

/// <summary>The condition a car needs to go straight on sale when it arrives.</summary>
public sealed record SetArrivalStandardCommand(int MinCondition, bool HoldKnownProblems) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (MinCondition is < 0 or > 100)
        {
            return CommandResult.Fail("Pick a condition between 0 and 100.");
        }

        sim.State.Rules.MinSaleCondition = MinCondition;
        sim.State.Rules.HoldKnownProblems = HoldKnownProblems;
        // Cars already held for the old standard are judged by the new one. Cars on sale stay on sale.
        foreach (var car in sim.State.Cars.Values.Where(c => c.HeldForStandard).OrderBy(c => c.Id).ToList())
        {
            sim.ReleaseIfUpToStandard(car);
        }

        return CommandResult.Ok;
    }
}
