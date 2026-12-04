using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.Core;

public sealed partial class GameSession
{
    public MapSpot? CarSpot(int id)
    {
        var car = Sim.FindCar(id);
        var vehicle = Sim.Vehicles.FirstOrDefault(v => v.CarId == id);
        var stall = Sim.World.FindStall(car?.StallId ?? 0);
        if (vehicle is not null)
            return new(vehicle.Position, Sim.World.FindStall(vehicle.TargetStallId)?.Level ?? stall?.Level ?? 0);
        if (car is { Status: CarStatus.OnStall or CarStatus.InRecon or CarStatus.Moving })
            return new(car.Position, car.Status == CarStatus.InRecon ? 0 : stall?.Level ?? 0);
        return null;
    }

    public MapSpot? PersonSpot(int id)
    {
        if (Sim.FindPerson(id) is { OnMap: true } person) return new(person.Position, 0);
        var vehicle = Sim.Vehicles.FirstOrDefault(v => v.DriverId == id);
        return id != 0 && vehicle is not null ? new(vehicle.Position, Sim.World.FindStall(vehicle.TargetStallId)?.Level ?? 0) : null;
    }

    public void LocateCar(int id)
    {
        if (CarSpot(id) is not { } spot)
        {
            Notify(Sim.FindCar(id)?.Status switch
            {
                CarStatus.AwaitingStall => "This car is waiting for a parking space.",
                CarStatus.Consigned => "This car is at the auction.",
                CarStatus.Sublet => "This car is at a specialist shop.",
                CarStatus.OnTestDrive => "This car is out on a test drive.",
                _ => "This car isn't on the lot.",
            });
            return;
        }

        SpotlightCarId = id;
        SpotlightPersonId = 0;
        FocusMap(spot);
    }

    public void LocateStaff(int id)
    {
        if (Sim.FindStaff(id) is not { PersonId: not 0 } staff)
        {
            Notify("This person isn't on shift at the lot.");
            return;
        }
        LocatePerson(staff.PersonId);
    }

    public void LocatePerson(int id)
    {
        if (PersonSpot(id) is not { } spot)
        {
            Notify("This person isn't visible on the lot right now.");
            return;
        }

        SpotlightCarId = 0;
        SpotlightPersonId = id;
        FocusMap(spot);
    }

    private void FocusMap(MapSpot spot)
    {
        CancelParkingMove();
        ChangeFloor(spot.Floor - CurrentFloor);
        _spotlightUntil = Time.GetTicksMsec() + 3500;
        MapFocusRequested?.Invoke(spot);
    }
}
