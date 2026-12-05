using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim.Tests;

public class LotLayoutTests
{
    public static TheoryData<string> Scenarios => ["used_lot_1985", "route9_early", "crossroads_mid", "regional_late"];

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Every_parking_space_can_be_driven_to_from_the_road(string scenario)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);
        var nav = sim.NavOn(0);

        // Cars already parked don't count as in the way here: this asks whether walls and paving leave a route.
        foreach (var stall in sim.World.Ground.Stalls)
        {
            var space = new TileCoord((int)stall.Center.X, (int)stall.Center.Y);
            Assert.True(nav.FindPath(sim.World.VehicleExit, space, NavMode.Drive) is not null, $"{scenario}: no way to drive to the space at {stall.Rect}");
        }
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Every_room_can_be_walked_into_from_the_road(string scenario)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);
        var nav = sim.NavOn(0);
        var street = new TileCoord(sim.World.LotBounds.X + 1, sim.World.LotBounds.Bottom);

        foreach (var room in sim.RoomsOn(0).Rooms)
        {
            var floor = room.Tiles.First(nav.IsWalkable);
            Assert.True(nav.FindPath(street, floor, NavMode.Walk) is not null, $"{scenario}: no way into the {room.TypeId ?? "hall"} at {room.Bounds}");
        }
    }

    [Theory]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Premade_lots_have_repair_and_off_sale_spaces_beside_the_sales_spaces(string scenario)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);
        var stalls = sim.World.Ground.Stalls;

        Assert.True(stalls.Count(s => s.Role == StallRole.ServiceQueue) >= sim.ReconLifts().Count());
        Assert.True(stalls.Count(s => s.Role == StallRole.OffSale) >= 5);
        Assert.True(stalls.Count(s => s.Role == StallRole.Display) > sim.Cars.Count);
        // Cars for sale are the ones out by the road.
        Assert.True(stalls.Where(s => s.Role == StallRole.OffSale).Max(s => s.Rect.Bottom)
            < stalls.Where(s => s.Role == StallRole.Display).Min(s => s.Rect.Y));
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Break_rooms_and_restrooms_open_only_into_the_building(string scenario)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);
        var rooms = sim.RoomsOn(0);
        var staffRooms = rooms.Rooms.Where(r => r.TypeId is "break_room" or "restroom").ToList();
        Assert.NotEmpty(staffRooms);

        foreach (var room in staffRooms)
        {
            var doors = room.Tiles.SelectMany(tile => new[] { Direction.North, Direction.South, Direction.East, Direction.West }
                    .Where(side => sim.World.Ground.GetEdge(EdgeCoord.Of(tile, side)) == EdgeKind.Door)
                    .Select(side => tile.Neighbor(side)))
                .ToList();
            Assert.NotEmpty(doors);
            Assert.All(doors, beyond => Assert.True(rooms.IsIndoor(beyond), $"{scenario}: the {room.TypeId} at {room.Bounds} opens straight outside"));
        }
    }

    [Theory]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Outdoor_spaces_in_a_row_touch_unless_a_light_pole_stands_between(string scenario)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);
        var grid = sim.World.Ground;
        var rows = grid.Stalls
            .Where(s => !sim.RoomsOn(0).IsIndoor(new TileCoord(s.Rect.X, s.Rect.Y)) && s.Rect.Width == BuildRules.StallWidth)
            .GroupBy(s => s.Rect.Y);

        foreach (var row in rows)
        {
            var spaces = row.OrderBy(s => s.Rect.X).ToList();
            foreach (var (left, right) in spaces.Zip(spaces.Skip(1)))
            {
                int gap = right.Rect.X - left.Rect.Right;
                bool lamp = gap == 1 && grid.ObjectAt(new TileCoord(left.Rect.Right, left.Rect.Y + BuildRules.StallLength / 2))?.DefId == "light_pole";
                Assert.True(gap == 0 || lamp, $"{scenario}: a bare {gap} m gap after the space at {left.Rect}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Restrooms_are_small(string scenario)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);
        var restrooms = sim.RoomsOn(0).Rooms.Where(r => r.TypeId == "restroom").ToList();
        Assert.NotEmpty(restrooms);
        Assert.All(restrooms, room => Assert.True(room.Tiles.Count <= 9, $"{scenario}: a {room.Tiles.Count} m² restroom at {room.Bounds}"));
    }

    [Theory]
    [InlineData("route9_early", 1)]
    [InlineData("crossroads_mid", 1)]
    [InlineData("regional_late", 2)]
    public void A_break_room_wraps_around_each_restroom(string scenario, int count)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);
        var rooms = sim.RoomsOn(0);
        var wrapped = rooms.Rooms.Where(r => r.TypeId == "break_room" && r.Tiles.Count < r.Bounds.Width * r.Bounds.Height).ToList();

        Assert.Equal(count, wrapped.Count);
        Assert.All(wrapped, room => Assert.Contains(room.Bounds.Tiles(), tile => rooms.RoomAt(tile)?.TypeId == "restroom"));
    }

    [Fact]
    public void A_new_career_starts_with_a_lit_off_sale_space()
    {
        var sim = TestContent.NewGame();
        StarterLot.Build(sim);

        var space = Assert.Single(sim.World.Ground.Stalls, s => s.Role == StallRole.OffSale);
        Assert.Contains(sim.World.Ground.Objects, o => o.DefId == "light_pole"
            && new WorldPos(o.Footprint.X + 0.5, o.Footprint.Y + 0.5).DistanceTo(space.Center) <= Simulation.LightPoleRadius);
    }
}
