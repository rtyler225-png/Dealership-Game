namespace DealershipTycoon.Sim.Inventory;

/// <summary>Review on exact stock-age milestones. Missed reviews never stack.</summary>
public sealed record MarkdownPolicy(bool Enabled = false, int StartDays = 30, int IntervalDays = 7,
    int CutPercent = 3, long MinimumGross = 500)
{
    internal bool Valid => StartDays is >= 1 and <= 3650 && IntervalDays is >= 1 and <= 365
        && CutPercent is >= 1 and <= 100 && MinimumGross is >= 0 and <= 1_000_000;

    internal long StaffMargin(Car car, int day) =>
        Enabled && !car.IsFactoryNew && car.DaysInStock(day) >= StartDays ? Math.Max(100, MinimumGross) : 100;

    internal bool Due(Car car, int day)
    {
        int elapsed = car.DaysInStock(day) - StartDays;
        return !car.SkipMarkdowns && !car.IsFactoryNew && elapsed >= 0 && elapsed % IntervalDays == 0;
    }
}
