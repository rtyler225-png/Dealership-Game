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
