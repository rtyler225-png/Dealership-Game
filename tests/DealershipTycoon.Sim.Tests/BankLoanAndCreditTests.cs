using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class BankLoanAndCreditTests
{
    [Fact]
    public void Regional_can_borrow_without_a_purpose_and_keep_existing_loan_terms()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "regional_late", seed: 17);
        const long principal = 10_000;
        const int term = 12;
        var score = sim.Ledger.CreditScore;
        double prime = BankLoans.EffectivePrimeRate(sim);
        double quotedApr = BankLoans.BankLoanApr(score, prime);
        Assert.Equal(BankLoans.BankLoanApr(score, prime, BankLoanPurpose.Construction), quotedApr);
        Assert.True(new TakeBankLoanCommand(principal, term).Execute(sim).Succeeded);
        Assert.True(new TakeBankLoanCommand(BankLoanPurpose.WorkingCapital, principal, term).Execute(sim).Succeeded);

        var saved = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, saved.Version);
        var restored = Simulation.FromSave(TestContent.Database, saved);
        var general = Assert.Single(restored.State.BankLoans, loan => loan.Purpose == BankLoanPurpose.General);
        Assert.Equal(quotedApr, general.Apr);
        Assert.Equal(BankLoans.AmortizedPayment(principal, quotedApr, term), general.PaymentAmount);
        var workingCapital = Assert.Single(restored.State.BankLoans, loan => loan.Purpose == BankLoanPurpose.WorkingCapital);
        Assert.Equal(BankLoans.BankLoanApr(score, prime, BankLoanPurpose.WorkingCapital), workingCapital.Apr);
    }

    [Fact]
    public void Business_credit_scales_floorplan_limit_and_realistic_apr()
    {
        var sim = TestContent.NewGame(seed: 12);
        Assert.Equal(640, sim.Ledger.CreditScore);
        long startLimit = sim.Ledger.FloorplanLimit;
        double startApr = BankLoans.FloorplanApr(sim.Ledger.CreditScore, BankLoans.EffectivePrimeRate(sim));

        sim.Ledger.CreditScore = 800;
        BankLoans.RecalculateFloorplanLimit(sim);
        double goodApr = BankLoans.FloorplanApr(sim.Ledger.CreditScore, BankLoans.EffectivePrimeRate(sim));
        Assert.True(sim.Ledger.FloorplanLimit > startLimit);
        Assert.True(goodApr < startApr);

        sim.Ledger.CreditScore = 450;
        BankLoans.RecalculateFloorplanLimit(sim);
        double poorApr = BankLoans.FloorplanApr(sim.Ledger.CreditScore, BankLoans.EffectivePrimeRate(sim));
        Assert.True(sim.Ledger.FloorplanLimit < startLimit);
        Assert.True(poorApr > startApr);
    }

    [Fact]
    public void Bank_loan_funds_construction_amortizes_and_improves_credit_on_payoff()
    {
        var sim = TestContent.NewGame(seed: 13);
        int startCredit = sim.Ledger.CreditScore;
        long startCash = sim.Ledger.Cash;
        long max = BankLoans.MaxBorrowable(sim);
        Assert.True(max >= 10_000);

        long amount = 10_000;
        Assert.True(new TakeBankLoanCommand(BankLoanPurpose.Construction, amount, 12).Execute(sim).Succeeded);
        Assert.Equal(startCash + amount, sim.Ledger.Cash);
        var loan = Assert.Single(sim.State.BankLoans);
        Assert.Equal(BankLoanStatus.Active, loan.Status);
        Assert.Equal(amount, loan.RemainingBalance);
        Assert.True(loan.PaymentAmount > amount / 12);

        // Advance past first monthly due day and verify payment reduces balance and boosts credit.
        for (int i = 0; i < sim.Calendar.DaysPerMonth; i++)
        {
            InventoryTests.RunToNextMidnight(sim, []);
            sim.DrainEvents([]);
        }
        Assert.Equal(1, loan.PaymentsMade);
        Assert.True(loan.RemainingBalance < amount);
        Assert.True(sim.Ledger.CreditScore >= startCredit);

        // Prepay remaining balance -> PaidOff and extra credit boost.
        sim.Ledger.Post(sim.Clock.Tick, sim.Today, LedgerCategory.Other, 20_000, "test reserve");
        Assert.True(new PrepayBankLoanCommand(loan.Id, loan.RemainingBalance).Execute(sim).Succeeded);
        Assert.Equal(BankLoanStatus.PaidOff, loan.Status);
        Assert.Equal(0, loan.RemainingBalance);
        Assert.True(sim.Ledger.CreditScore > startCredit);

        string json = SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
        Assert.Equal(json, SaveSerializer.Serialize(loaded.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
    }

    [Fact]
    public void Missed_bank_loan_payments_cause_default_and_block_new_borrowing()
    {
        var sim = TestContent.NewGame(seed: 14);
        Assert.True(new TakeBankLoanCommand(BankLoanPurpose.WorkingCapital, 5_000, 6).Execute(sim).Succeeded);
        var loan = Assert.Single(sim.State.BankLoans);

        // Drain cash so scheduled bank payments miss.
        sim.Pay(LedgerCategory.Other, sim.Ledger.Cash + 10, "empty cash");
        var events = new List<SimEvent>();
        for (int miss = 0; miss < BankLoans.MissesBeforeDefault; miss++)
        {
            loan.NextDueDay = sim.Today;
            BankLoans.CollectDaily(sim);
            sim.DrainEvents(events);
        }

        Assert.Equal(BankLoanStatus.Defaulted, loan.Status);
        Assert.Contains(events, e => e is BankLoanDefaulted);
        Assert.Equal(0, BankLoans.MaxBorrowable(sim));
        Assert.False(new TakeBankLoanCommand(BankLoanPurpose.Construction, 2_000, 12).Execute(sim).Succeeded);
    }

    [Fact]
    public void Customers_have_realistic_fico_style_credit_scores()
    {
        var sim = CustomerTests.StockedLot();
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 0));

        var primeScores = new List<int>();
        var bhphScores = new List<int>();
        for (int i = 0; i < 40; i++)
        {
            var regular = CustomerSystem.Spawn(sim, loanBuyer: false);
            if (regular?.Customer is { } r) primeScores.Add(r.CreditScore);
            var loanBuyer = CustomerSystem.Spawn(sim, loanBuyer: true);
            if (loanBuyer?.Customer is { } l) bhphScores.Add(l.CreditScore);
        }

        Assert.All(primeScores, s => Assert.InRange(s, 640, 835));
        Assert.All(bhphScores, s => Assert.InRange(s, 380, 660));
        Assert.True(primeScores.Average() > bhphScores.Average() + 100);
    }

    [Fact]
    public void Bankruptcy_is_true_game_over_and_halts_operations_and_daily_bills()
    {
        var sim = TestContent.NewGame(seed: 15);
        InventoryTests.Run(sim, new HireCommand(sim.State.Candidates[0].Id));
        sim.Pay(LedgerCategory.Other, sim.Ledger.Cash + 500, "insolvent");

        int limit = sim.Content.Balance.Career.BankruptcyDaysNegativeCash;
        var events = new List<SimEvent>();
        for (int d = 0; d < limit; d++)
        {
            InventoryTests.RunToNextMidnight(sim, events);
            sim.DrainEvents(events);
        }

        Assert.True(sim.State.Rules.Bankrupt);
        Assert.Contains(events, e => e is WentBankrupt);

        long cashAtBankruptcy = sim.Ledger.Cash;
        int entriesAtBankruptcy = sim.Ledger.Entries.Count;
        // Another day passes: no more daily charges (wages, upkeep, interest) keep piling up.
        InventoryTests.RunToNextMidnight(sim, events);
        Assert.Equal(cashAtBankruptcy, sim.Ledger.Cash);
        Assert.Equal(entriesAtBankruptcy, sim.Ledger.Entries.Count);

        // Operational commands are blocked while Sandbox unlock remains allowed.
        int staffBefore = sim.Staff.Count;
        Assert.False(new BuyTowTruckCommand().Execute(sim).Succeeded);
        sim.Commands.Enqueue(new HireCommand(sim.State.Candidates[0].Id));
        sim.ProcessCommands();
        Assert.Equal(staffBefore, sim.Staff.Count);
        Assert.True(new SetSandboxCommand(true).Execute(sim).Succeeded);
    }
}
