namespace DealershipTycoon.Sim.Economy;

public enum BankLoanPurpose
{
    Construction,
    Expansion,
    WorkingCapital,
}

public enum BankLoanStatus
{
    Active,
    PaidOff,
    Defaulted,
}

/// <summary>
/// A fixed-term installment loan from the bank (for lot construction, expansion, or working capital).
/// Monthly payments pull automatically on <see cref="NextDueDay"/> every short month and drive business credit.
/// </summary>
public sealed class BankLoan
{
    public required int Id { get; init; }

    public required BankLoanPurpose Purpose { get; init; }

    public required long Principal { get; init; }

    public required double Apr { get; init; }

    public required int TermPayments { get; init; }

    public required long PaymentAmount { get; init; }

    public long RemainingBalance { get; internal set; }

    public int PaymentsMade { get; internal set; }

    public int PaymentsMissed { get; internal set; }

    public required int OriginatedDay { get; init; }

    public int NextDueDay { get; internal set; }

    public BankLoanStatus Status { get; internal set; } = BankLoanStatus.Active;
}
