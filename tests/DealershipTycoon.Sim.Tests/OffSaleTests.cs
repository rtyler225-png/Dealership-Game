using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Taking cars off sale and the kinds of parking space.</summary>
public class OffSaleTests
{
    /// <summary>The mid-size store with every space for sale, so each test says which spaces are for something else.</summary>
    private static Simulation Lot()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 3);
        InventoryTests.Run(sim, new SetStallRoleCommand(sim.World.Ground.Stalls.Select(s => s.Id).ToList(), StallRole.Display));
        return sim;
    }

    private static Car ParkedCar(Simulation sim) =>
        sim.Cars.Values.Where(sim.IsForSale).OrderBy(c => c.Id).First();

    private static ParkingStall FreeSpace(Simulation sim, StallRole role)
    {
        var space = sim.World.Floors.SelectMany(f => f.Stalls).First(s => s.IsFree);
        InventoryTests.Run(sim, new SetStallRoleCommand([space.Id], role));
        return space;
    }

    private static StallRole RoleOf(Simulation sim, Car car) => sim.World.FindStall(car.StallId)!.Role;

    private static void Settle(Simulation sim)
    {
        // A porter on shift drives the car over; without one it is moved at once.
        for (int i = 0; i < SimTime.TicksPerHour * 2 && sim.Cars.Values.Any(c => c.Status == CarStatus.Moving); i++)
        {
            sim.Tick();
        }
    }

    [Fact]
    public void Taking_a_car_off_sale_moves_it_to_an_off_sale_space()
    {
        var sim = Lot();
        var car = ParkedCar(sim);
        var space = FreeSpace(sim, StallRole.OffSale);

        InventoryTests.Run(sim, new TakeCarOffSaleCommand(car.Id));
        Settle(sim);

        Assert.Equal(space.Id, car.StallId);
        Assert.True(car.HeldOffSale);
        Assert.False(sim.IsForSale(car));
    }

    [Fact]
    public void With_no_space_to_go_to_the_car_stays_and_is_still_not_for_sale()
    {
        var sim = Lot();
        var car = ParkedCar(sim);
        int stall = car.StallId;

        var events = InventoryTests.Run(sim, new TakeCarOffSaleCommand(car.Id));

        Assert.Equal(stall, car.StallId);
        Assert.False(sim.IsForSale(car));
        Assert.False(Assert.Single(events.OfType<NoSpaceToMoveTo>()).ForSale);
    }

    [Fact]
    public void Putting_a_car_back_on_sale_returns_it_to_a_for_sale_space()
    {
        var sim = Lot();
        var car = ParkedCar(sim);
        FreeSpace(sim, StallRole.OffSale);
        InventoryTests.Run(sim, new TakeCarOffSaleCommand(car.Id));
        Settle(sim);

        InventoryTests.Run(sim, new PutCarOnSaleCommand(car.Id));
        Settle(sim);

        Assert.Equal(StallRole.Display, RoleOf(sim, car));
        Assert.True(sim.IsForSale(car));
    }

    [Fact]
    public void Moving_a_car_into_a_for_sale_space_puts_it_on_sale()
    {
        var sim = Lot();
        var car = ParkedCar(sim);
        InventoryTests.Run(sim, new TakeCarOffSaleCommand(car.Id));
        var space = sim.World.Floors.SelectMany(f => f.Stalls).First(s => s.IsFree);

        InventoryTests.Run(sim, new MoveCarCommand(car.Id, space.Id));
        Settle(sim);

        Assert.False(car.HeldOffSale);
        Assert.True(sim.IsForSale(car));
    }

    [Fact]
    public void A_car_is_only_for_sale_in_a_for_sale_space()
    {
        var sim = Lot();
        var car = ParkedCar(sim);

        InventoryTests.Run(sim, new SetStallRoleCommand([car.StallId], StallRole.OffSale));
        Assert.False(sim.IsForSale(car));

        InventoryTests.Run(sim, new SetStallRoleCommand([car.StallId], StallRole.Display));
        Assert.True(sim.IsForSale(car));
    }

    [Fact]
    public void An_off_sale_car_sent_for_repair_waits_in_a_repair_space()
    {
        var sim = Lot();
        Assert.True(sim.CanRecon);
        var car = sim.Cars.Values.Where(c => sim.IsForSale(c) && !c.IsFactoryNew).OrderBy(c => c.Id).First();
        var offSale = FreeSpace(sim, StallRole.OffSale);
        var repair = FreeSpace(sim, StallRole.ServiceQueue);
        InventoryTests.Run(sim, new TakeCarOffSaleCommand(car.Id));
        Settle(sim);
        Assert.Equal(offSale.Id, car.StallId);

        InventoryTests.Run(sim, new SendCarsToReconCommand([car.Id]));
        Settle(sim);

        Assert.Equal(repair.Id, car.StallId);
        Assert.Contains(car.Id, sim.State.ReconQueue);

        InventoryTests.Run(sim, new PullCarsFromRepairLineCommand([car.Id]));
        Settle(sim);
        Assert.Equal(offSale.Id, car.StallId);
    }

    [Fact]
    public void Nobody_buys_a_car_that_is_off_sale()
    {
        var sim = Lot();
        InventoryTests.Run(sim, new TakeCarsOffSaleCommand(sim.Cars.Keys.ToList()));
        var events = new List<SimEvent>();

        for (int i = 0; i < SimTime.TicksPerDay * 3; i++)
        {
            sim.Tick();
            if (sim.PendingEventCount > 100) sim.DrainEvents(events);
        }

        sim.DrainEvents(events);
        Assert.Empty(events.OfType<CarSold>());
    }

    [Fact]
    public void Off_sale_cars_and_space_kinds_survive_save_and_load()
    {
        var sim = Lot();
        var car = ParkedCar(sim);
        var space = FreeSpace(sim, StallRole.OffSale);
        InventoryTests.Run(sim, new TakeCarOffSaleCommand(car.Id));
        Settle(sim);

        var loaded = Simulation.FromSave(TestContent.Database, Save.SaveSerializer.Deserialize(Save.SaveSerializer.Serialize(sim.CreateSave())));

        Assert.True(loaded.FindCar(car.Id)!.HeldOffSale);
        Assert.Equal(StallRole.OffSale, loaded.World.FindStall(space.Id)!.Role);
        Assert.False(loaded.IsForSale(loaded.FindCar(car.Id)!));
    }

    [Fact]
    public void Moving_a_space_keeps_its_kind()
    {
        var sim = Lot();
        var space = FreeSpace(sim, StallRole.OffSale);

        InventoryTests.Run(sim, new MoveStallCommand(space.Level, space.Id, new TileCoord(space.Rect.X, space.Rect.Y), space.Rotation));

        Assert.Equal(StallRole.OffSale, sim.World.FindStall(space.Id)!.Role);
    }
}
