using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Dragging the parking space tool lays out a row of spaces.</summary>
public class StallRowTests
{
    [Theory]
    [InlineData(GridRotation.R0, 19, 0, 7)]
    [InlineData(GridRotation.R180, -6, 0, 3)]
    [InlineData(GridRotation.R90, 0, 9, 4)]
    public void A_row_runs_side_by_side_toward_the_drag(GridRotation rotation, int dx, int dy, int count)
    {
        var first = new TileCoord(40, 40);

        var row = BuildRules.StallRow(first, new TileCoord(40 + dx, 40 + dy), rotation);

        Assert.Equal(count, row.Count);
        Assert.Equal(first, row[0]);
        var spaces = row.Select(origin => BuildRules.StallFootprint(origin, rotation)).ToList();
        for (int i = 1; i < spaces.Count; i++)
        {
            // Each touches the one before it without overlapping.
            Assert.DoesNotContain(spaces[i].Tiles(), spaces[i - 1].Tiles().Contains);
            Assert.Equal(BuildRules.StallWidth, Math.Abs(row[i].X - row[i - 1].X) + Math.Abs(row[i].Y - row[i - 1].Y));
        }
    }

    [Fact]
    public void A_drag_shorter_than_half_a_space_places_one_and_a_very_long_one_stops()
    {
        var first = new TileCoord(10, 10);

        Assert.Single(BuildRules.StallRow(first, new TileCoord(11, 10), GridRotation.R0));
        Assert.Equal(BuildRules.MaxStallRow, BuildRules.StallRow(first, new TileCoord(500, 10), GridRotation.R0).Count);
    }

    [Fact]
    public void A_row_leaves_out_what_will_not_fit_and_pays_for_the_rest()
    {
        var sim = TestContent.NewGame();
        InventoryTests.Run(sim, new PaintFloorCommand(0, new TileRect(10, 10, 15, 6), "asphalt"));
        InventoryTests.Run(sim, new PlaceStallCommand(0, new TileCoord(16, 10), GridRotation.R0));
        long cash = sim.Ledger.Cash;
        int before = sim.World.Ground.Stalls.Count();
        var row = BuildRules.StallRow(new TileCoord(10, 10), new TileCoord(22, 10), GridRotation.R0);

        var events = InventoryTests.Run(sim, new PlaceStallsCommand(0, row, GridRotation.R0));

        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Equal(before + 4, sim.World.Ground.Stalls.Count());
        Assert.Equal(cash - 4 * sim.Content.Balance.Building.StallCost, sim.Ledger.Cash);
    }

    [Fact]
    public void A_row_with_nowhere_to_go_says_why()
    {
        var sim = TestContent.NewGame();
        var row = BuildRules.StallRow(new TileCoord(-50, -50), new TileCoord(-40, -50), GridRotation.R0);

        var events = InventoryTests.Run(sim, new PlaceStallsCommand(0, row, GridRotation.R0));

        Assert.Equal("You can only build on your lot.", Assert.Single(events.OfType<CommandRejected>()).Reason);
    }
}
