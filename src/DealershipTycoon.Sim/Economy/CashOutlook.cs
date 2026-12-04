namespace DealershipTycoon.Sim.Economy;

/// <summary>Committed bills at today's costs, based on the current roster, lot and loans.</summary>
public readonly record struct CashOutlook(long Cash, long Wages, long Upkeep, long Interest, long LoanPaydowns)
{
    public const int Days = 7;

    public long Bills => Wages + Upkeep + Interest + LoanPaydowns;
    public long CashAfterBills => Cash - Bills;
}
