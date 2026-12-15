using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Commands;

public sealed record TakeBankLoanCommand(BankLoanPurpose Purpose, long Amount, int TermPayments) : ISimCommand
{
    public TakeBankLoanCommand(long amount, int termPayments) : this(BankLoanPurpose.General, amount, termPayments)
    {
    }

    public CommandResult Execute(Simulation sim)
    {
        if (sim.GameOverBlock() is { } blocked) return blocked;
        if (!BankLoans.AllowedTerms.Contains(TermPayments))
        {
            return CommandResult.Fail("Pick a loan term of 6, 12, 24, or 36 months.");
        }

        if (Amount < BankLoans.MinLoanAmount)
        {
            return CommandResult.Fail($"Bank loans start at ${BankLoans.MinLoanAmount:N0}.");
        }

        long max = BankLoans.MaxBorrowable(sim);
        if (max <= 0)
        {
            return CommandResult.Fail(sim.Ledger.CreditScore < BankLoans.MinCreditToBorrow
                ? $"Business credit ({sim.Ledger.CreditScore}) is below the {BankLoans.MinCreditToBorrow} minimum."
                : "The bank will not extend another loan while a loan is in default or credit is maxed out.");
        }

        if (Amount > max)
        {
            return CommandResult.Fail($"You can borrow up to ${max:N0} right now.");
        }

        double apr = BankLoans.BankLoanApr(sim.Ledger.CreditScore, BankLoans.EffectivePrimeRate(sim), Purpose);
        long payment = BankLoans.AmortizedPayment(Amount, apr, TermPayments);
        var loan = new BankLoan
        {
            Id = sim.State.NewId(),
            Purpose = Purpose,
            Principal = Amount,
            Apr = apr,
            TermPayments = TermPayments,
            PaymentAmount = payment,
            RemainingBalance = Amount,
            OriginatedDay = sim.Today,
            NextDueDay = sim.Today + sim.Calendar.DaysPerMonth,
        };
        sim.State.MutableBankLoans.Add(loan);
        sim.Receive(LedgerCategory.BankLoanProceeds, Amount, $"Bank loan ({BankLoans.PurposeLabel(Purpose)}, {apr:P1} APR)");
        sim.Publish(new BankLoanTaken(sim.Clock.Tick, loan.Id, Purpose, Amount, apr, TermPayments, payment));
        return CommandResult.Ok;
    }
}

public sealed record PrepayBankLoanCommand(int LoanId, long Amount) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.GameOverBlock() is { } blocked) return blocked;
        var loan = sim.State.BankLoans.FirstOrDefault(l => l.Id == LoanId && l.Status == BankLoanStatus.Active);
        if (loan is null)
        {
            return CommandResult.Fail("That loan isn't active.");
        }

        if (Amount <= 0)
        {
            return CommandResult.Fail("Enter a positive payment amount.");
        }

        long pay = Math.Min(Amount, loan.RemainingBalance);
        if (!sim.CanAfford(pay))
        {
            return CommandResult.Fail($"You need ${pay:N0} cash to make that payment.");
        }

        sim.Pay(LedgerCategory.BankLoanPayments, pay, $"Bank loan prepay ({BankLoans.PurposeLabel(loan.Purpose)})");
        loan.RemainingBalance -= pay;
        if (loan.RemainingBalance <= 0)
        {
            loan.RemainingBalance = 0;
            loan.Status = BankLoanStatus.PaidOff;
            sim.Ledger.AdjustCredit(+15);
            BankLoans.RecalculateFloorplanLimit(sim);
            sim.Publish(new BankLoanPaidOff(sim.Clock.Tick, loan.Id, loan.Principal));
        }

        return CommandResult.Ok;
    }
}
