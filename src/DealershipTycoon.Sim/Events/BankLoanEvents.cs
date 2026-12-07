using DealershipTycoon.Sim.Economy;

namespace DealershipTycoon.Sim.Events;

public sealed record BankLoanTaken(
    long Tick,
    int LoanId,
    BankLoanPurpose Purpose,
    long Principal,
    double Apr,
    int TermPayments,
    long PaymentAmount) : SimEvent(Tick);

public sealed record BankLoanPaidOff(long Tick, int LoanId, long Principal) : SimEvent(Tick);

public sealed record BankLoanPaymentMissed(long Tick, int LoanId, long PaymentAmount, int MissedCount) : SimEvent(Tick);

public sealed record BankLoanDefaulted(long Tick, int LoanId, long RemainingBalance) : SimEvent(Tick);
