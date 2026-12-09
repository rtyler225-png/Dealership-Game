using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Grants a one-time payment grace extension to a behind BHPH borrower, pushing their due date out.</summary>
public sealed record ExtendLoanCommand(int LoanId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => StoreLoans.GrantGraceExtension(sim, LoanId);
}

/// <summary>Dispatches repossession early once a store-loan borrower is at least one payment behind.</summary>
public sealed record RepossessLoanCommand(int LoanId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => StoreLoans.OrderEarlyRepossession(sim, LoanId);
}

/// <summary>Sells an open store-loan note to an outside finance company for immediate lump-sum cash.</summary>
public sealed record SellLoanCommand(int LoanId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => StoreLoans.SellNote(sim, LoanId);
}

/// <summary>Writes off an uncollectible store loan early, clearing it from receivables and freeing the borrower.</summary>
public sealed record ForgiveLoanCommand(int LoanId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => StoreLoans.WriteOffLoan(sim, LoanId);
}
