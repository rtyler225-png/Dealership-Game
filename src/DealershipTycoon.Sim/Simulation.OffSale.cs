using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim;

/// <summary>
/// Which cars shoppers may buy. A car is for sale when it's parked in a For sale space and the owner hasn't taken it
/// off sale. Taking it off sale also asks a porter to move it somewhere that fits.
/// </summary>
public sealed partial class Simulation
{
    public bool IsForSale(Car car) => car.Status == CarStatus.OnStall && !car.HeldOffSale
        && World.FindStall(car.StallId) is { Role: StallRole.Display };

    /// <summary>True when "Take off sale" applies: the owner hasn't already, and the car isn't away or on the move.</summary>
    public bool CanTakeOffSale(Car car) => !car.HeldOffSale
        && car.Status is CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon or CarStatus.Sublet;

    /// <summary>True when "Put back on sale" applies: taken off sale, or parked in a space shoppers don't look in.</summary>
    public bool CanPutOnSale(Car car) => car.Status is not (CarStatus.Moving or CarStatus.Consigned or CarStatus.OnTestDrive)
        && (car.HeldOffSale || car.Status == CarStatus.OnStall && World.FindStall(car.StallId) is { Role: not StallRole.Display });

    /// <summary>How well a kind of space suits this car: 0 is the right kind, higher is a worse fit.</summary>
    private int SpaceRank(Car car, StallRole role)
    {
        bool needsRepair = State.ReconQueue.Contains(car.Id) || car.ActiveReconPlan is not null;
        StallRole[] order = !car.HeldOffSale ? [StallRole.Display, StallRole.OffSale, StallRole.ServiceQueue]
            : needsRepair ? [StallRole.ServiceQueue, StallRole.OffSale, StallRole.Display]
            : [StallRole.OffSale, StallRole.ServiceQueue, StallRole.Display];
        int rank = Array.IndexOf(order, role);
        return rank < 0 ? order.Length : rank;
    }

    /// <summary>The free space that suits this car best (then the most visible one), or null.</summary>
    internal ParkingStall? FreeStallFor(Car car) =>
        World.Floors.SelectMany(f => f.Stalls)
            .Where(s => s.IsFree)
            .OrderBy(s => SpaceRank(car, s.Role))
            .ThenByDescending(StallVisibility)
            .ThenBy(s => s.Id)
            .FirstOrDefault();

    /// <summary>Sends a parked car to a better-suited space, if one is free.</summary>
    private void MoveToFittingSpace(Car car)
    {
        if (car.Status == CarStatus.OnStall && World.FindStall(car.StallId) is { } current
            && FreeStallFor(car) is { } better && SpaceRank(car, better.Role) < SpaceRank(car, current.Role))
        {
            RequestCarMove(car, better);
        }
    }

    private bool IsBeingBought(int carId) =>
        _deals.Values.Any(d => d.Status == DealStatus.Open && d.CarId == carId)
        || _people.Values.Any(p => p.Customer is { State: CustomerState.Signing } customer && customer.TargetCarId == carId)
        || _people.Values.Any(p => p.Staff is { Task: StaffTask.TestDrive or StaffTask.Negotiating or StaffTask.GoingToOffice
            or StaffTask.Signing } mind && mind.CarId == carId);

    internal CommandResult TakeOffSale(int carId)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (car.HeldOffSale)
        {
            return CommandResult.Fail("It's already off sale.");
        }

        if (car.Status == CarStatus.Consigned)
        {
            return CommandResult.Fail("It's away at the auction.");
        }

        if (car.Status == CarStatus.OnTestDrive || IsBeingBought(car.Id))
        {
            return CommandResult.Fail("A shopper is in the middle of buying it.");
        }

        if (car.Status == CarStatus.Moving)
        {
            return CommandResult.Fail("Wait until the car is parked.");
        }

        car.HeldOffSale = true;
        MoveToFittingSpace(car);
        // Still in a For sale space: nowhere to put it. It stays there, unsold, and the player hears why.
        if (car.Status == CarStatus.OnStall && World.FindStall(car.StallId) is { Role: StallRole.Display })
        {
            Publish(new NoSpaceToMoveTo(Clock.Tick, car.Id, false));
        }

        return CommandResult.Ok;
    }

    internal CommandResult PutOnSale(int carId)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        var stall = World.FindStall(car.StallId);
        if (!car.HeldOffSale && (car.Status != CarStatus.OnStall || stall is { Role: StallRole.Display }))
        {
            return CommandResult.Fail("It isn't off sale.");
        }

        if (car.Status == CarStatus.Moving)
        {
            return CommandResult.Fail("Wait until the car is parked.");
        }

        car.HeldOffSale = false;
        MoveToFittingSpace(car);
        if (car.Status == CarStatus.OnStall && World.FindStall(car.StallId) is { Role: not StallRole.Display })
        {
            Publish(new NoSpaceToMoveTo(Clock.Tick, car.Id, true));
        }

        return CommandResult.Ok;
    }
}
