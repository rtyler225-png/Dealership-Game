using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim.State;

/// <summary>When the store is open to customers. The player sets these; closed hours fast-forward.</summary>
public sealed class StoreHours
{
    private readonly HashSet<DayOfWeek> _openDays;

    public StoreHours(TimeOnly openTime, TimeOnly closeTime, IEnumerable<DayOfWeek> openDays)
    {
        var days = openDays.ToList();
        if (StoreHoursRules.Check(openTime, closeTime, days) is { } problem)
        {
            throw new ArgumentException(problem);
        }

        OpenTime = openTime;
        CloseTime = closeTime;
        _openDays = [.. days];
    }

    public TimeOnly OpenTime { get; }

    public TimeOnly CloseTime { get; }

    public IReadOnlySet<DayOfWeek> OpenDays => _openDays;

    public int OpenMinute => SimTime.MinuteOfDay(OpenTime);

    public int CloseMinute => SimTime.MinuteOfDay(CloseTime);

    public bool IsOpen(DayOfWeek day, int minuteOfDay) =>
        _openDays.Contains(day) && minuteOfDay >= OpenMinute && minuteOfDay < CloseMinute;

    public bool IsOpen(GameClock clock) => IsOpen(clock.DayOfWeek, clock.MinuteOfDay);
}

/// <summary>Rules shared by content validation and the set-hours command, so both reject the same things.</summary>
public static class StoreHoursRules
{
    /// <summary>Shortest allowed business day.</summary>
    public const int MinOpenMinutes = 60;

    /// <summary>Returns a description of what is wrong, or null if the hours are valid.</summary>
    public static string? Check(TimeOnly openTime, TimeOnly closeTime, IReadOnlyCollection<DayOfWeek> openDays)
    {
        if (closeTime <= openTime)
        {
            return $"close time {closeTime:HH:mm} must be after open time {openTime:HH:mm} (overnight hours are not supported).";
        }

        if (SimTime.MinuteOfDay(closeTime) - SimTime.MinuteOfDay(openTime) < MinOpenMinutes)
        {
            return $"the store must be open at least {MinOpenMinutes} minutes a day.";
        }

        if (openDays.Count == 0)
        {
            return "the store must be open at least one day a week.";
        }

        if (openDays.Distinct().Count() != openDays.Count)
        {
            return "a day of the week is listed twice.";
        }

        if (openDays.Any(d => !Enum.IsDefined(d)))
        {
            return "an open day is not a valid day of the week.";
        }

        return null;
    }
}
