namespace DealershipTycoon.Sim.Core;

/// <summary>
/// The in-game calendar. Time is stored as a tick count since midnight of <see cref="StartDate"/>;
/// everything else (date, hour, day of week) is derived from it.
/// </summary>
public sealed class GameClock
{
    public GameClock(DateOnly startDate, long tick)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tick);
        StartDate = startDate;
        Tick = tick;
    }

    /// <summary>Midnight of this date is tick 0.</summary>
    public DateOnly StartDate { get; }

    /// <summary>Ticks elapsed since midnight of <see cref="StartDate"/>.</summary>
    public long Tick { get; private set; }

    public long TotalMinutes => Tick / SimTime.TicksPerMinute;

    /// <summary>Whole days since <see cref="StartDate"/> (0 on the first day).</summary>
    public int DayIndex => (int)(Tick / SimTime.TicksPerDay);

    public int MinuteOfDay => (int)(TotalMinutes % SimTime.MinutesPerDay);

    public int Hour => MinuteOfDay / SimTime.MinutesPerHour;

    public int Minute => MinuteOfDay % SimTime.MinutesPerHour;

    public DateOnly Date => StartDate.AddDays(DayIndex);

    public DayOfWeek DayOfWeek => Date.DayOfWeek;

    public TimeOnly TimeOfDay => new(Hour, Minute);

    internal void Advance() => Tick++;

    public override string ToString() => $"{Date:yyyy-MM-dd} {Hour:00}:{Minute:00}";
}
