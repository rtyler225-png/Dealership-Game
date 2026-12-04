using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

/// <summary>What may be on sale: nothing waiting on a repair, and new arrivals only if they meet the standard.</summary>
public class SaleStandardTests
{
    private static Simulation Store()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        return sim;
    }

    private static Car OnSale(Simulation sim) => sim.Cars.Values.Where(sim.IsForSale).OrderBy(c => c.Id).First();

    private static Simulation LotWithStandard(int minimum)
    {
        var sim = CustomerTests.StockedLot(cars: 0);
        InventoryTests.AddStalls(sim, 4);
        InventoryTests.Run(sim, new SetArrivalStandardCommand(minimum, false));
        return sim;
    }

    [Fact]
    public void A_car_in_the_repair_line_is_off_sale_until_it_leaves_the_line()
    {
        var sim = Store();
        var car = OnSale(sim);

        InventoryTests.Run(sim, new SendToReconCommand(car.Id));
        Assert.False(sim.IsForSale(car));
        Assert.False(sim.CanPutOnSale(car));
        Assert.False(new PutCarOnSaleCommand(car.Id).Execute(sim).Succeeded);

        InventoryTests.Run(sim, new PullCarsFromRepairLineCommand([car.Id]));
        Assert.True(sim.IsForSale(car));
    }

    [Fact]
    public void A_repaired_car_goes_back_on_sale_but_one_the_owner_took_off_stays_off()
    {
        var sim = Store();
        var car = OnSale(sim);
        var held = sim.Cars.Values.Where(sim.IsForSale).OrderBy(c => c.Id).Skip(1).First();
        InventoryTests.Run(sim, new TakeCarOffSaleCommand(held.Id));
        InventoryTests.Run(sim, new SendCarsToReconCommand([car.Id, held.Id]));

        var done = new HashSet<int>();
        var events = new List<SimEvent>();
        for (int tick = 0; tick < SimTime.TicksPerDay * 6 && done.Count < 2; tick++)
        {
            sim.Tick();
            sim.DrainEvents(events);
            foreach (var approval in events.OfType<ReconApprovalNeeded>()) new ApproveReconPlanCommand(approval.CarId).Execute(sim);
            foreach (var finished in events.OfType<ReconFinished>()) done.Add(finished.CarId);
            events.Clear();
        }

        Assert.Equal(2, done.Count);
        Assert.False(sim.IsForSale(held));
        Assert.True(held.HeldOffSale);
        Assert.False(sim.IsAwaitingRepair(car));
        Assert.False(car.HeldOffSale);
    }

    [Fact]
    public void Skipping_a_paused_repair_plan_makes_the_car_sellable_again()
    {
        var sim = Store();
        var car = OnSale(sim);
        car.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        Assert.False(sim.IsForSale(car));

        Assert.True(new SkipRepairsOnCarsCommand([car.Id]).Execute(sim) is { Succeeded: true });

        Assert.Null(car.ActiveReconPlan);
        Assert.True(sim.IsForSale(car));
    }

    [Fact]
    public void An_arrival_below_the_standard_is_held_off_sale()
    {
        var sim = LotWithStandard(100);

        var car = InventoryTests.BuyCar(sim);

        Assert.True(car.HeldOffSale);
        Assert.True(car.HeldForStandard);
        Assert.False(sim.IsForSale(car));
    }

    [Fact]
    public void An_arrival_goes_straight_on_sale_when_there_is_no_standard()
    {
        var sim = LotWithStandard(0);

        var car = InventoryTests.BuyCar(sim);

        Assert.False(car.HeldOffSale);
    }

    [Fact]
    public void Lowering_the_standard_releases_held_cars_but_not_ones_the_owner_took_off()
    {
        var sim = LotWithStandard(100);
        var held = InventoryTests.BuyCar(sim);
        var chosen = InventoryTests.BuyCar(sim);
        InventoryTests.Run(sim, new TakeCarOffSaleCommand(chosen.Id));

        InventoryTests.Run(sim, new SetArrivalStandardCommand(0, false));

        Assert.False(held.HeldOffSale);
        Assert.True(chosen.HeldOffSale);
    }

    [Fact]
    public void Marking_a_cars_space_off_sale_stops_it_selling_and_offers_only_to_put_it_back()
    {
        var sim = Store();
        var car = OnSale(sim);

        InventoryTests.Run(sim, new SetStallRoleCommand([car.StallId], Grid.StallRole.OffSale));

        Assert.False(sim.IsForSale(car));
        Assert.False(sim.CanTakeOffSale(car));
        Assert.True(sim.CanPutOnSale(car));
    }

    [Fact]
    public void The_standard_and_a_held_car_survive_a_save()
    {
        var sim = LotWithStandard(100);
        InventoryTests.Run(sim, new SetArrivalStandardCommand(85, true));
        var car = InventoryTests.BuyCar(sim);

        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        Assert.Equal(85, loaded.State.Rules.MinSaleCondition);
        Assert.True(loaded.State.Rules.HoldKnownProblems);
        Assert.Equal(car.HeldForStandard, loaded.FindCar(car.Id)!.HeldForStandard);
    }
}
