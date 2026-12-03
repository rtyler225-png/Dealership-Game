namespace DealershipTycoon.Sim.Core;

/// <summary>
/// The in-game calendar. Time is stored as a tick count since midnight of <see cref="StartDate"/>;
/// calendar month/year uses short months (<see cref="DaysPerMonth"/> days/month) while 7-day weekdays stay
/// independent for store hours and staff shifts.
/// </summary>
public sealed class GameClock
{
    public GameClock(DateOnly startDate, long tick, int daysPerMonth = SimCalendar.DefaultDaysPerMonth)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tick);
        StartDate = startDate;
        Tick = tick;
        DaysPerMonth = Math.Max(4, daysPerMonth);
        Calendar = new SimCalendar(startDate, DaysPerMonth);
    }

    /// <summary>Midnight of this date is tick 0.</summary>
    public DateOnly StartDate { get; }

    /// <summary>Short-month length fixed for this career/save.</summary>
    public int DaysPerMonth { get; }

    public SimCalendar Calendar { get; }

    /// <summary>Ticks elapsed since midnight of <see cref="StartDate"/>.</summary>
    public long Tick { get; private set; }

    public long TotalMinutes => Tick / SimTime.TicksPerMinute;

    /// <summary>Whole days since <see cref="StartDate"/> (0 on the first day).</summary>
    public int DayIndex => (int)(Tick / SimTime.TicksPerDay);

    public int MinuteOfDay => (int)(TotalMinutes % SimTime.MinutesPerDay);

    public int Hour => MinuteOfDay / SimTime.MinutesPerHour;

    public int Minute => MinuteOfDay % SimTime.MinutesPerHour;

    public GameDate CurrentDate => Calendar.DateOf(DayIndex);

    public int MonthIndex => Calendar.MonthIndexOf(DayIndex);

    public DayOfWeek DayOfWeek => Calendar.DayOfWeekOf(DayIndex);

    public TimeOnly TimeOfDay => new(Hour, Minute);

    internal void Advance() => Tick++;

    public override string ToString() => $"{CurrentDate.FormatCompact(DaysPerMonth)} {Hour:00}:{Minute:00}";
}
