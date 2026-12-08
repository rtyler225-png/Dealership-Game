namespace DealershipTycoon.Sim.Economy;

/// <summary>
/// Persisted end-of-day / midnight financial and operational snapshot for Software Inc-style trend charts,
/// monthly spreadsheets, and KPIs. Never mutates or references entity objects.
/// </summary>
public sealed record DailySnapshot
{
    public int DayIndex { get; init; }
    public long Cash { get; init; }
    public long InventoryCost { get; init; }
    public long InventoryRetailValue { get; init; }
    public long FloorplanBalance { get; init; }
    public long FloorplanLimit { get; init; }
    public long BankLoanDebt { get; init; }
    public long StoreLoansReceivable { get; init; }
    public int CreditScore { get; init; }
    public double Reputation { get; init; }
    public int CarsInStock { get; init; }
    public int StaffCount { get; init; }
    public int RetailSoldToday { get; init; }
    public int OtherDisposalsToday { get; init; }
    public long RevenueToday { get; init; }
    public long GrossCarProfitToday { get; init; }
    public long OperatingCostsToday { get; init; }
    public long NetProfitToday { get; init; }
    public int WalkoutsToday { get; init; }

    public long TotalAssets => Cash + InventoryCost + StoreLoansReceivable;
    public long TotalLiabilities => FloorplanBalance + BankLoanDebt;
    public long NetWorth => TotalAssets - TotalLiabilities;
}
