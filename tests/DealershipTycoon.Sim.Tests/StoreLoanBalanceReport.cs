using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Systems;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

/// <summary>
/// The choice a store loan has to offer (docs/bhph-design.md): good buyers beat a cash sale, bad buyers with little
/// down lose money, and the money goes out before it comes back.
/// </summary>
public class StoreLoanBalanceReport(ITestOutputHelper output)
{
    private const int Loans = 1500;

    /// <summary>What a cash sale of the same car would clear, after a typical haggle off the sticker.</summary>
    private const double CashHaggle = 0.95;

    private sealed record Outcome(double Profit, double CashSale, double PaidOff, double CashOnTheDay, double ReturnedValue);

    private static Outcome Measure(CreditGrade credit, int down, bool truck = false)
    {
        double profit = 0, cashSale = 0, paidOff = 0, onTheDay = 0, back = 0, backCost = 0;
        int done = 0;
        for (ulong seed = 1; done < Loans; seed++)
        {
            var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", seed);
            sim.State.Rules.LendingEnabled = true;
            sim.State.Rules.WeakestCredit = credit;
            sim.State.Rules.MinDownPercent = down;
            sim.State.Rules.OwnsTowTruck = truck;
            for (int i = 0; i < 100; i++, done++)
            {
                var car = StoreLoanTests.AddUsedCar(sim);
                cashSale += car.StickerPrice * CashHaggle - car.TotalInvested;
                long before = sim.Ledger.Cash;
                var loan = sim.CompleteLoanSale(StoreLoanTests.Borrower(sim, credit), car, 0);
                onTheDay += sim.Ledger.Cash - before;
                long recovered = StoreLoanTests.RunOut(sim, loan);
                profit += loan.DownPayment + loan.Collected - loan.Invested + recovered
                    - (loan.Status == LoanStatus.PaidOff ? 0 : StoreLoans.TowFee(truck));
                paidOff += loan.Status == LoanStatus.PaidOff ? 1 : 0;
                if (loan.Status == LoanStatus.Repossessed) { back += recovered; backCost += loan.Invested; }
            }
        }

        return new Outcome(profit / done, cashSale / done, paidOff / done, onTheDay / done, back / Math.Max(1, backCost));
    }

    [Fact]
    public void BalanceReport_who_is_worth_lending_to()
    {
        var results = new Dictionary<(CreditGrade, int), Outcome>();
        foreach (var credit in Enum.GetValues<CreditGrade>())
        {
            foreach (int down in new[] { 0, 10, 20, 30 })
            {
                var r = results[(credit, down)] = Measure(credit, down);
                output.WriteLine($"{credit} {down}% down: {r.Profit:N0} a loan (cash sale {r.CashSale:N0}), "
                    + $"{r.PaidOff:P0} paid off, cash on the day {r.CashOnTheDay:N0}, a car taken back is worth {r.ReturnedValue:P0} of what was spent");
            }
        }

        // Good buyers are worth more than a cash sale; bad buyers with little down lose money.
        foreach (int down in new[] { 10, 20, 30 })
        {
            var fair = results[(CreditGrade.Fair, down)];
            Assert.True(fair.Profit > fair.CashSale * 1.25, $"Fair at {down}% earns {fair.Profit:N0}, cash {fair.CashSale:N0}.");
            Assert.True(results[(CreditGrade.Shaky, down)].Profit < fair.Profit);
            Assert.True(results[(CreditGrade.Bad, down)].Profit < results[(CreditGrade.Shaky, down)].Profit);
        }

        // Nothing down is the riskiest terms there are: it's the "predatory" end of the dial.
        foreach (var credit in Enum.GetValues<CreditGrade>())
        {
            Assert.True(results[(credit, 0)].Profit < results[(credit, 10)].Profit, $"{credit}: nothing down earns no less than 10% down.");
        }

        var worst = results[(CreditGrade.Bad, 10)];
        Assert.True(worst.Profit < 0, $"Bad credit with 10% down still earns {worst.Profit:N0}.");
        Assert.True(results[(CreditGrade.Shaky, 10)].Profit < results[(CreditGrade.Shaky, 10)].CashSale);
        Assert.True(results[(CreditGrade.Shaky, 30)].Profit > results[(CreditGrade.Shaky, 30)].CashSale);

        // More money down is safer, and the bank is paid before the loan is.
        foreach (var credit in new[] { CreditGrade.Shaky, CreditGrade.Bad })
        {
            Assert.True(results[(credit, 30)].Profit > results[(credit, 10)].Profit);
        }

        // Your own truck saves money on every repossession, so lending to weak credit loses less with one.
        var withTruck = Measure(CreditGrade.Bad, 10, truck: true);
        output.WriteLine($"Bad 10% down with your own truck: {withTruck.Profit:N0} a loan (hired tow {results[(CreditGrade.Bad, 10)].Profit:N0})");
        Assert.True(withTruck.Profit > results[(CreditGrade.Bad, 10)].Profit + 100);

        Assert.All(results.Values, r => Assert.True(r.CashOnTheDay < 0, $"A loan sale brought in {r.CashOnTheDay:N0}."));
    }

    /// <summary>How much condition a car loses coming back, by the buyer's credit. Weaker buyers wreck more of them.</summary>
    [Fact]
    public void BalanceReport_rough_handling_costs_condition_by_credit()
    {
        double Drop(CreditGrade credit)
        {
            double total = 0;
            int cars = 0;
            for (ulong seed = 1; cars < 400; seed++)
            {
                var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", seed);
                sim.State.Rules.LendingEnabled = true;
                sim.State.Rules.WeakestCredit = credit;
                sim.State.Rules.MinDownPercent = 10;
                sim.State.Rules.OwnsTowTruck = true;
                for (int i = 0; i < 50 && cars < 400; i++)
                {
                    var car = StoreLoanTests.AddUsedCar(sim);
                    int before = car.Condition;
                    var loan = sim.CompleteLoanSale(StoreLoanTests.Borrower(sim, credit), car, 0);
                    StoreLoanTests.RunOut(sim, loan);
                    if (loan.Status != LoanStatus.Repossessed) continue;
                    total += before - sim.FindCar(loan.CarId)!.Condition;
                    cars++;
                }
            }

            return total / cars;
        }

        double fair = Drop(CreditGrade.Fair), bad = Drop(CreditGrade.Bad);
        output.WriteLine($"A repossessed car loses {fair:0.0} condition points from Fair credit and {bad:0.0} from Bad.");
        Assert.True(bad > fair + 1.5, $"Fair {fair:0.0}, Bad {bad:0.0}.");
    }
}
