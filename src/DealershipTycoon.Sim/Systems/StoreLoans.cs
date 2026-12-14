using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Systems;

/// <summary>The price and payments of a store loan on one asking price.</summary>
public readonly record struct LoanTerms(long Price, long DownPayment, long Financed, int Payments, double Apr)
{
    public long Payment => Financed / Payments;

    /// <summary>The down payment and every payment together.</summary>
    public long Total => DownPayment + Financed;

    public long CashAfterPayoff(long floorplanOwed) => DownPayment - floorplanOwed;

    /// <summary>Chance for a borrower of this credit grade to stop paying during the loan.</summary>
    public double StopChanceFor(CreditGrade credit) =>
        StoreLoans.StopChance(credit, DownPayment / (double)Math.Max(1, Price), apr: Apr);
}

/// <summary>
/// Buy Here Pay Here (docs/bhph-design.md): the store sells to buyers banks turn down and collects the money itself.
/// The owner chooses the weakest credit and the smallest down payment they'll accept. A buyer who misses
/// <see cref="MissesBeforeRepossession"/> payments gets the car repossessed, and sometimes it can't be found.
/// </summary>
public static class StoreLoans
{
    public const int Payments = 6;
    public const int DaysBetweenPayments = 4;
    public const int MissesBeforeRepossession = 2;
    public const double PriceMarkup = 0.10;
    private const double LegacyFinanceCharge = 0.08;
    // The per-payment rate that yields the old 8% total charge over six equal payments.
    private const double LegacyPeriodicRate = 0.022442198951833;
    public const double MaxApr = 100_000;
    public const double PredatoryAprThreshold = 0.60;
    /// <summary>What a tow company charges to fetch a car. It reaches the lot <see cref="HiredTowDays"/> days later.</summary>
    public const long RepossessionFee = 300;

    public const int HiredTowDays = 2;

    public const long RoughTowTruckPrice = 1_800;
    public const long GoodTowTruckPrice = 3_600;
    /// <summary>The store's own truck, bought once: fuel and a porter's afternoon per repossession, done the same day.</summary>
    public const long TowTruckPrice = GoodTowTruckPrice;

    public const long OwnTruckFee = 50;

    /// <summary>The chance a car comes back with real damage on top of the usual wear, by the buyer's credit.</summary>
    public static double RoughHandlingChance(CreditGrade credit) => credit switch { CreditGrade.Fair => 0.08, CreditGrade.Shaky => 0.15, _ => 0.25 };

    /// <summary>What a repossession costs the store right now.</summary>
    public static long TowFee(bool ownsTruck) => ownsTruck ? OwnTruckFee : RepossessionFee;
    public const double RecoveryChance = 0.6;

    /// <summary>Nothing down is allowed: the buyer drives off for free and the store carries the whole price.</summary>
    public const int MinDownPercent = 0;
    /// <summary>The highest down payment any loan shopper naturally brings.</summary>
    public const int MaxShopperDownPercent = 40;
    /// <summary>No artificial cap on demanded down payment (0–100%); asking over 40% turns shoppers away.</summary>
    public const int MaxDownPercent = 100;
    public const int DefaultDownPercent = 20;

    /// <summary>Loan buyers walk in on top of everyone else, at this share of the usual rate.</summary>
    public const double ShopperShare = 0.6;

    /// <summary>Paying over time, they look at dearer cars than their pocket would buy outright.</summary>
    public const double BudgetFactor = 1.3;

    /// <summary>Loan buyers are mostly there to drive something home.</summary>
    public const double JustLookingShare = 0.2;

    /// <summary>How loan shoppers split by credit; the rest are Bad.</summary>
    private const double FairShare = 0.45, ShakyShare = 0.30;

    /// <summary>How much loan shoppers can put down: a share of them, spread evenly from Low to High percent.</summary>
    private static readonly (double Share, int Low, int High)[] CanPutDownBands = [(0.40, 30, 40), (0.35, 20, 29), (0.25, 10, 19)];

    /// <summary>The share of loan shoppers, 0 to 1, who meet the store's terms.</summary>
    public static double ShareWhoQualify(CreditGrade weakest, int minDownPercent)
    {
        double credit = weakest switch { CreditGrade.Fair => FairShare, CreditGrade.Shaky => FairShare + ShakyShare, _ => 1 };
        double money = CanPutDownBands.Sum(b => b.Share * Math.Clamp(b.High - minDownPercent + 1, 0, b.High - b.Low + 1) / (b.High - b.Low + 1));
        return credit * money;
    }

