using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim.Tests;

public class FixedStepRunnerTests
{
    // 0.5 s per game minute and 10 ticks per minute: 20 ticks per real second at 1x.
    private static readonly TimePacingDef Pacing = new()
    {
        RealSecondsPerGameMinute = 0.5,
        ClosedHoursSpeedMultiplier = 6,
        MaxTicksPerFrame = 1000,
    };

    private sealed class Counter : ITickable
    {
        public int Ticks { get; private set; }

        public bool ShouldFastForward { get; set; }

        public void Tick() => Ticks++;
    }

    [Theory]
    [InlineData(GameSpeed.Normal, 20)]
    [InlineData(GameSpeed.Fast, 40)]
    [InlineData(GameSpeed.Fastest, 80)]
    [InlineData(GameSpeed.VeryFast, 160)]
    public void One_second_runs_the_expected_ticks(GameSpeed speed, int expected)
    {
        var runner = new FixedStepRunner(Pacing) { Speed = speed };
        var target = new Counter();

        for (int frame = 0; frame < 60; frame++)
        {
            runner.Advance(1.0 / 60, target);
        }

        Assert.InRange(target.Ticks, expected - 1, expected);
    }

    [Fact]
    public void Paused_runs_nothing()
    {
        var runner = new FixedStepRunner(Pacing) { Speed = GameSpeed.Paused };
        var target = new Counter();

        Assert.Equal(0, runner.Advance(10, target));
    }

    [Fact]
    public void Closed_hours_run_faster()
    {
        var runner = new FixedStepRunner(Pacing);
        var target = new Counter { ShouldFastForward = true };

        runner.Advance(1.0, target);

        Assert.Equal(120, target.Ticks);
    }

    [Fact]
    public void A_twelve_minute_day_at_1x()
    {
        var runner = new FixedStepRunner(Pacing);
        var target = new Counter();

        for (int frame = 0; frame < 12 * 60 * 60; frame++)
        {
            runner.Advance(1.0 / 60, target);
        }

        Assert.InRange(target.Ticks, SimTime.TicksPerDay - 1, SimTime.TicksPerDay);
    }

    [Fact]
    public void A_huge_frame_is_capped_and_the_backlog_dropped()
    {
        var runner = new FixedStepRunner(Pacing with { MaxTicksPerFrame = 50 });
        var target = new Counter();

        int ran = runner.Advance(100, target);

        Assert.Equal(50, ran);
        Assert.True(runner.FellBehind);
        Assert.Equal(0, runner.Advance(0.001, target));
    }

    [Fact]
    public void Fractional_time_carries_over_between_frames()
    {
        var runner = new FixedStepRunner(Pacing);
        var target = new Counter();

        // Each frame is worth 0.4 ticks: 6 frames make 2.4.
        for (int i = 0; i < 6; i++)
        {
            runner.Advance(0.02, target);
        }

        Assert.Equal(2, target.Ticks);
        Assert.InRange(runner.Alpha, 0.35, 0.45);
    }
}
