namespace DealershipTycoon.Sim.Economy;

/// <summary>Committed bills at today's costs, based on the current roster, lot and loans.</summary>
public readonly record struct CashOutlook(long Cash, long Wages, long Upkeep, long Interest, long LoanPaydowns, long BankLoanPayments = 0)
{
    public const int Days = 7;

    public long Bills => Wages + Upkeep + Interest + LoanPaydowns + BankLoanPayments;
    public long CashAfterBills => Cash - Bills;
}

/// <summary>A dealer sale that would put cash in the store after paying off the car loan.</summary>
public readonly record struct CashRecoverySale(int CarId, long CashAfterPayoff, long Profit);
