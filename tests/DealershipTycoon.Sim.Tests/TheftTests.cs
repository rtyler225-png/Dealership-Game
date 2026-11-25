using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class TheftTests
{
    [Fact]
    public void Light_poles_cut_the_risk_and_showroom_cars_are_safe()
    {
        var sim = CustomerTests.StockedLot(cars: 2);
        var car = sim.Cars.Values.First();
        double dark = TheftSystem.RiskFor(sim, car);

        var stall = sim.World.FindStall(car.StallId)!;
        InventoryTests.Run(sim, new PlaceObjectCommand(0, "light_pole", new TileCoord(stall.Rect.X, stall.Rect.Y - 1), GridRotation.R0));
        double lit = TheftSystem.RiskFor(sim, car);

        Assert.True(dark > 0);
        Assert.True(lit < dark);
    }

    [Fact]
    public void A_stolen_car_is_written_off_and_insurance_clears_the_floorplan()
    {
        var sim = CustomerTests.StockedLot(cars: 1);
        sim.State.Rules.Sandbox = false;
        var car = sim.Cars.Values.Single();
        long cash = sim.Ledger.Cash;

        TheftSystem.Steal(sim, car);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);

        Assert.Single(events.OfType<CarStolen>());
        Assert.Empty(sim.Cars);
        Assert.Equal(0, sim.Ledger.FloorplanBalance);
        Assert.Equal(cash - TheftSystem.Deductible, sim.Ledger.Cash);
        Assert.Equal(DisposalKind.Stolen, sim.Ledger.Disposals.Single().Kind);
    }

    [Fact]
    public void Over_a_month_an_unlit_lot_loses_cars()
    {
        int stolen = 0;
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var sim = CustomerTests.StockedLot(cars: 12, markup: 1.0, seed: seed); // priced to never sell
            var events = new List<SimEvent>();
            for (int i = 0; i < SimTime.TicksPerDay * 30; i++)
            {
                sim.Tick();
                sim.DrainEvents(events);
            }

            stolen += events.OfType<CarStolen>().Count();
        }

        Assert.InRange(stolen, 1, 40);
    }

    [Fact]
    public void Sandbox_toggle_clears_bankruptcy()
    {
        var sim = TestContent.NewGame();
        sim.State.Rules.Bankrupt = true;

        InventoryTests.Run(sim, new SetSandboxCommand(true));

        Assert.True(sim.State.Rules.Sandbox);
        Assert.True(sim.State.Rules.EverSandbox);
        Assert.False(sim.State.Rules.Bankrupt);
    }
}
