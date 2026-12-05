using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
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
    [InlineData("demo", 3UL)]
    [InlineData("route9_early", 3UL)]
    [InlineData("crossroads_mid", 3UL)]
    [InlineData("crossroads_mid", 17UL)]
    [InlineData("regional_late", 3UL)]
    [InlineData("regional_late", 17UL)]
    [InlineData("regional_late", 41UL)]
    public void Staff_in_well_built_stores_get_their_breaks_and_never_have_a_bad_day(string which, ulong seed)
    {
        Simulation sim;
        if (which == "demo") { sim = TestContent.NewGame(seed); DemoSetup.Build(sim); sim.ProcessCommands(); }
        else sim = PlayableScenarios.Create(TestContent.Database, which, seed);
        var events = new List<SimEvent>();
        for (int t = 0; t < SimTime.TicksPerDay * 4; t++) { sim.Tick(); sim.DrainEvents(events); }
        var bad = events.OfType<StaffHadBadDay>().Select(b => b.Name).ToHashSet();
        if (bad.Count > 0 || events.OfType<StaffNeedUnmet>().Any())
        {
            // Explain the failure from the game log: each bad-day person's day, task by task.
            var lines = sim.Log.Recent().Where(l => l.Category is SimLog.Categories.Needs or SimLog.Categories.Staff && bad.Any(n => l.Text.StartsWith(n)));
            Assert.Fail(string.Join("\n", events.OfType<StaffNeedUnmet>().Select(e => e.ToString()).Concat(lines.TakeLast(80).Select(l => l.ToString()))));
        }

        Assert.All(sim.Staff, s => Assert.Equal(0, s.BadDays));
    }

    [Fact]
    public void A_tech_running_low_mid_job_takes_a_break_and_finishes_the_same_job()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 3);
        var tech = sim.Staff.First(s => s.Role == "recon_tech");
        static bool Timed(StaffMind? m) => m?.Task is StaffTask.Inspecting or StaffTask.Repairing or StaffTask.Detailing;
        for (int t = 0; t < SimTime.TicksPerDay * 2 && !Timed(sim.FindPerson(tech.PersonId)?.Staff); t++)
        {
            if (sim.State.ReconQueue.Count == 0 && sim.Cars.Values.FirstOrDefault(c => c.Status == CarStatus.OnStall && sim.ShopCouldHelp(c)) is { } car)
            {
                new SendToReconCommand(car.Id).Execute(sim);
            }

            sim.Tick();
        }

        var mind = sim.FindPerson(tech.PersonId)!.Staff!;
        Assert.True(Timed(mind));
        var job = mind.Task;
        int carId = mind.CarId;
        mind.TaskUntil = sim.Clock.Tick + SimTime.TicksPerHour * 3; // a long job
        tech.Bladder = 10;
        while (sim.Clock.Tick % SimTime.TicksPerMinute != 0) sim.Tick();
        sim.Tick();

        Assert.Equal(StaffTask.GoingToNeed, mind.Task);
        Assert.Equal(job, mind.ResumeTask);
        for (int t = 0; t < SimTime.TicksPerHour * 3 && mind.Task != job; t++) sim.Tick();

        Assert.Equal(job, mind.Task);
        Assert.Equal(carId, mind.CarId);
        Assert.Null(mind.ResumeTask);
        Assert.Equal(100, tech.Bladder, 0);
        Assert.Contains(sim.Log.Recent(category: SimLog.Categories.Staff), l => l.Text.Contains($"{job} on hold"));
    }

    [Fact]
    public void The_log_records_events_commands_and_a_daily_summary()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        for (int t = 0; t < SimTime.TicksPerDay + SimTime.TicksPerHour; t++) sim.Tick();

        var log = sim.Log.Recent();
        Assert.Contains(log, l => l.Category == SimLog.Categories.Command);
        Assert.Contains(log, l => l.Category == SimLog.Categories.Event);
        Assert.Contains(log, l => l.Category == SimLog.Categories.Day && l.Text.StartsWith("New day 1"));
        Assert.Contains(log, l => l.Category == SimLog.Categories.Needs && l.Text.Contains("Breaks taken"));
        Assert.StartsWith("Day 0 ", log[0].ToString());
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