    /// <summary>How likely a buyer who stops paying does so after 0, 1, 2... payments.</summary>
    private static readonly double[] StopTiming = [0.55, 0.25, 0.10, 0.05, 0.03, 0.02];

    public static double LegacyApr(int daysPerMonth) => LegacyPeriodicRate * PaymentsPerYear(daysPerMonth);

    private static double PaymentsPerYear(int daysPerMonth) => 12.0 * daysPerMonth / DaysBetweenPayments;

    public static bool ValidApr(double apr) => double.IsFinite(apr) && apr >= 0 && apr <= MaxApr;

    public static double CurrentApr(Simulation sim) => sim.State.Rules.StoreLoanApr ?? LegacyApr(sim.Calendar.DaysPerMonth);

    public static LoanTerms Quote(Simulation sim, long askingPrice) =>
        TermsFor(askingPrice, sim.State.Rules.MinDownPercent, sim.State.Rules.StoreLoanApr, sim.Calendar.DaysPerMonth);

    public static LoanTerms TermsFor(long askingPrice, int downPercent, double? apr = null,
        int daysPerMonth = Core.SimCalendar.DefaultDaysPerMonth)
    {
        long price = MarketGuide.RoundTo(askingPrice * (1 + PriceMarkup), 5);
        long down = downPercent <= 0 ? 0 : MarketGuide.RoundTo(price * (downPercent / 100.0), 5);
        double periodicRate = apr.GetValueOrDefault() / PaymentsPerYear(daysPerMonth);
        // Sum the present values of equal payments without dividing by the rate, so 0% works too.
        double pvSum = Enumerable.Range(1, Payments).Sum(payment => Math.Pow(1 + periodicRate, -payment));
        double multiplier = apr is null ? 1 + LegacyFinanceCharge : Payments / Math.Max(1e-9, pvSum);
        long principal = Math.Max(0, price - down);
        double rawFinanced = principal * multiplier;
        long financed = !double.IsFinite(rawFinanced) || rawFinanced >= 1_000_000_000_000d
            ? 1_000_000_000_000L
            : (long)Math.Round(rawFinanced);
        return new LoanTerms(price, down, financed, Payments, apr ?? LegacyApr(daysPerMonth));
    }

    /// <summary>Compare the new contract cost with what the same sticker price cost under the original terms.</summary>
    internal static double EffectiveAskingPrice(Simulation sim, long askingPrice, LoanTerms quote) =>
        sim.State.Rules.StoreLoanApr is null ? askingPrice
            : askingPrice * (quote.Total / (double)Math.Max(1, TermsFor(askingPrice, sim.State.Rules.MinDownPercent).Total));

    /// <summary>
    /// Probability that a loan shopper ignores predatory financing math (&gt; 60% APR) and signs anyway.
    /// Most buyers reject extreme APRs, while financially desperate or naive shoppers still occasionally bite.
    /// </summary>
    public static double PredatoryAcceptChance(CreditGrade credit, int creditScore, double apr)
    {
        if (!double.IsFinite(apr) || apr <= PredatoryAprThreshold) return 0;

        double baseSucker = credit switch
        {
            CreditGrade.Bad => 0.22,
            CreditGrade.Shaky => 0.11,
            _ => 0.035,
        };
        double floor = credit switch
        {
            CreditGrade.Bad => 0.018,
            CreditGrade.Shaky => 0.008,
            _ => 0.0025,
        };
        double scoreMod = creditScore < 480 ? 1.25 : creditScore > 620 ? 0.70 : 1.0;
        double decay = 1.0 / (1.0 + Math.Log10(Math.Max(1.0, apr / PredatoryAprThreshold)) * 1.45);
        return Math.Clamp(Math.Max(floor, baseSucker * decay * scoreMod), 0, 0.35);
    }

    internal static bool IsSuckerForPredatoryLoan(Simulation sim, CustomerMind mind, Car car, long guide)
    {
        if (mind.Credit is not { } credit || sim.State.Rules.StoreLoanApr is not { } apr || apr <= PredatoryAprThreshold)
        {
            return false;
        }

        if (car.StickerPrice > mind.Budget * 1.35 || car.StickerPrice > Math.Max(1, guide) * 1.45)
        {
            return false;
        }

        double chance = PredatoryAcceptChance(credit, mind.CreditScore, apr);
        ulong hash = VinGenerator.StableHash($"{mind.PersonProfileId}|{car.Id}|{sim.Today}|sucker");
        return (hash / (double)ulong.MaxValue) < chance;
    }

