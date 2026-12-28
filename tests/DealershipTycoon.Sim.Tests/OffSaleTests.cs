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
        var offSale = sim.Cars.Keys.ToArray();
        Assert.NotEmpty(offSale);
        InventoryTests.Run(sim, new TakeCarsOffSaleCommand(offSale));
        var events = new List<SimEvent>();

        for (int i = 0; i < SimTime.TicksPerDay * 3; i++)
        {
            sim.Tick();
            if (sim.PendingEventCount > 100) sim.DrainEvents(events);
        }

        sim.DrainEvents(events);
        // Walk-in sellers may replenish stock after the original group was taken off sale.
        Assert.DoesNotContain(events.OfType<CarSold>(), sale => offSale.Contains(sale.CarId));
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

    private static People.StaffMember EnsurePorterOnShift(Simulation sim)
    {
        var porter = sim.Staff.FirstOrDefault(s => s.Role == "porter");
        if (porter is null)
        {
            var candidate = sim.State.Candidates.FirstOrDefault(c => c.Role == "porter")
                ?? new People.StaffMember(sim.State.NewId(), "Test Porter", "porter", 0.5, [], 35);
            if (!sim.State.Candidates.Contains(candidate))
            {
                sim.State.MutableCandidates.Add(candidate);
            }

            InventoryTests.Run(sim, new HireCommand(candidate.Id));
            porter = candidate;
        }

        for (int i = 0; i < SimTime.TicksPerHour * 4 && !sim.StaffOnShift("porter").Any(); i++)
        {
            sim.Tick();
        }

        Assert.Contains(porter, sim.StaffOnShift("porter"));
        return porter;
    }

    private static void TickUntilSettled(Simulation sim, int maxTicks = SimTime.TicksPerHour * 3)
    {
        for (int i = 0; i < maxTicks; i++)
        {
            sim.Tick();
            if (!sim.HasPorterWork() && !sim.Cars.Values.Any(c => c.Status == CarStatus.Moving))
            {
                return;
            }
        }
    }

    private static Simulation OverflowLot(int offSaleSpaces, out List<ParkingStall> offSaleStalls)
    {
        var sim = Lot();
        InventoryTests.Run(sim, new SetArrivalStandardCommand(0, false));
        EnsurePorterOnShift(sim);

        // Mark all currently free spaces as OffSale so Display is exactly full.
        var free = sim.World.Floors.SelectMany(f => f.Stalls).Where(s => s.IsFree).OrderBy(s => s.Id).ToList();
        Assert.True(free.Count >= offSaleSpaces);
        offSaleStalls = free.Take(offSaleSpaces).ToList();
        var extra = free.Skip(offSaleSpaces).ToList();
        InventoryTests.Run(sim, new SetStallRoleCommand(offSaleStalls.Select(s => s.Id).ToList(), StallRole.OffSale));
        if (extra.Count > 0)
        {
            InventoryTests.Run(sim, new SetStallRoleCommand(extra.Select(s => s.Id).ToList(), StallRole.ServiceQueue));
        }

        Assert.Null(sim.FreeDisplayStall());
        return sim;
    }

    [Fact]
    public void Porters_move_overflow_cars_from_off_sale_to_open_display_spaces()
    {
        var sim = OverflowLot(offSaleSpaces: 1, out var offSaleStalls);
        var overflow = InventoryTests.BuyCar(sim);
        Assert.False(overflow.HeldOffSale);
        Assert.Equal(offSaleStalls[0].Id, overflow.StallId);
        Assert.False(sim.IsForSale(overflow));

        // Free one Display stall by wholesaling a car that isn't mid-deal.
        var displayCar = sim.Cars.Values.First(c => c.Id != overflow.Id && sim.IsForSale(c) && !sim.HasShopper(c.Id));
        InventoryTests.Run(sim, new WholesaleCarCommand(displayCar.Id));

        TickUntilSettled(sim);

        Assert.Equal(CarStatus.OnStall, overflow.Status);
        Assert.Equal(StallRole.Display, RoleOf(sim, overflow));
        Assert.True(sim.IsForSale(overflow));
        Assert.True(offSaleStalls[0].IsFree);
    }

    [Fact]
    public void Porters_do_not_move_held_manual_off_sale_or_repair_cars_to_display()
    {
        var sim = Lot();
        InventoryTests.Run(sim, new SetArrivalStandardCommand(0, false));
        EnsurePorterOnShift(sim);

        var freeStalls = sim.World.Floors.SelectMany(f => f.Stalls).Where(s => s.IsFree).OrderBy(s => s.Id).Take(3).ToList();
        Assert.Equal(3, freeStalls.Count);
        var offSale1 = freeStalls[0];
        var offSale2 = freeStalls[1];
        var repairSpace = freeStalls[2];
        InventoryTests.Run(sim, new SetStallRoleCommand([offSale1.Id, offSale2.Id], StallRole.OffSale));
        InventoryTests.Run(sim, new SetStallRoleCommand([repairSpace.Id], StallRole.ServiceQueue));

        var saleCars = sim.Cars.Values.Where(c => sim.IsForSale(c) && !c.IsFactoryNew && !sim.HasShopper(c.Id)).OrderBy(c => c.Id).Take(3).ToList();
        Assert.Equal(3, saleCars.Count);
        var ownerHeld = saleCars[0];
        var manualMoved = saleCars[1];
        var inRepair = saleCars[2];

        InventoryTests.Run(sim, new TakeCarOffSaleCommand(ownerHeld.Id));
        var ownerTarget = offSale1.IsFree ? offSale2 : offSale1;
        var manualTarget = offSale1.IsFree ? offSale1 : offSale2;
        InventoryTests.Run(sim, new MoveCarCommand(manualMoved.Id, manualTarget.Id));
        Assert.True(manualMoved.HeldOffSale);
        InventoryTests.Run(sim, new MoveCarCommand(inRepair.Id, repairSpace.Id));
        inRepair.ActiveReconPlan = new Vehicles.ReconPlan { AwaitingApproval = true };
        // Keep a free Display space open so porters would move them if eligible.
        Assert.NotNull(sim.FreeDisplayStall());

        for (int i = 0; i < SimTime.TicksPerHour * 2; i++)
        {
            sim.Tick();
        }

        Assert.NotEqual(StallRole.Display, RoleOf(sim, ownerHeld));
        Assert.NotEqual(StallRole.Display, RoleOf(sim, manualMoved));
        Assert.NotEqual(StallRole.Display, RoleOf(sim, inRepair));
        Assert.True(ownerHeld.HeldOffSale);
        Assert.True(manualMoved.HeldOffSale);
        Assert.Equal(ownerTarget.Id, ownerHeld.StallId);
        Assert.Equal(manualTarget.Id, manualMoved.StallId);
        Assert.Equal(repairSpace.Id, inRepair.StallId);
        Assert.Equal(StallRole.ServiceQueue, RoleOf(sim, inRepair));
    }

    [Fact]
    public void Porters_move_oldest_overflow_car_first_and_chain_multiple_moves()
    {
        var sim = OverflowLot(offSaleSpaces: 2, out var offSaleStalls);
        var older = InventoryTests.BuyCar(sim);
        older.AcquiredDay = sim.Today - 5;
        var newer = InventoryTests.BuyCar(sim);
        newer.AcquiredDay = sim.Today;

        Assert.Equal(StallRole.OffSale, RoleOf(sim, older));
        Assert.Equal(StallRole.OffSale, RoleOf(sim, newer));

        var displayCars = sim.Cars.Values
            .Where(c => c.Id != older.Id && c.Id != newer.Id && sim.IsForSale(c) && !sim.HasShopper(c.Id))
            .Take(2)
            .ToList();
        Assert.Equal(2, displayCars.Count);

        // Open one Display space: older overflow car moves in, newer stays in OffSale.
        InventoryTests.Run(sim, new WholesaleCarCommand(displayCars[0].Id));
        TickUntilSettled(sim);

        Assert.Equal(StallRole.Display, RoleOf(sim, older));
        Assert.True(sim.IsForSale(older));
        Assert.Equal(StallRole.OffSale, RoleOf(sim, newer));
        Assert.False(sim.IsForSale(newer));

        // Open a second Display space: the porter moves the newer car too.
        InventoryTests.Run(sim, new WholesaleCarCommand(displayCars[1].Id));
        TickUntilSettled(sim);

        Assert.Equal(StallRole.Display, RoleOf(sim, newer));
        Assert.True(sim.IsForSale(newer));
        Assert.All(offSaleStalls, s => Assert.True(s.IsFree));
    }

    [Fact]
    public void Firing_a_porter_walking_to_a_car_does_not_strand_the_move()
    {
        var sim = Lot();
        // Ensure exactly one porter on shift so firing leaves zero porters and flushes the requeued move.
        foreach (var extraPorter in sim.Staff.Where(s => s.Role == "porter").Skip(1).ToList())
        {
            InventoryTests.Run(sim, new FireCommand(extraPorter.Id));
        }

        var porter = EnsurePorterOnShift(sim);
        var car = ParkedCar(sim);
        var target = sim.World.Floors.SelectMany(f => f.Stalls).First(s => s.IsFree && s.Id != car.StallId);

        InventoryTests.Run(sim, new MoveCarCommand(car.Id, target.Id));
        for (int i = 0; i < 10; i++)
        {
            var mind = sim.FindPerson(porter.PersonId)?.Staff;
            if (mind is { Task: People.StaffTask.GoingToCar }) break;
            sim.Tick();
        }

        Assert.Equal(People.StaffTask.GoingToCar, sim.FindPerson(porter.PersonId)?.Staff?.Task);
        InventoryTests.Run(sim, new FireCommand(porter.Id));
        sim.Tick();

        Assert.Equal(CarStatus.OnStall, car.Status);
        Assert.Equal(target.Id, car.StallId);
        Assert.Equal(0, target.ReservedForCarId);
    }
}
