using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Owner report: staff had rough days "with no break room" in a store that had one.</summary>
public class StaffNeedsTests
{
    [Theory]
    [InlineData("demo")]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Staff_in_well_built_stores_get_their_breaks_and_never_have_a_bad_day(string which)
    {
        Simulation sim;
        if (which == "demo") { sim = TestContent.NewGame(3); DemoSetup.Build(sim); sim.ProcessCommands(); }
        else sim = PlayableScenarios.Create(TestContent.Database, which, 3);
        var events = new List<SimEvent>();
        for (int t = 0; t < SimTime.TicksPerDay * 4; t++) { sim.Tick(); sim.DrainEvents(events); }
        Assert.Empty(events.OfType<StaffNeedUnmet>());
        Assert.Empty(events.OfType<StaffHadBadDay>());
        Assert.All(sim.Staff, s => Assert.Equal(0, s.BadDays));
    }

    [Fact]
    public void Nothing_can_be_built_on_a_tile_touching_a_door()
    {
        var sim = TestContent.NewGame(3); DemoSetup.Build(sim); sim.ProcessCommands();
        var grid = sim.World.Ground;
        var outside = sim.World.LotBounds.Tiles().First(t => !sim.RoomsOn(0).IsIndoor(t)
            && new[] { Direction.North, Direction.South, Direction.East, Direction.West }.Any(d => grid.EdgeBetween(t, d) == EdgeKind.Door));
        var check = BuildRules.PlaceObject(sim, 0, "light_pole", outside, GridRotation.R0, free: true);
        Assert.False(check.Ok);
        Assert.Contains("door", check.Reason);
    }

    [Fact]
    public void Bad_day_reason_says_missing_room_only_when_it_is_really_missing()
    {
        var built = PlayableScenarios.Create(TestContent.Database, "route9_early", 3);
        var staff = built.Staff.First();
        staff.Hunger = 5; staff.Bladder = 80; staff.Energy = 80;
        Assert.StartsWith("the break room is a long walk", StaffPayroll.BadDayReason(built, staff));

        var empty = TestContent.NewGame(3);
        Assert.Equal("no break room", StaffPayroll.BadDayReason(empty, staff));
        staff.Bladder = 1;
        Assert.Equal("no restroom", StaffPayroll.BadDayReason(empty, staff));
    }
}
