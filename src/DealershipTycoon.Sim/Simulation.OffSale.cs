using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim;

/// <summary>
/// Which cars shoppers may buy. A car is for sale when it's parked in a For sale space, isn't waiting on a repair and
/// isn't off sale. Taking it off sale also asks a porter to move it somewhere that fits.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>The standard new stores start with: "fair" shape or better.</summary>
    public const int DefaultMinSaleCondition = 50;

    public bool IsForSale(Car car) => car.Status == CarStatus.OnStall && !car.HeldOffSale
        && World.FindStall(car.StallId) is { Role: StallRole.Display } && !IsAwaitingRepair(car);

    /// <summary>In line for the shop, or part way through a repair plan (waiting for the owner's OK or for parts).</summary>
    public bool IsAwaitingRepair(Car car) => car.ActiveReconPlan is not null || State.ReconQueue.Contains(car.Id);

    /// <summary>True for a car good enough to go straight on sale when it arrives. Factory-new cars always are.</summary>
    public bool MeetsSaleStandard(Car car) => car.IsFactoryNew || car.Condition >= State.Rules.MinSaleCondition
        && !((car.IsTradeIn || State.Rules.HoldKnownProblems) && (car.KnownDefects.Any() || car.ObservedSymptoms.Count > 0));

    /// <summary>Holds a car that is coming into stock off sale if it's below the store's standard.</summary>
    internal void HoldIfBelowStandard(Car car)
    {
        if (!MeetsSaleStandard(car))
        {
            car.HeldOffSale = car.HeldForStandard = true;
            Publish(new ArrivalHeldOffSale(Clock.Tick, car.Id));
        }
    }

    /// <summary>Puts a car held for the standard back on sale once it meets it, after repairs or a lower standard.</summary>
    internal void ReleaseIfUpToStandard(Car car)
    {
        if (car.HeldForStandard && MeetsSaleStandard(car))
        {
            car.HeldOffSale = car.HeldForStandard = false;
            MoveToFittingSpace(car);
        }
    }

    /// <summary>True when "Take off sale" applies: the owner hasn't already, and the car isn't away or on the move.</summary>
    public bool CanTakeOffSale(Car car) => !car.HeldOffSale
        && car.Status is CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon or CarStatus.Sublet
        // A car standing in a space shoppers don't look in is off sale already, unless a repair is what's holding it.
        && !(car.Status == CarStatus.OnStall && !IsAwaitingRepair(car)
            && World.FindStall(car.StallId) is { Role: not StallRole.Display });

    /// <summary>True when "Put back on sale" applies: taken off sale, or parked in a space shoppers don't look in.</summary>
    public bool CanPutOnSale(Car car) => car.Status is not (CarStatus.Moving or CarStatus.Consigned or CarStatus.OnTestDrive)
        && !IsAwaitingRepair(car)
        && (car.HeldOffSale || car.Status == CarStatus.OnStall && World.FindStall(car.StallId) is { Role: not StallRole.Display });

    /// <summary>How well a kind of space suits this car: 0 is the right kind, higher is a worse fit.</summary>
    private int SpaceRank(Car car, StallRole role)
    {
        StallRole[] order = IsAwaitingRepair(car) ? [StallRole.ServiceQueue, StallRole.OffSale, StallRole.Display]
            : car.HeldOffSale ? [StallRole.OffSale, StallRole.ServiceQueue, StallRole.Display]
            : [StallRole.Display, StallRole.OffSale, StallRole.ServiceQueue];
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

    /// <summary>A shopper is dealing on it, signing for it or test driving it.</summary>
    public bool IsBeingBought(int carId) =>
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

        if (car.HeldOffSale && !car.HeldForStandard)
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
        car.HeldForStandard = false; // the owner's own choice now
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

        if (IsAwaitingRepair(car))
        {
            return CommandResult.Fail("It's waiting for repairs. Take it out of the repair line or skip the repairs first.");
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

        car.HeldOffSale = car.HeldForStandard = false;
        MoveToFittingSpace(car);
        if (car.Status == CarStatus.OnStall && World.FindStall(car.StallId) is { Role: not StallRole.Display })
        {
            Publish(new NoSpaceToMoveTo(Clock.Tick, car.Id, true));
        }

        return CommandResult.Ok;
    }
}
