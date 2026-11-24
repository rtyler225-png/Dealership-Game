using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Tests;

public class CoreTests
{
    [Fact]
    public void Sim_assembly_never_references_godot()
    {
        var references = typeof(Simulation).Assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty);

        Assert.DoesNotContain(references, name => name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Same_seed_gives_same_sequence_and_state_resumes_it()
    {
        var a = new SimRandom(42);
        var b = new SimRandom(42);
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(a.NextULong(), b.NextULong());
        }

        var resumed = SimRandom.FromState(a.GetState());
        Assert.Equal(a.NextDouble(), resumed.NextDouble());
    }

    [Fact]
    public void Random_ints_stay_in_range()
    {
        var rng = new SimRandom(7);
        for (int i = 0; i < 10_000; i++)
        {
            Assert.InRange(rng.NextInt(6), 0, 5);
            Assert.InRange(rng.Range(-3, 3), -3, 2);
            Assert.InRange(rng.NextDouble(), 0.0, 0.9999999999);
        }
    }

    [Fact]
    public void Edges_between_neighbors_share_one_coordinate()
    {
        var tile = new TileCoord(5, 5);

        Assert.Equal(EdgeCoord.Of(tile, Direction.East), EdgeCoord.Of(tile.Neighbor(Direction.East), Direction.West));
        Assert.Equal(EdgeCoord.Of(tile, Direction.South), EdgeCoord.Of(tile.Neighbor(Direction.South), Direction.North));

        var (first, second) = EdgeCoord.Of(tile, Direction.North).AdjacentTiles;
        Assert.Equal(new TileCoord(5, 4), first);
        Assert.Equal(tile, second);
    }

    [Theory]
    [InlineData(GridRotation.R0, 3, 1)]
    [InlineData(GridRotation.R90, 1, 3)]
    [InlineData(GridRotation.R180, 3, 1)]
    [InlineData(GridRotation.R270, 1, 3)]
    public void Rotated_footprint_cells_fill_the_rotated_size(GridRotation rotation, int expectedWidth, int expectedHeight)
    {
        var (w, h) = rotation.RotateSize(3, 1);
        Assert.Equal((expectedWidth, expectedHeight), (w, h));

        var cells = new[] { new TileCoord(0, 0), new TileCoord(1, 0), new TileCoord(2, 0) }
            .Select(c => rotation.RotateCell(c, 3, 1))
            .ToHashSet();

        Assert.Equal(3, cells.Count);
        Assert.All(cells, c => Assert.True(new TileRect(0, 0, w, h).Contains(c)));
    }

    [Fact]
    public void Rotating_four_times_returns_to_start()
    {
        var r = GridRotation.R0;
        for (int i = 0; i < 4; i++)
        {
            r = r.Clockwise();
        }

        Assert.Equal(GridRotation.R0, r);
        Assert.Equal(Direction.South, GridRotation.R90.Rotate(Direction.East));
    }

    [Fact]
    public void World_tile_lookup_floors_negative_positions()
    {
        Assert.Equal(new TileCoord(-1, 0), TileCoord.FromWorld(new WorldPos(-0.1, 0.9)));
        Assert.Equal(new TileCoord(3, 7), TileCoord.FromWorld(new WorldPos(3.99, 7.0)));
    }
}
