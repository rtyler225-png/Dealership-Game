namespace DealershipTycoon.Sim.Core;

/// <summary>A date on the compressed game calendar (<c>DaysPerMonth</c> game days per calendar month).</summary>
public readonly record struct GameDate(int Year, int Month, int DayOfMonth)
{
    private static readonly string[] ShortMonthNames =
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    private static readonly string[] FullMonthNames =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    public string ShortMonthName => ShortMonthNames[Math.Clamp(Month - 1, 0, 11)];

    public string FullMonthName => FullMonthNames[Math.Clamp(Month - 1, 0, 11)];

    public string FormatMonthYear() => $"{ShortMonthName} {Year}";

    public string FormatFullMonthYear() => $"{FullMonthName} {Year}";

    public string FormatCompact(int daysPerMonth) => $"{ShortMonthName} {Year} · Day {DayOfMonth}/{daysPerMonth}";
}

/// <summary>
/// Maps monotonic simulation <c>DayIndex</c> onto compressed short months (<see cref="DaysPerMonth"/> days/month)
/// while keeping the 7-day weekday cycle independent for store hours and staff shifts.
/// </summary>
public sealed class SimCalendar
{
    public const int DefaultDaysPerMonth = 8;

    public SimCalendar(DateOnly epochDate, int daysPerMonth = DefaultDaysPerMonth)
    {
        EpochDate = epochDate;
        EpochYear = epochDate.Year;
        EpochMonth = epochDate.Month;
        EpochWeekday = epochDate.DayOfWeek;
        DaysPerMonth = Math.Max(4, daysPerMonth);
    }

    public DateOnly EpochDate { get; }
    public int EpochYear { get; }
    public int EpochMonth { get; }
    public DayOfWeek EpochWeekday { get; }
    public int DaysPerMonth { get; }

    public int MonthIndexOf(int dayIndex)
    {
        if (dayIndex >= 0)
        {
            return dayIndex / DaysPerMonth;
        }

        return (dayIndex - DaysPerMonth + 1) / DaysPerMonth;
    }

    public GameDate MonthDate(int monthIndex)
    {
        int totalMonths = EpochYear * 12 + (EpochMonth - 1) + monthIndex;
        int year = Math.DivRem(totalMonths, 12, out int monthZero);
        if (monthZero < 0)
        {
            monthZero += 12;
            year--;
        }

        return new GameDate(year, monthZero + 1, 1);
    }

    public GameDate DateOf(int dayIndex)
    {
        int monthIdx = MonthIndexOf(dayIndex);
        int dayOfMonth = dayIndex - monthIdx * DaysPerMonth + 1;
        var monthStart = MonthDate(monthIdx);
        return monthStart with { DayOfMonth = dayOfMonth };
    }

    public DayOfWeek DayOfWeekOf(int dayIndex)
    {
        int offset = (((int)EpochWeekday + dayIndex) % 7 + 7) % 7;
        return (DayOfWeek)offset;
    }

    public bool IsMonthStart(int dayIndex) => dayIndex >= 0 && dayIndex % DaysPerMonth == 0;

    public int DaysUntilNextBook(int dayIndex)
    {
        int rem = Math.Max(0, dayIndex) % DaysPerMonth;
        return DaysPerMonth - rem;
    }

    /// <summary>Auctions run twice per short month (days 1 and 5 for 8-day months) so wholesale moves between books.</summary>
    public bool IsAuctionDay(int dayIndex)
    {
        if (dayIndex < 0)
        {
            return false;
        }

        int d = DateOf(dayIndex).DayOfMonth;
        int midMonth = Math.Max(2, DaysPerMonth / 2 + 1);
        return d == 1 || d == midMonth;
    }

    public int DaysUntilNextAuction(int dayIndex)
    {
        for (int offset = 1; offset <= DaysPerMonth; offset++)
        {
            if (IsAuctionDay(dayIndex + offset))
            {
                return offset;
            }
        }

        return DaysPerMonth;
    }

    public double CurrentYearFraction(int dayIndex) =>
        (EpochYear * 12.0 + (EpochMonth - 1) + dayIndex / (double)DaysPerMonth) / 12.0;

    /// <summary>Fractional model age in years from fall launch (Oct of <c>modelYear - 1</c>) to avoid Jan-1 cliffs.</summary>
    public double FractionalAgeYears(int dayIndex, int modelYear)
    {
        double currentTotalMonths = EpochYear * 12.0 + (EpochMonth - 1) + dayIndex / (double)DaysPerMonth;
        double debutTotalMonths = (modelYear - 1) * 12.0 + 9.0;
        return Math.Max(0.0, (currentTotalMonths - debutTotalMonths) / 12.0);
    }
}
