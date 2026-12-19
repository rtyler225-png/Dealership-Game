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

public readonly record struct DealerQuote(int CarId, long Offer, long Payoff, long Invested, bool InShop, bool ServiceVehicle)
{
    public long Gross => Offer - Invested;
    public long CashNow => Offer - Payoff;
}

/// <summary>Cash projections assume no other transactions and the same committed bills in both cases.</summary>
public sealed record DealerComparison(IReadOnlyList<DealerQuote> Quotes, int Excluded, long HoldingInterest,
    long ScheduledPrincipal, long CashIfHeld)
{
    public long Proceeds => Quotes.Sum(q => q.Offer);
    public long Payoff => Quotes.Sum(q => q.Payoff);
    public long Gross => Quotes.Sum(q => q.Gross);
    public long CashNow => Quotes.Sum(q => q.CashNow);
    public long CashIfSold => CashIfHeld + CashNow + HoldingInterest + ScheduledPrincipal;
    public int Underwater => Quotes.Count(q => q.Offer < q.Payoff);
}