    /// <summary>The chance a buyer stops paying before the loan is done. Money down, credit score, and predatory APRs drive defaults.</summary>
    internal static double StopChance(CreditGrade credit, double downShare, int? creditScore = null, double? apr = null)
    {
        double usual = credit switch { CreditGrade.Fair => 0.15, CreditGrade.Shaky => 0.40, _ => 0.70 };
        double scoreFactor = creditScore is { } score
            ? Math.Clamp(1.0 + (DefaultScoreFor(credit) - score) / 220.0, 0.75, 1.25)
            : 1.0;
        double baseChance = usual * Math.Clamp(1.35 - 2 * downShare, 0.4, 1.3) * scoreFactor;
        if (apr is { } rate && rate > PredatoryAprThreshold)
        {
            double extra = Math.Min(0.45, Math.Log10(1.0 + (rate - PredatoryAprThreshold) * 2.5) * 0.28);
            return Math.Clamp(baseChance + extra, 0, 0.95);
        }

        return baseChance;
    }

    public static int DefaultScoreFor(CreditGrade grade) => grade switch
    {
        CreditGrade.Fair => 620,
        CreditGrade.Shaky => 540,
        _ => 440,
    };

    /// <summary>A new loan shopper's credit tier, numeric FICO-style score, and max down share.</summary>
    internal static (CreditGrade Credit, int CreditScore, int CanPutDown) DrawBuyer(Core.SimRandom rng)
    {
        double grade = rng.NextDouble();
        var credit = grade < FairShare ? CreditGrade.Fair : grade < FairShare + ShakyShare ? CreditGrade.Shaky : CreditGrade.Bad;
        int creditScore = credit switch
        {
            CreditGrade.Fair => rng.Range(580, 660),
            CreditGrade.Shaky => rng.Range(500, 580),
            _ => rng.Range(380, 500),
        };
        double money = rng.NextDouble();
        int band = money < CanPutDownBands[0].Share ? 0 : money < CanPutDownBands[0].Share + CanPutDownBands[1].Share ? 1 : 2;
        return (credit, creditScore, rng.Range(CanPutDownBands[band].Low, CanPutDownBands[band].High + 1));
    }

    /// <summary>
    /// Why the store won't write this loan, in the words the owner sees, or null if it will. Cash only matters once
    /// there's a car: the bank is paid for it the day it leaves.
    /// </summary>
    internal static string? WhyNot(Simulation sim, CustomerMind mind, Car? car = null, LoanTerms? agreed = null)
    {
        var rules = sim.State.Rules;
        if (agreed is null)
        {
            if (!rules.LendingEnabled) return "No store loans on offer";
            if (mind.Credit > rules.WeakestCredit) return "Turned down for credit";
            if (mind.CanPutDown < rules.MinDownPercent) return "Couldn't make the down payment";
        }
        if (car is not null && !rules.Sandbox
            && sim.Ledger.Cash + (agreed ?? Quote(sim, car.StickerPrice)).CashAfterPayoff(car.FloorplanOwed) < 0)
        {
            return "Not enough cash to lend";
        }

        return null;
    }

