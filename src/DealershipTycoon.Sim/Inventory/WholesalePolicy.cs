namespace DealershipTycoon.Sim.Inventory;

/// <summary>Limits for automatic dealer sales. A negative minimum explicitly permits a loss.</summary>
public sealed record WholesalePolicy(bool Enabled = false, int StartDays = 60, long MinimumGross = 0, int DailyLimit = 1,
    int KeepOnDisplay = 0)
{
    internal bool Valid => StartDays is >= 1 and <= 3650 && MinimumGross is >= -1_000_000 and <= 1_000_000
        && DailyLimit is >= 1 and <= 100 && KeepOnDisplay is >= 0 and <= 10_000;
}
