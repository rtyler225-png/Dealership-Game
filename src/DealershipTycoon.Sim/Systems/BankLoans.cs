using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Business credit score (300–850), dynamic floorplan limits and APRs, and fixed-term bank loans.
/// </summary>
public static class BankLoans
{
    public const int MinLoanAmount = 2_000;
    public const int MinCreditToBorrow = 520;
    public const int MissesBeforeDefault = 3;
    public static readonly int[] AllowedTerms = [6, 12, 24, 36];

    public static int StartingCreditScore(string scenarioId) => scenarioId switch
    {
        "used_lot_1985" => 640,
        "route9_early" => 680,
        "crossroads_mid" => 730,
        "regional_late" => 770,
        _ => 660,
    };

    public static string CreditRating(int score) => score switch
    {
        >= 780 => "Excellent",
        >= 720 => "Good",
        >= 660 => "Fair",
        >= 580 => "Subprime",
        _ => "Poor",
    };

    /// <summary>Dealer floorplan annualized interest rate given prime rate and business credit score.</summary>
    public static double FloorplanApr(int creditScore, double primeRate)
    {
        int clamped = Math.Clamp(creditScore, Ledger.MinCreditScore, Ledger.MaxCreditScore);
        double spread = clamped switch
        {
            >= 740 => 0.015 + (850 - clamped) / 110.0 * 0.013,
            >= 640 => 0.028 + (740 - clamped) / 100.0 * 0.022,
            >= 520 => 0.050 + (640 - clamped) / 120.0 * 0.040,
            _ => 0.090 + (520 - clamped) / 220.0 * 0.040,
        };
        return Math.Clamp(primeRate + spread, 0.04, 0.36);
    }

    /// <summary>Annualized interest rate for a bank term loan.</summary>
    public static double BankLoanApr(int creditScore, double primeRate, BankLoanPurpose purpose = BankLoanPurpose.General)
    {
        // General borrowing keeps the rate formerly shown on the default choice.
        double adj = purpose == BankLoanPurpose.WorkingCapital ? 0.015 : -0.010;
        return Math.Clamp(FloorplanApr(creditScore, primeRate) + adj, 0.04, 0.36);
    }

    public static double EffectivePrimeRate(Simulation sim) =>
        sim.State.Rules.FreezeMarket ? sim.Content.Balance.Market.BaselinePrimeRate : sim.Market.PrimeRate;

    /// <summary>Updates the floorplan line from base limit, business credit score, and lot improvements.</summary>
    public static void RecalculateFloorplanLimit(Simulation sim)
    {
        var ledger = sim.Ledger;
        int startScore = StartingCreditScore(sim.State.ScenarioId);
        double ratio;
        if (ledger.CreditScore >= startScore)
        {
            double span = Math.Max(1, Ledger.MaxCreditScore - startScore);
            ratio = 1.0 + ((ledger.CreditScore - startScore) / span) * 0.80;
        }
        else
        {
            double span = Math.Max(1, startScore - Ledger.MinCreditScore);
            ratio = 0.50 + ((ledger.CreditScore - Ledger.MinCreditScore) / span) * 0.50;
        }

        long raw = (long)Math.Round(ledger.BaseFloorplanLimit * ratio / 1_000.0) * 1_000;
        ledger.FloorplanLimit = Math.Max(10_000, raw);
    }

    /// <summary>Additional principal the bank will lend the store today.</summary>
    public static long MaxBorrowable(Simulation sim)
    {
        if (sim.State.Rules.Bankrupt) return 0;
        if (sim.Ledger.CreditScore < MinCreditToBorrow) return 0;
        if (sim.State.BankLoans.Any(l => l.Status == BankLoanStatus.Defaulted)) return 0;

        double factor = 0.50 + (sim.Ledger.CreditScore - MinCreditToBorrow) / 330.0 * 1.40;
        long lotAssets = sim.World.LotBounds.Width * sim.World.LotBounds.Height * sim.Content.Balance.Building.LandCostPerTile;
        long totalCap = (long)Math.Round((sim.Ledger.BaseFloorplanLimit * factor + lotAssets * 0.40) / 500.0) * 500;
        long activeDebt = sim.State.BankLoans.Where(l => l.Status == BankLoanStatus.Active).Sum(l => l.RemainingBalance);
        return Math.Max(0, totalCap - activeDebt);
    }