    /// <summary>Once a day: take the payments that are due, and repossess from buyers who have missed too many.</summary>
    internal static void CollectDaily(Simulation sim)
    {
        var rng = sim.State.Random;
        foreach (var towed in sim.State.Loans.Where(l => l.Status == LoanStatus.Towing && l.PickupDay <= sim.Today).OrderBy(l => l.Id).ToList())
        {
            CompleteRepossession(sim, towed);
        }

        foreach (var loan in sim.State.Loans.Where(l => l.Status == LoanStatus.Open && l.NextDueDay <= sim.Today)
                     .OrderBy(l => l.Id).ToList())
        {
            if (!loan.Stopped)
            {
                double p = StopChance(loan.Credit, loan.DownPayment / (double)Math.Max(1, PriceOf(loan)), loan.BuyerCreditScore, loan.Apr);
                double earlier = StopTiming.Take(loan.PaymentsMade).Sum();
                double now = StopTiming[Math.Min(loan.PaymentsMade, StopTiming.Length - 1)];
                loan.Stopped = rng.Chance(p * now / Math.Max(0.01, 1 - p * earlier));
                if (loan.Stopped && loan.Apr is >= PredatoryAprThreshold)
                {
                    City.CitySystem.RecordPredatoryOrDefaultImpact(sim, loan.BuyerPersonId, loan.Apr, repossessed: false);
                }
            }

            loan.NextDueDay += DaysBetweenPayments;
            if (loan.Stopped)
            {
                loan.PaymentsMissed++;
                if (loan.PaymentsMissed >= MissesBeforeRepossession)
                {
                    Repossess(sim, loan);
                }
                else
                {
                    sim.Publish(new LoanPaymentMissed(sim.Clock.Tick, loan.Id, loan.BuyerName, loan.CarDescription));
                }

                continue;
            }

            long payment = loan.NextPayment;
            loan.PaymentsMade++;
            loan.Collected += payment;
            sim.Receive(LedgerCategory.LoanPayments, payment, $"Loan payment from {loan.BuyerName}: {loan.CarDescription}");
            if (loan.PaymentsMade >= loan.PaymentsDue)
            {
                loan.Status = LoanStatus.PaidOff;
                sim.State.MutableLoanCars.Remove(loan.CarId);
                City.CitySystem.RecordLoanPaidOff(sim, loan.BuyerPersonId);
                sim.Publish(new LoanPaidOff(sim.Clock.Tick, loan.Id, loan.BuyerName, loan.CarDescription));
            }
        }
    }

    /// <summary>The price the loan was written at: the down payment plus what was borrowed before the charge.</summary>
    private static long PriceOf(StoreLoan loan) =>
        loan.SalePrice ?? loan.DownPayment + (long)Math.Round(loan.Financed / (1 + LegacyFinanceCharge));

    /// <summary>Sends for the car. With a working tow truck it's back today; otherwise a tow company takes a couple of days.</summary>
    private static void Repossess(Simulation sim, StoreLoan loan)
    {
        bool useOwnTruck = sim.CanDispatchTowTruck(out string unavailableReason);
        long fee = TowFee(useOwnTruck);
        sim.Pay(LedgerCategory.Repossession, fee, $"Repossession: {loan.CarDescription}");
        sim.State.MutableSoldCars.RemoveAll(s => s.CarId == loan.CarId); // they no longer have it to bring back
        if (useOwnTruck)
        {
            DispatchTowTruck(sim);
            CompleteRepossession(sim, loan);
            return;
        }

        if (sim.FindTowTruck() is { } brokenTruck)
        {
            sim.Publish(new TowTruckUnavailable(sim.Clock.Tick, loan.Id, brokenTruck.Id, unavailableReason));
        }

        loan.Status = LoanStatus.Towing;
        loan.PickupDay = sim.Today + HiredTowDays;
        sim.Publish(new CarTowDispatched(sim.Clock.Tick, loan.Id, loan.BuyerName, loan.CarDescription, loan.PickupDay, fee));
    }

    private static void DispatchTowTruck(Simulation sim)
    {
        if (sim.FindTowTruck() is { } truck)
        {
            var rng = sim.State.Random;
            truck.ActualMileage += rng.Range(45, 131);
            truck.DaysSinceStarted = 0;
            PartId[] worn =
            [
                PartId.Tires, PartId.Brakes, PartId.ShocksBushings,
                PartId.BlockPistonsRings, PartId.TransmissionCore, PartId.Battery,
            ];
            foreach (var partId in worn)
            {
                truck.Part(partId).ApplyWear(0.6 + rng.NextDouble() * 1.1);
            }

            truck.RecalculateCondition(sim.Content);
        }

        var porter = sim.State.Staff.Where(s => s.Role == "porter")
            .OrderByDescending(s => s.Energy)
            .ThenBy(s => s.Id)
            .FirstOrDefault();
        if (porter is not null)
        {
            porter.CarsMoved++;
            if (porter.GainExperience(0.30))
            {
                sim.Publish(new StaffSkillImproved(sim.Clock.Tick, porter.Id, porter.Name, porter.SkillScore));
            }
        }
    }

