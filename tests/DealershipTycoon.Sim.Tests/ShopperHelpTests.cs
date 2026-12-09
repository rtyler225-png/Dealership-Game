using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim.Tests;

public class ShopperHelpTests
{
    [Fact]
    public void A_shopper_who_finds_a_car_goes_up_to_a_free_salesperson()
    {
        var (sim, seller) = StoreWithSalesperson();
        var staff = sim.FindPerson(seller.PersonId)!;
        var (shopper, car) = ShopperDoneLooking(sim);
        var apart = staff.Position.DistanceTo(shopper.Position);

        sim.Tick();

        Assert.Equal(CustomerState.WithSalesperson, shopper.Customer!.State);
        Assert.Equal(shopper.Id, staff.Staff!.CustomerId);
        Assert.Equal(car.Id, staff.Staff.CarId);
        Assert.True(shopper.IsMoving);
        Assert.True(staff.IsMoving);
        for (int t = 0; t < SimTime.TicksPerHour && (shopper.IsMoving || staff.IsMoving); t++) sim.Tick();
        Assert.True(staff.Position.DistanceTo(shopper.Position) < Math.Min(4, apart));
        for (int t = 0; t < SimTime.TicksPerHour && car.Status != CarStatus.OnTestDrive; t++) sim.Tick();

        Assert.Equal(CarStatus.OnTestDrive, car.Status);
    }

    [Fact]
    public void With_everyone_busy_a_shopper_waits_in_the_showroom()
    {
        var (sim, seller) = StoreWithSalesperson();
        var staff = sim.FindPerson(seller.PersonId)!;
        staff.Staff!.Task = StaffTask.UsingNeed;
        staff.Staff.TaskUntil = long.MaxValue;
        var (shopper, _) = ShopperDoneLooking(sim);

        for (int t = 0; t < SimTime.TicksPerHour && shopper.Customer!.State != CustomerState.WaitingForHelp; t++)
        {
            sim.Tick();
        }

        Assert.Equal(CustomerState.WaitingForHelp, shopper.Customer!.State);
        Assert.Equal("showroom", sim.RoomsOn(0).RoomAt(TileCoord.FromWorld(shopper.Position))?.TypeId);
    }

    [Fact]
    public void Disqualified_loan_shoppers_are_not_greeted_by_salespeople()
    {
        var (sim, seller) = StoreWithSalesperson();
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, Economy.CreditGrade.Fair, 20));
        var disqualified = sim.AddPerson(PersonKind.Customer, new TileCoord(12, sim.World.LotBounds.Bottom).Center);
        disqualified.Customer = new CustomerMind
        {
            Credit = Economy.CreditGrade.Bad,
            CreditScore = 450,
            CanPutDown = 10,
            Budget = 12_000,
            WantedDemographic = null,
            PatienceMinutes = 40,
            Haggle = HaggleStyle.Normal,
            CarsToBrowse = 3,
            Entrance = new TileCoord(12, sim.World.LotBounds.Bottom),
            State = CustomerState.Arriving,
            StateUntil = sim.Clock.Tick + 100,
        };

        sim.Tick();

        var staffPerson = sim.FindPerson(seller.PersonId)!;
        Assert.Equal(0, staffPerson.Staff!.CustomerId);
        Assert.Equal(0, disqualified.Customer.SalespersonId);
    }

    /// <summary>An open, stocked lot with a showroom and one salesperson standing idle in it.</summary>
    internal static (Simulation, StaffMember) StoreWithSalesperson()
    {
        var sim = CustomerTests.StockedLot(cars: 8, markup: -.2);
        var room = new TileRect(10, 9, 8, 6);
        InventoryTests.Run(sim,
            new PaintFloorCommand(0, room, "linoleum"),
            new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(room.X, room.Y), new TileCoord(room.Right, room.Bottom)), EdgeKind.Wall),
            new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(13, 14), Direction.South)], EdgeKind.Door),
            new PlaceObjectCommand(0, "reception_desk", new TileCoord(11, 10), GridRotation.R0),
            new PlaceObjectCommand(0, "waiting_sofa", new TileCoord(15, 10), GridRotation.R0));
        var seller = StaffTests.Hire(sim, "salesperson");
        while (!sim.IsStoreOpen) sim.Tick();
        for (int t = 0; t < SimTime.TicksPerHour && sim.FindPerson(seller.PersonId)?.Staff?.Task != StaffTask.Idle; t++)
        {
            sim.Tick();
        }

        Assert.Equal(StaffTask.Idle, sim.FindPerson(seller.PersonId)!.Staff!.Task);
        sim.FindPerson(seller.PersonId)!.Staff!.TaskUntil = long.MaxValue;
        return (sim, seller);
    }

    /// <summary>A shopper at the end of a look round, ready to buy a car they liked.</summary>
    internal static (Person, Car) ShopperDoneLooking(Simulation sim)
    {
        var car = sim.Cars.Values.Where(sim.IsForSale).OrderBy(c => c.Id).First(c => !c.BatteryFlat);
        var entrance = new TileCoord(10, sim.World.LotBounds.Bottom);
        var person = sim.AddPerson(PersonKind.Customer, sim.ViewingSpot(car, entrance.Center)!.Value.Center);
        person.Customer = new CustomerMind
        {
            Budget = 50_000, WantedDemographic = null, PatienceMinutes = 240, Haggle = HaggleStyle.Normal,
            CarsToBrowse = 1, Entrance = entrance, State = CustomerState.Looking, TargetCarId = 0,
            GreetedBySalesperson = true,
        };
        person.Customer.MutableSeenCars.Add(car.Id);
        person.Customer.MutableShortlist.Add(new ShortlistEntry(car.Id, 50_000, 1));
        return (person, car);
    }
}
