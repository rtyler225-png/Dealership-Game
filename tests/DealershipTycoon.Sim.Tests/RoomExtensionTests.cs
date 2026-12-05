using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Dragging a room box over an existing room makes that room bigger.</summary>
public class RoomExtensionTests
{
    private static List<SimEvent> Room(Simulation sim, int x, int y, int w, int h, string floor = "carpet") =>
        InventoryTests.Run(sim, new BuildRoomCommand(0, new TileRect(x, y, w, h), floor, Direction.South));

    private static int Doors(Simulation sim) =>
        Enumerable.Range(0, 45).SelectMany(x => Enumerable.Range(0, 30), (x, y) => new TileCoord(x, y))
            .SelectMany(t => new[] { EdgeCoord.Of(t, Direction.North), EdgeCoord.Of(t, Direction.West) })
            .Count(e => sim.World.Ground.InBounds(e) && sim.World.Ground.GetEdge(e) == EdgeKind.Door);

    [Fact]
    public void A_box_reaching_out_of_a_room_makes_it_bigger()
    {
        var sim = TestContent.NewGame();
        Room(sim, 10, 10, 6, 5);
        long cash = sim.Ledger.Cash;

        var events = Room(sim, 14, 10, 5, 5, "shop_floor");

        Assert.Empty(events.OfType<CommandRejected>());
        var room = Assert.Single(sim.RoomsOn(0).Rooms);
        Assert.Equal(45, room.Tiles.Count);
        Assert.Equal("carpet", sim.Content.FloorType(sim.World.Ground.GetFloor(new TileCoord(17, 12)))!.Id);
        Assert.Equal(EdgeKind.None, sim.World.Ground.GetEdge(EdgeCoord.Of(new TileCoord(15, 12), Direction.East)));
        Assert.Equal(1, Doors(sim));
        Assert.True(sim.Ledger.Cash < cash);
    }

    [Fact]
    public void A_one_tile_strip_over_a_wall_widens_the_room()
    {
        var sim = TestContent.NewGame();
        Room(sim, 10, 10, 5, 3);

        // One column past the east wall: from the last tile inside to the first outside.
        var events = Room(sim, 14, 10, 2, 1);

        Assert.Empty(events.OfType<CommandRejected>());
        var room = Assert.Single(sim.RoomsOn(0).Rooms);
        Assert.Equal(16, room.Tiles.Count);
        Assert.Equal(1, Doors(sim));
    }

    [Fact]
    public void A_one_tile_strip_on_open_ground_is_too_small_for_a_new_room()
    {
        var sim = TestContent.NewGame();

        var events = Room(sim, 10, 10, 2, 1);

        Assert.Equal("Drag at least 2×2 tiles for a room.", Assert.Single(events.OfType<CommandRejected>()).Reason);
        Assert.Empty(sim.RoomsOn(0).Rooms);
    }

    [Fact]
    public void Extending_past_the_door_puts_a_new_one_on_the_outside()
    {
        var sim = TestContent.NewGame();
        Room(sim, 10, 10, 6, 5);

        // Straight down, over the south door.
        var events = Room(sim, 10, 13, 6, 5);

        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Equal(48, Assert.Single(sim.RoomsOn(0).Rooms).Tiles.Count);
        Assert.Equal(1, Doors(sim));
        Assert.Equal(EdgeKind.Door, sim.World.Ground.GetEdge(BuildRules.RoomDoorEdge(new TileRect(10, 13, 6, 5), Direction.South)));
    }

    [Fact]
    public void A_box_over_two_rooms_and_open_ground_joins_them()
    {
        var sim = TestContent.NewGame();
        Room(sim, 10, 10, 4, 4);
        Room(sim, 14, 10, 4, 4);
        Assert.Equal(2, sim.RoomsOn(0).Rooms.Count);

        var events = Room(sim, 12, 10, 4, 6);

        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Equal(40, Assert.Single(sim.RoomsOn(0).Rooms).Tiles.Count);
    }

    [Fact]
    public void A_box_wholly_inside_or_beside_a_room_still_builds_a_room_of_its_own()
    {
        var sim = TestContent.NewGame();
        Room(sim, 10, 10, 8, 6);
        Room(sim, 18, 10, 4, 4);
        Room(sim, 11, 11, 3, 3);

        Assert.Equal(3, sim.RoomsOn(0).Rooms.Count);
    }

    [Fact]
    public void An_outdoor_object_in_the_way_stops_it()
    {
        var sim = TestContent.NewGame();
        Room(sim, 10, 10, 6, 5);
        InventoryTests.Run(sim, new PlaceObjectCommand(0, "light_pole", new TileCoord(17, 11), GridRotation.R0));

        var events = Room(sim, 14, 10, 5, 5);

        Assert.Contains("outdoors", Assert.Single(events.OfType<CommandRejected>()).Reason);
        Assert.Equal(30, Assert.Single(sim.RoomsOn(0).Rooms).Tiles.Count);
    }
}