    /// <summary>The tow reaches the car, or doesn't: it comes back to the lot, or it can't be found.</summary>
    private static void CompleteRepossession(Simulation sim, StoreLoan loan)
    {
        var rng = sim.State.Random;
        long unpaid = loan.Owed;
        sim.State.MutableLoanCars.Remove(loan.CarId, out var car);
        if (car is null || !rng.Chance(RecoveryChance))
        {
            loan.Status = LoanStatus.Lost;
            sim.WriteOff(loan, unpaid, car?.ModelId ?? string.Empty);
            City.CitySystem.RecordPredatoryOrDefaultImpact(sim, loan.BuyerPersonId, loan.Apr, repossessed: true);
            sim.Publish(new LoanCarLost(sim.Clock.Tick, loan.Id, loan.BuyerName, loan.CarDescription, unpaid));
            return;
        }

        loan.Status = LoanStatus.Repossessed;
        int milesBefore = car.ActualMileage;
        Wear(sim, car);
        bool roughHandled = RoughHandling(sim, car, loan.Credit);
        int repoMiles = Math.Max(0, car.ActualMileage - milesBefore);
        PeopleDirectory.RecordRepossession(sim, loan, car, repoMiles, roughHandled);
        City.CitySystem.RecordPredatoryOrDefaultImpact(sim, loan.BuyerPersonId, loan.Apr, repossessed: true);
        sim.TakeBack(car, loan, unpaid);
        sim.Publish(new CarRepossessed(sim.Clock.Tick, loan.Id, car.Id, loan.BuyerName, loan.CarDescription));
    }

    /// <summary>Now and then a car comes back wrecked or stripped, well past ordinary wear. The shop has to find out what.</summary>
    private static bool RoughHandling(Simulation sim, Car car, CreditGrade credit)
    {
        var rng = sim.State.Random;
        if (!rng.Chance(RoughHandlingChance(credit)))
        {
            return false;
        }

        PartId[] bodyAndRunning =
        [
            PartId.BodyPanelsPaint, PartId.FrameSubframe, PartId.GlassWindshield, PartId.InteriorTrim, PartId.ShocksBushings,
            PartId.SteeringAlignment, PartId.AxleDiffCv, PartId.TransmissionCore, PartId.BlockPistonsRings, PartId.Radiator,
        ];
        for (int i = 0; i < 5; i++)
        {
            car.Part(bodyAndRunning[rng.Range(0, bodyAndRunning.Length)]).ApplyWear(rng.Range(40, 81));
        }

        // Something big is gone: a seized engine, a gutted transmission, a bent frame.
        PartId[] major = [PartId.BlockPistonsRings, PartId.TransmissionCore, PartId.FrameSubframe, PartId.AxleDiffCv];
        car.Part(major[rng.Range(0, major.Length)]).ApplyWear(100);

        // Someone sold the tires and the battery.
        if (rng.Chance(0.5)) car.Part(PartId.Tires).ApplyWear(100);
        if (rng.Chance(0.5)) car.Part(PartId.Battery).ApplyWear(100);
        car.RecalculateCondition(sim.Content);
        return true;
    }

    /// <summary>What a car goes through with someone who has stopped paying for it.</summary>
    private static void Wear(Simulation sim, Car car)
    {
        var rng = sim.State.Random;
        // What the shop knew was bad still is. Everything else it knew is out of date: new damage has to be found.
        var knownBad = car.Parts.Where(DiagnosticEngine.IsKnownBad).ToHashSet();
        car.ActualMileage += rng.Range(500, 3_000);
        PartId[] neglected = [PartId.BodyPanelsPaint, PartId.Tires, PartId.Brakes, PartId.Battery];
        foreach (var part in neglected)
        {
            car.Part(part).ApplyWear(rng.Range(30, 56));
        }

        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            car.Part((PartId)i).ApplyWear(rng.Range(8, 19));
        }

        foreach (var part in car.Parts.Where(p => !knownBad.Contains(p) && p.FaultState != PartFaultState.Patched))
        {
            part.Knowledge = PartKnowledge.Unknown;
        }