    /// <summary>Fixed monthly payment using standard compounding at <paramref name="apr"/>/12.</summary>
    public static long AmortizedPayment(long principal, double apr, int termPayments)
    {
        if (principal <= 0 || termPayments <= 0) return 0;
        double r = apr / 12.0;
        if (r <= 1e-6) return (long)Math.Ceiling(principal / (double)termPayments);
        double factor = r / (1.0 - Math.Pow(1.0 + r, -termPayments));
        return Math.Max(1, (long)Math.Round(principal * factor));
    }

    /// <summary>Total scheduled bank loan payments due in the next <paramref name="days"/> days.</summary>
    public static long DueWithin(Simulation sim, int days) => ProjectPayments(sim, days, default);

    internal static long ProjectPayments(Simulation sim, int days, Span<long> payments)
    {
        long total = 0;
        int first = sim.NextBillingDay;
        foreach (var loan in sim.State.BankLoans)
        {
            if (loan.Status != BankLoanStatus.Active) continue;
            long balance = loan.RemainingBalance;
            int made = loan.PaymentsMade;
            int due = loan.NextDueDay;
            for (int i = 0; i < days && balance > 0 && made < loan.TermPayments; i++)
            {
                if (first + i < due) continue;
                long interest = (long)Math.Round(balance * (loan.Apr / 12.0));
                long payment = Math.Min(loan.PaymentAmount, balance + interest);
                if (!payments.IsEmpty) payments[i] += payment;
                total += payment;
                balance -= Math.Max(1, payment - interest);
                made++;
                due += sim.Calendar.DaysPerMonth;
            }
        }

        return total;
    }

    internal static void CollectDaily(Simulation sim)
    {
        var ledger = sim.Ledger;
        int periodDays = sim.Calendar.DaysPerMonth;

        foreach (var loan in sim.State.BankLoans.Where(l => l.Status == BankLoanStatus.Active && sim.Today >= l.NextDueDay)
                     .OrderBy(l => l.Id).ToList())
        {
            long interest = (long)Math.Round(loan.RemainingBalance * (loan.Apr / 12.0));
            long payment = Math.Min(loan.PaymentAmount, loan.RemainingBalance + interest);
            bool covered = sim.State.Rules.Sandbox || ledger.Cash >= payment;

            sim.Pay(LedgerCategory.BankLoanPayments, payment, $"Bank loan payment ({PurposeLabel(loan.Purpose)})");
            loan.NextDueDay += periodDays;

            if (covered)
            {
                loan.PaymentsMade++;
                long principalPaid = Math.Max(1, payment - interest);
                loan.RemainingBalance = Math.Max(0, loan.RemainingBalance - principalPaid);
                if (loan.PaymentsMade >= loan.TermPayments || loan.RemainingBalance <= 0)
                {
                    loan.RemainingBalance = 0;
                    loan.Status = BankLoanStatus.PaidOff;
                    ledger.AdjustCredit(+15);
                    sim.Publish(new BankLoanPaidOff(sim.Clock.Tick, loan.Id, loan.Principal));
                }
                else
                {
                    ledger.AdjustCredit(+2);
                }
            }
            else
            {
                loan.PaymentsMissed++;
                ledger.AdjustCredit(-20);
                sim.Publish(new BankLoanPaymentMissed(sim.Clock.Tick, loan.Id, payment, loan.PaymentsMissed));
                if (loan.PaymentsMissed >= MissesBeforeDefault)
                {
                    loan.Status = BankLoanStatus.Defaulted;
                    ledger.AdjustCredit(-60);
                    sim.Publish(new BankLoanDefaulted(sim.Clock.Tick, loan.Id, loan.RemainingBalance));
                }
            }
        }

        // Healthy operations build modest credit over time.
        if (sim.Today > 0 && sim.Today % 7 == 0 && ledger.Cash >= 0 && ledger.DaysNegativeCash == 0)
        {
            int salesRecent = ledger.Disposals.Count(d => d.Kind is DisposalKind.Retail && sim.Today - d.DayIndex < 7);
            if (salesRecent > 0) ledger.AdjustCredit(+1);
        }

        RecalculateFloorplanLimit(sim);
    }

    public static string PurposeLabel(BankLoanPurpose purpose) => purpose switch
    {
        BankLoanPurpose.Construction => "Construction",
        BankLoanPurpose.Expansion => "Expansion",
        BankLoanPurpose.General => "General",
        _ => "Working capital",
    };
}
