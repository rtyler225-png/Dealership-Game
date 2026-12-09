namespace DealershipTycoon.Sim.Economy;

/// <summary>How risky a Buy Here Pay Here buyer looks. Higher stops paying more often.</summary>
public enum CreditGrade
{
    Fair,
    Shaky,
    Bad,
}

public enum LoanStatus
{
    /// <summary>Still being collected.</summary>
    Open,

    PaidOff,

    /// <summary>Taken back: the car is in stock again.</summary>
    Repossessed,

    /// <summary>Gave up on it: the car couldn't be found.</summary>
    Lost,

    /// <summary>The store has sent for the car; the tow company brings it back on <see cref="StoreLoan.PickupDay"/>.</summary>
    Towing,

    /// <summary>Sold the note to an outside finance company for lump-sum cash.</summary>
    Sold,
}

/// <summary>
/// One sale the store lent the money for (docs/bhph-design.md). The buyer puts <see cref="DownPayment"/> down and owes
/// <see cref="PaymentsDue"/> payments, one every <see cref="Systems.StoreLoans.DaysBetweenPayments"/> days.
/// </summary>
public sealed class StoreLoan
{
    public required int Id { get; init; }

    public required string BuyerName { get; init; }

    public int BuyerPersonId { get; init; }

    public required int CarId { get; init; }

    public required string CarDescription { get; init; }

    public required CreditGrade Credit { get; init; }

    public int BuyerCreditScore { get; init; } = 600;

    public required int SoldDay { get; init; }

    public required long DownPayment { get; init; }

    public long? SalePrice { get; init; }

    public double? Apr { get; init; }

    /// <summary>Everything still to come after the down payment, the finance charge included.</summary>
    public required long Financed { get; init; }

    public required int PaymentsDue { get; init; }

    /// <summary>What the store had spent on the car when it sold it.</summary>
    public required long Invested { get; init; }

    public int PaymentsMade { get; internal set; }

    public int PaymentsMissed { get; internal set; }

    /// <summary>The buyer has stopped paying for good. The player only sees the missed payments.</summary>
    public bool Stopped { get; internal set; }

    public bool GraceUsed { get; internal set; }

    public int NextDueDay { get; internal set; }

    /// <summary>Payments received since the down payment.</summary>
    public long Collected { get; internal set; }

    public LoanStatus Status { get; internal set; } = LoanStatus.Open;

    /// <summary>The day a tow company reaches the car, while <see cref="Status"/> is Towing.</summary>
    public int PickupDay { get; internal set; }

    public long Owed => Status is LoanStatus.Open or LoanStatus.Towing ? Financed - Collected : 0;

    /// <summary>The next payment: an even share, with the odd dollars on the last one.</summary>
    public long NextPayment => PaymentsMade >= PaymentsDue - 1 ? Financed - Collected : Financed / PaymentsDue;
}