        car.RecalculateCondition(sim.Content);
    }

    /// <summary>Lump-sum buyout an outside finance company will pay right now for an open store loan note.</summary>
    public static long BuyoutValue(StoreLoan loan)
    {
        if (loan.Status != LoanStatus.Open || loan.Owed <= 0)
        {
            return 0;
        }

        double rate = loan.Credit switch
        {
            CreditGrade.Fair => 0.80,
            CreditGrade.Shaky => 0.72,
            _ => 0.62,
        };
        rate -= loan.PaymentsMissed * 0.14;
        if (loan.Apr is { } apr && apr > PredatoryAprThreshold)
        {
            rate *= Math.Clamp(1.0 - Math.Log10(1.0 + (apr - PredatoryAprThreshold)) * 0.25, 0.40, 1.0);
        }

        rate = Math.Clamp(rate, 0.20, 0.85);
        long quote = Math.Max(50, MarketGuide.RoundTo(loan.Owed * rate, 25));
        return Math.Min(loan.Owed, quote);
    }

    internal static Commands.CommandResult GrantGraceExtension(Simulation sim, int loanId)
    {
        var loan = sim.Loans.FirstOrDefault(l => l.Id == loanId);
        if (loan is null) return Commands.CommandResult.Fail("That store loan doesn't exist.");
        if (loan.Status != LoanStatus.Open) return Commands.CommandResult.Fail("Only active store loans can be extended.");
        if (loan.PaymentsMissed <= 0) return Commands.CommandResult.Fail("This buyer hasn't missed a payment yet.");
        if (loan.GraceUsed) return Commands.CommandResult.Fail("You have already granted a grace extension on this loan.");

        loan.GraceUsed = true;
        loan.PaymentsMissed = Math.Max(0, loan.PaymentsMissed - 1);
        loan.NextDueDay = Math.Max(loan.NextDueDay, sim.Today) + DaysBetweenPayments;
        if (loan.Stopped && sim.State.Random.Chance(0.55))
        {
            loan.Stopped = false;
        }

        City.CitySystem.RecordLoanGrace(sim, loan.BuyerPersonId);
        return Commands.CommandResult.Ok;
    }

    internal static Commands.CommandResult OrderEarlyRepossession(Simulation sim, int loanId)
    {
        var loan = sim.Loans.FirstOrDefault(l => l.Id == loanId);
        if (loan is null) return Commands.CommandResult.Fail("That store loan doesn't exist.");
        if (loan.Status != LoanStatus.Open) return Commands.CommandResult.Fail("This loan is no longer open for repossession.");
        if (loan.PaymentsMissed < 1) return Commands.CommandResult.Fail("Buyers must miss at least one payment before repossession.");

        Repossess(sim, loan);
        return Commands.CommandResult.Ok;
    }

    internal static Commands.CommandResult SellNote(Simulation sim, int loanId)
    {
        var loan = sim.Loans.FirstOrDefault(l => l.Id == loanId);
        if (loan is null) return Commands.CommandResult.Fail("That store loan doesn't exist.");
        if (loan.Status != LoanStatus.Open || loan.Owed <= 0) return Commands.CommandResult.Fail("Only open loans with a balance owed can be sold.");

        long unpaid = loan.Owed;
        long buyout = BuyoutValue(loan);
        loan.Collected += buyout;
        loan.Status = LoanStatus.Sold;
        sim.State.MutableLoanCars.Remove(loan.CarId, out var car);
        sim.Ledger.MutableDisposals.Add(new CarDisposal(sim.Today, DisposalKind.WriteOff, loan.CarDescription, buyout, unpaid,
            sim.Today - loan.SoldDay, car?.ModelId ?? string.Empty, OnStoreLoan: true, LoanId: loan.Id,
            BuyerPersonId: loan.BuyerPersonId, BuyerName: loan.BuyerName));
        sim.Receive(LedgerCategory.LoanPayments, buyout, $"Sold store loan note: {loan.BuyerName} ({loan.CarDescription})");
        City.CitySystem.RecordLoanSoldOrForgiven(sim, loan.BuyerPersonId, forgiven: false);
        return Commands.CommandResult.Ok;
    }

    internal static Commands.CommandResult WriteOffLoan(Simulation sim, int loanId)
    {
        var loan = sim.Loans.FirstOrDefault(l => l.Id == loanId);
        if (loan is null) return Commands.CommandResult.Fail("That store loan doesn't exist.");
        if (loan.Status != LoanStatus.Open || loan.Owed <= 0) return Commands.CommandResult.Fail("Only open loans with an unpaid balance can be written off.");

        long unpaid = loan.Owed;
        sim.State.MutableLoanCars.Remove(loan.CarId, out var car);
        loan.Status = LoanStatus.Lost;
        sim.WriteOff(loan, unpaid, car?.ModelId ?? string.Empty);
        City.CitySystem.RecordLoanSoldOrForgiven(sim, loan.BuyerPersonId, forgiven: true);
        return Commands.CommandResult.Ok;
    }
}
