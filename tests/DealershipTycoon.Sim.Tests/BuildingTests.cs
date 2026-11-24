using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class BuildingTests
{
    private static Simulation Run(Simulation sim, params ISimCommand[] commands)
    {
        foreach (var command in commands)
        {
            sim.Commands.Enqueue(command);
        }

        sim.ProcessCommands();
        return sim;
    }

    private static List<SimEvent> Drain(Simulation sim)
    {
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        return events;
    }

    /// <summary>Builds a closed 6x5 room with its top-left corner at (x, y).</summary>
    internal static void BuildRoom(Simulation sim, int x, int y, int w = 6, int h = 5)
    {
        Run(sim,
            new PaintFloorCommand(0, new TileRect(x, y, w, h), "linoleum"),
            new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(x, y), new TileCoord(x + w, y + h)), EdgeKind.Wall));
    }

    [Fact]
    public void Painting_floor_costs_per_changed_tile_and_skips_the_road()
    {
        var sim = TestContent.NewGame();
        long cash = sim.Ledger.Cash;

        // Tiles (20..21, 33..36): 33-34 are on the lot, 35 is sidewalk (off-lot), 36 is road.
        Run(sim, new PaintFloorCommand(0, new TileRect(20, 33, 2, 4), "asphalt"));

        Assert.Empty(Drain(sim).OfType<CommandRejected>());
        Assert.Equal("asphalt", sim.Content.FloorType(sim.World.Ground.GetFloor(new TileCoord(20, 33)))!.Id);
        Assert.Equal("road", sim.Content.FloorType(sim.World.Ground.GetFloor(new TileCoord(20, 36)))!.Id);
        Assert.Equal(cash - 4 * 6, sim.Ledger.Cash);
    }

    [Fact]
    public void Painting_only_off_lot_is_rejected()
    {
        var sim = TestContent.NewGame();

        Run(sim, new PaintFloorCommand(0, new TileRect(0, 37, 3, 2), "asphalt"));

        var rejected = Assert.IsType<CommandRejected>(Assert.Single(Drain(sim)));
        Assert.Contains("your lot", rejected.Reason);
    }

    [Fact]
    public void Closed_walls_make_a_room_and_objects_name_it()
    {
        var sim = TestContent.NewGame();
        BuildRoom(sim, 10, 10);

        var rooms = sim.RoomsOn(0);
        var room = Assert.Single(rooms.Rooms);
        Assert.Equal(30, room.Tiles.Count);
        Assert.Null(room.TypeId);
        Assert.True(rooms.IsIndoor(new TileCoord(12, 12)));
        Assert.False(rooms.IsIndoor(new TileCoord(9, 12)));

        Run(sim,
            new PlaceObjectCommand(0, "desk", new TileCoord(11, 11), GridRotation.R0),
            new PlaceObjectCommand(0, "chair", new TileCoord(11, 12), GridRotation.R0),
            new PlaceObjectCommand(0, "chair", new TileCoord(12, 12), GridRotation.R0));

        Assert.Empty(Drain(sim).OfType<CommandRejected>());
        Assert.Equal("sales_office", sim.RoomsOn(0).Rooms.Single().TypeId);
    }

    [Fact]
    public void A_door_still_encloses_the_room()
    {
        var sim = TestContent.NewGame();
        BuildRoom(sim, 10, 10);
        Run(sim, new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(12, 14), Direction.South)], EdgeKind.Door));

        Assert.Empty(Drain(sim).OfType<CommandRejected>());
        Assert.Single(sim.RoomsOn(0).Rooms);
    }

    [Fact]
    public void Doors_need_a_wall()
    {
        var sim = TestContent.NewGame();
        Run(sim, new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(20, 20), Direction.North)], EdgeKind.Door));

        Assert.Contains("into walls", Assert.IsType<CommandRejected>(Assert.Single(Drain(sim))).Reason);
    }

    [Fact]
    public void Indoor_objects_need_a_room_and_outdoor_objects_must_stay_outside()
    {
        var sim = TestContent.NewGame();
        BuildRoom(sim, 10, 10);
        Drain(sim);

        Run(sim, new PlaceObjectCommand(0, "toilet", new TileCoord(30, 25), GridRotation.R0));
        Assert.Contains("indoors", Assert.IsType<CommandRejected>(Assert.Single(Drain(sim))).Reason);

        Run(sim, new PlaceObjectCommand(0, "light_pole", new TileCoord(12, 12), GridRotation.R0));
        Assert.Contains("outdoors", Assert.IsType<CommandRejected>(Assert.Single(Drain(sim))).Reason);
    }

    [Fact]
    public void Stalls_need_pavement_and_rotate()
    {
        var sim = TestContent.NewGame();

        // Grass at (5, 9).
        Run(sim, new PlaceStallCommand(0, new TileCoord(5, 9), GridRotation.R0));
        Assert.Contains("pavement", Assert.IsType<CommandRejected>(Assert.Single(Drain(sim))).Reason);

        // Gravel from (10, 20).
        Run(sim, new PlaceStallCommand(0, new TileCoord(10, 20), GridRotation.R90));
        Assert.Empty(Drain(sim));
        var stall = Assert.Single(sim.World.Ground.Stalls);
        Assert.Equal(new TileRect(10, 20, 6, 3), stall.Rect);
    }

    [Fact]
    public void Things_cannot_overlap_and_walls_cannot_cut_them()
    {
        var sim = TestContent.NewGame();
        Run(sim, new PlaceStallCommand(0, new TileCoord(10, 20), GridRotation.R0));
        Drain(sim);

        Run(sim, new PlaceStallCommand(0, new TileCoord(11, 22), GridRotation.R0));
        Assert.Contains("already", Assert.IsType<CommandRejected>(Assert.Single(Drain(sim))).Reason);

        Run(sim, new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(10, 22), Direction.East)], EdgeKind.Wall));
        Assert.Contains("cut", Assert.IsType<CommandRejected>(Assert.Single(Drain(sim))).Reason);
    }

    [Fact]
    public void Demolish_refunds_half()
    {
        var sim = TestContent.NewGame();
        Run(sim, new PlaceObjectCommand(0, "lot_sign", new TileCoord(20, 30), GridRotation.R0));
        long afterBuild = sim.Ledger.Cash;

        Run(sim, new DemolishAtCommand(0, new TileCoord(21, 30)));

        Assert.Empty(sim.World.Ground.Objects);
        Assert.Equal(afterBuild + 600, sim.Ledger.Cash);
    }

    [Fact]
    public void Demolishing_a_door_leaves_the_wall()
    {
        var sim = TestContent.NewGame();
        BuildRoom(sim, 10, 10);
        var edge = EdgeCoord.Of(new TileCoord(12, 14), Direction.South);
        Run(sim, new BuildEdgesCommand(0, [edge], EdgeKind.Door), new DemolishEdgesCommand(0, [edge]));

        Assert.Equal(EdgeKind.Wall, sim.World.Ground.GetEdge(edge));
    }

    [Fact]
    public void Building_without_cash_is_refused_but_sandbox_is_free()
    {
        var sim = TestContent.NewGame();
        var wholeLot = new TileRect(4, 8, 56, 27);
        sim.Ledger.Post(0, 0, Economy.LedgerCategory.Other, 500 - sim.Ledger.Cash, "test: leave $500");
        Run(sim, new PaintFloorCommand(0, wholeLot, "concrete"));
        Assert.Contains("Not enough cash", Assert.IsType<CommandRejected>(Assert.Single(Drain(sim))).Reason);

        sim.State.Rules.Sandbox = true;
        long cash = sim.Ledger.Cash;
        Run(sim, new PaintFloorCommand(0, wholeLot, "concrete"));
        Assert.Empty(Drain(sim));
        Assert.Equal(cash, sim.Ledger.Cash);
    }

    [Fact]
    public void Buildings_survive_save_and_load()
    {
        var sim = TestContent.NewGame();
        BuildRoom(sim, 10, 10);
        Run(sim,
            new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(12, 14), Direction.South)], EdgeKind.Door),
            new PlaceObjectCommand(0, "reception_desk", new TileCoord(11, 11), GridRotation.R90),
            new PlaceStallCommand(0, new TileCoord(20, 22), GridRotation.R0));

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        Assert.Equal(sim.World.Ground.BuiltEdges().ToList(), loaded.World.Ground.BuiltEdges().ToList());
        Assert.Equal(sim.World.Ground.Objects.Single(), loaded.World.Ground.Objects.Single());
        Assert.Equal(sim.World.Ground.Stalls.Single().Rect, loaded.World.Ground.Stalls.Single().Rect);
        Assert.Equal("showroom", loaded.RoomsOn(0).Rooms.Single().TypeId);
        Assert.Equal(sim.Ledger.Cash, loaded.Ledger.Cash);
        Assert.Equal(sim.Ledger.Entries.Count, loaded.Ledger.Entries.Count);
        Assert.Equal(sim.State.NextId, loaded.State.NextId);
    }

    [Fact]
    public void Edge_helpers_pick_nearest_edge_and_room_outlines()
    {
        Assert.Equal(EdgeCoord.Of(new TileCoord(3, 3), Direction.East), EdgeCoord.Nearest(new WorldPos(3.9, 3.5)).Edge);
        Assert.Equal(20, EdgeCoord.Between(new TileCoord(0, 0), new TileCoord(6, 4)).Count);
        Assert.Equal(6, EdgeCoord.Between(new TileCoord(0, 2), new TileCoord(6, 2)).Count);
    }
}
