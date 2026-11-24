namespace DealershipTycoon.Sim.Core;

/// <summary>
/// Fixed time units of the simulation. A tick is the smallest step the sim takes;
/// every system advances in whole ticks so results never depend on frame rate.
/// </summary>
public static class SimTime
{
    /// <summary>One tick is 6 in-game seconds.</summary>
    public const int TicksPerMinute = 10;

    public const int MinutesPerHour = 60;
    public const int HoursPerDay = 24;
    public const int MinutesPerDay = MinutesPerHour * HoursPerDay;

    public const int TicksPerHour = TicksPerMinute * MinutesPerHour;
    public const int TicksPerDay = TicksPerMinute * MinutesPerDay;

    public const double GameSecondsPerTick = 60.0 / TicksPerMinute;

    public static long TicksFromMinutes(long minutes) => minutes * TicksPerMinute;

    public static int MinuteOfDay(TimeOnly time) => time.Hour * MinutesPerHour + time.Minute;
}
