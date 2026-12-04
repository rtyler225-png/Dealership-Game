using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim.Core;

public enum GameSpeed
{
    Paused = 0,
    Normal = 1,
    Fast = 2,
    Fastest = 4,
    VeryFast = 8,
}

/// <summary>Something that advances one fixed step at a time.</summary>
public interface ITickable
{
    void Tick();

    /// <summary>True when time should run faster than the chosen speed (for example, while the store is closed).</summary>
    bool ShouldFastForward { get; }
}

/// <summary>
/// Turns real (frame) time into whole sim ticks. The renderer calls <see cref="Advance"/> once per frame;
/// the sim only ever sees fixed ticks, so its results do not depend on frame rate.
/// </summary>
public sealed class FixedStepRunner
{
    private readonly TimePacingDef _pacing;
    private double _accumulated;
    private GameSpeed _speed = GameSpeed.Normal;

    public FixedStepRunner(TimePacingDef pacing)
    {
        _pacing = pacing;
    }

    public GameSpeed Speed
    {
        get => _speed;
        set
        {
            _speed = value;
            if (value == GameSpeed.Paused)
            {
                _accumulated = 0;
            }
        }
    }

    /// <summary>Real seconds one tick takes at 1x speed during open hours.</summary>
    public double RealSecondsPerTick => _pacing.RealSecondsPerGameMinute / SimTime.TicksPerMinute;

    /// <summary>How far time is between the last tick and the next one (0 to 1), for smoothing motion.</summary>
    public double Alpha { get; private set; }

    /// <summary>True when the last frame hit the tick cap and dropped time to keep the frame rate up.</summary>
    public bool FellBehind { get; private set; }

    /// <summary>Runs as many ticks as <paramref name="realDeltaSeconds"/> is worth and returns how many ran.</summary>
    public int Advance(double realDeltaSeconds, ITickable target)
    {
        FellBehind = false;
        if (_speed == GameSpeed.Paused || realDeltaSeconds <= 0)
        {
            return 0;
        }

        _accumulated += realDeltaSeconds * (int)_speed;

        int ticks = 0;
        double cost = CurrentTickCost(target);
        while (_accumulated >= cost)
        {
            if (ticks >= _pacing.MaxTicksPerFrame)
            {
                // Too much time owed (slow frame or huge speed): drop the backlog instead of spiralling.
                _accumulated = 0;
                FellBehind = true;
                break;
            }

            _accumulated -= cost;
            target.Tick();
            ticks++;
            cost = CurrentTickCost(target);
        }

        Alpha = Math.Clamp(_accumulated / cost, 0, 1);
        return ticks;
    }

    private double CurrentTickCost(ITickable target)
    {
        double cost = RealSecondsPerTick;
        return target.ShouldFastForward ? cost / _pacing.ClosedHoursSpeedMultiplier : cost;
    }
}
