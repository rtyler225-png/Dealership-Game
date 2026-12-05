using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class LandTests
{
    private static Simulation Starter()
    {
        var sim = TestContent.NewGame();
        StarterLot.Build(sim);
        return sim;
    }

    [Fact]
    public void Buying_a_strip_makes_the_lot_bigger_and_costs_by_the_square_meter()
    {
        var sim = Starter();
        var lot = sim.World.LotBounds;
        long cash = sim.Ledger.Cash;
        var outside = new TileRect(lot.Right, lot.Y + 10, 6, 6);
        Assert.False(BuildRules.PaintFloor(sim, 0, outside, "asphalt").Ok);

        InventoryTests.Run(sim, new BuyLandCommand(LandSide.East));

        Assert.Equal(new TileRect(lot.X, lot.Y, lot.Width + 8, lot.Height), sim.World.LotBounds);
        Assert.Equal(cash - 8L * lot.Height * sim.Content.Balance.Building.LandCostPerTile, sim.Ledger.Cash);
        InventoryTests.Run(sim, new PaintFloorCommand(0, outside, "asphalt"));
        Assert.True(BuildRules.PlaceStall(sim, 0, new TileCoord(outside.X, outside.Y), GridRotation.R0).Ok);
    }

    [Fact]
    public void Land_runs_out_at_the_edge_of_the_map()
    {
        var sim = Starter();
        var lot = sim.World.LotBounds;
        Assert.Equal(4, lot.X); // only half a strip to the west

        InventoryTests.Run(sim, new BuyLandCommand(LandSide.West));

        Assert.Equal(0, sim.World.LotBounds.X);
        var (check, strip) = BuildRules.BuyLand(sim, LandSide.West);
        Assert.False(check.Ok);
        Assert.Null(strip);
        Assert.False(new BuyLandCommand(LandSide.West).Execute(sim).Succeeded);
    }

    [Fact]
    public void Land_you_cant_afford_is_refused_and_nothing_changes()
    {
        var sim = Starter();
        var lot = sim.World.LotBounds;
        sim.Pay(Economy.LedgerCategory.Construction, sim.Ledger.Cash - 100, "test");

        Assert.False(new BuyLandCommand(LandSide.East).Execute(sim).Succeeded);
        Assert.Equal(lot, sim.World.LotBounds);
        Assert.Equal(100, sim.Ledger.Cash);
    }

    [Fact]
    public void Land_at_the_back_does_not_make_the_cars_out_front_easier_to_see()
    {
        var sim = Starter();
        var space = sim.World.Ground.Stalls.First();
        double before = sim.StallVisibility(space);

        InventoryTests.Run(sim, new BuyLandCommand(LandSide.North));

        Assert.Equal(before, sim.StallVisibility(space));
    }

    [Fact]
    public void Bought_land_is_still_yours_after_loading()
    {
        var sim = Starter();
        var events = InventoryTests.Run(sim, new BuyLandCommand(LandSide.East), new BuyLandCommand(LandSide.North));
        Assert.Equal(2, events.Count(e => e is LotGrown));

        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        Assert.Equal(sim.World.LotBounds, loaded.World.LotBounds);
    }

    [Theory]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Premade_lots_can_grow_three_times_on_every_open_side(string scenario)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);
        var lot = sim.World.LotBounds;
        sim.Pay(Economy.LedgerCategory.Construction, -1_000_000, "test");

        foreach (var side in new[] { LandSide.West, LandSide.North, LandSide.East })
        {
            for (int i = 0; i < 3; i++) InventoryTests.Run(sim, new BuyLandCommand(side));
            Assert.False(BuildRules.BuyLand(sim, side).Check.Ok);
        }

        Assert.Equal(new TileRect(lot.X - 24, lot.Y - 24, lot.Width + 48, lot.Height + 24), sim.World.LotBounds);
    }
}
