using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;

namespace DealershipTycoon.Sim.Tests;

public class ClockTests
{
    [Fact]
    public void Clock_derives_date_and_time_from_ticks()
    {
        var clock = new GameClock(new DateOnly(1985, 3, 4), SimTime.TicksFromMinutes(8 * 60 + 30));

        Assert.Equal(8, clock.Hour);
        Assert.Equal(30, clock.Minute);
        Assert.Equal(0, clock.DayIndex);
        Assert.Equal(DayOfWeek.Monday, clock.DayOfWeek);
    }

    [Fact]
    public void Clock_rolls_over_at_midnight()
    {
        var clock = new GameClock(new DateOnly(1985, 3, 4), SimTime.TicksPerDay - 1);
        Assert.Equal(new GameDate(1985, 3, 1), clock.CurrentDate);

        clock.Advance();

        Assert.Equal(new GameDate(1985, 3, 2), clock.CurrentDate);
        Assert.Equal(0, clock.MinuteOfDay);
        Assert.Equal(1, clock.DayIndex);
    }

    [Fact]
    public void New_game_starts_at_scenario_time_before_opening()
    {
        var sim = TestContent.NewGame();

        Assert.Equal(new GameDate(1985, 3, 1), sim.Clock.CurrentDate);
        Assert.Equal(DayOfWeek.Monday, sim.Clock.DayOfWeek);
        Assert.Equal(new TimeOnly(8, 0), sim.Clock.TimeOfDay);
        Assert.False(sim.IsStoreOpen);
        Assert.True(sim.ShouldFastForward);
    }

    [Fact]
    public void A_full_day_opens_closes_and_starts_the_next_day_in_order()
    {
        var sim = TestContent.NewGame();
        var events = new List<SimEvent>();

        for (int i = 0; i < SimTime.TicksPerDay; i++)
        {
            sim.Tick();
        }

        sim.DrainEvents(events);

        Assert.Collection(
            events.Where(e => e is StoreOpened or StoreClosed or DayStarted),
            e => Assert.Equal(SimTime.TicksFromMinutes(9 * 60), Assert.IsType<StoreOpened>(e).Tick),
            e => Assert.Equal(SimTime.TicksFromMinutes(19 * 60), Assert.IsType<StoreClosed>(e).Tick),
            e => Assert.Equal(new GameDate(1985, 3, 2), Assert.IsType<DayStarted>(e).Date));
    }

    [Fact]
    public void Store_stays_closed_on_sunday()
    {
        var sim = TestContent.NewGame();
        var events = new List<SimEvent>();

        // Run from Monday 08:00 to Monday 08:00 a week later.
        for (int i = 0; i < SimTime.TicksPerDay * 7; i++)
        {
            sim.Tick();
        }

        sim.DrainEvents(events);

        Assert.Equal(6, events.OfType<StoreOpened>().Count());
        Assert.Equal(6, events.OfType<StoreClosed>().Count());
        Assert.Equal(7, events.OfType<DayStarted>().Count());
    }

    [Fact]
    public void Changing_hours_to_include_now_opens_the_store_immediately()
    {
        var sim = TestContent.NewGame();
        var events = new List<SimEvent>();
        var allWeek = Enum.GetValues<DayOfWeek>();

        sim.Commands.Enqueue(new SetStoreHoursCommand(new TimeOnly(7, 0), new TimeOnly(20, 0), allWeek));
        sim.ProcessCommands();
        sim.DrainEvents(events);

        Assert.True(sim.IsStoreOpen);
        Assert.Contains(events, e => e is StoreHoursChanged);
        Assert.Contains(events, e => e is StoreOpened);
    }

    [Fact]
    public void Invalid_hours_are_rejected_and_nothing_changes()
    {
        var sim = TestContent.NewGame();
        var before = sim.State.StoreHours;
        var events = new List<SimEvent>();

        sim.Commands.Enqueue(new SetStoreHoursCommand(new TimeOnly(18, 0), new TimeOnly(9, 0), [DayOfWeek.Monday]));
        sim.ProcessCommands();
        sim.DrainEvents(events);

        Assert.Same(before, sim.State.StoreHours);
        var rejected = Assert.IsType<CommandRejected>(Assert.Single(events));
        Assert.Contains("must be after open time", rejected.Reason);
    }
}
