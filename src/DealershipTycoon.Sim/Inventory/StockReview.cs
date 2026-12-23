namespace DealershipTycoon.Sim.Inventory;

public enum StockReason
{
    Eligible, FactoryNew, Service, Protected, Repairs, Specialist, OffSale, Shopper,
    TooYoung, BetweenReviews, BelowPayoff, GrossFloor, DailyLimit, DealerFirst, DisplayMinimum,
}

/// <summary>Eligibility is evaluated even with a rule disabled so players can preview changes.</summary>
public readonly record struct StockDecision(StockReason Reason, int DaysUntilReview = 0, long Gross = 0,
    long CashAfterPayoff = 0, long Reduction = 0)
{
    public bool Eligible => Reason == StockReason.Eligible;
}

public readonly record struct StockReview(StockDecision Dealer, StockDecision Markdown);
