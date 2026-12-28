using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Inventory;

public sealed record RepairMethodQuote(RepairTier Tier, long ItemCost, double LaborHours, ReconRoiEstimate Plan,
    RepairOutcome Outcome);

/// <summary>Standalone part at retail handover, before any further wear. No hidden diagnoses are consulted.</summary>
public sealed record RepairOutcome(int? MinHealth, int? MaxHealth, bool CuresQuirk, double? ComebackChance,
    long ClaimCost, bool StorePays);

public sealed record ReconRoiEstimate(
    long EstReconCost,
    int EstLeadDays,
    long EstCarryInterest,
    long ProjectedRetailValue,
    long ProjectedRetailProfit,
    long UnrepairedRetailProfit,
    long ImmediateWholesaleValue,
    long ImmediateWholesaleProfit,
    bool RecommendRecon)
{
    public long RepairAdvantage => ProjectedRetailProfit - Math.Max(UnrepairedRetailProfit, ImmediateWholesaleProfit);
}

/// <summary>
/// What the market guide thinks a car is worth: Printed monthly Book (retail), Live Retail (what buyers pay today),
/// and Live Wholesale (what auctions/wholesalers clear at today). Smooth fractional-month age avoids Jan-1 cliffs.
/// </summary>
public sealed class MarketGuide
{
    public const long SalvageFloor = 300;
    public const double DefaultOrphanDiscount = 0.16;

    private enum ValuationBasis
    {
        PrintedBook,
        LiveRetail,
        LiveWholesale,
    }

    private readonly ContentDatabase _content;
    private readonly Func<int> _dayIndexProvider;
    private readonly SimCalendar _calendar;
    private readonly WorldCatalog? _catalog;
    private readonly MarketState? _market;
    private readonly PartsMarketState? _partsMarket;

    public MarketGuide(ContentDatabase content, int currentYear, WorldCatalog? catalog = null)
        : this(
            content,
            () => 0,
            new SimCalendar(new DateOnly(currentYear, 3, 4), SimCalendar.DefaultDaysPerMonth),
            catalog,
            null,
            null)
    {
    }

    public MarketGuide(ContentDatabase content, Func<int> yearProvider, WorldCatalog? catalog = null)
        : this(
            content,
            () => (yearProvider() - 1985) * 12 * SimCalendar.DefaultDaysPerMonth,
            new SimCalendar(new DateOnly(1985, 3, 4), SimCalendar.DefaultDaysPerMonth),
            catalog,
            null,
            null)
    {
    }

    public MarketGuide(
        ContentDatabase content,
        Func<int> dayIndexProvider,
        SimCalendar calendar,
        WorldCatalog? catalog = null,
        MarketState? market = null,
        PartsMarketState? partsMarket = null)
    {
        _content = content;
        _dayIndexProvider = dayIndexProvider;
        _calendar = calendar;
        _catalog = catalog;
        _market = market;
        _partsMarket = partsMarket;
    }

    private MarketBalanceDef Balance => _content.Balance.Market;

    /// <summary>The buyer demographic the car suits (an id from segments.json).</summary>
    public string SegmentIdFor(Car car) =>
        Demographics.Of(_content, _catalog, car.ModelId, car.Year, car.ModelYearSpecId);

    public double OrphanDiscountFor(Manufacturer? maker)
    {
        if (maker is not { IsOrphan: true })
        {
            return 0.0;
        }

        int defunctYear = maker.DefunctYear ?? _calendar.DateOf(_dayIndexProvider()).Year;
        double yearsDefunct = Math.Max(0.5, _calendar.CurrentYearFraction(_dayIndexProvider()) - defunctYear);
        return Math.Clamp(
            Balance.OrphanBaseDiscount + Balance.OrphanAnnualDecay * yearsDefunct,
            Balance.OrphanBaseDiscount,
            Balance.OrphanMaxDiscount);
    }

    /// <summary>Retail value of the car as the store and monthly printed book see it (never leaks hidden health), rounded to $25.</summary>
    public long Retail(Car car) =>
        RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false, ValuationBasis.PrintedBook) - KnownRepairCost(car) * 1.2), 25);

    /// <summary>An asking price this far over the guide mostly turns customers away.</summary>
    public const double PricedHighOverGuide = 0.12;

    /// <summary>True when the asking price sits more than <see cref="PricedHighOverGuide"/> over today's guide.</summary>
    public bool IsPricedHigh(Car car) => car.StickerPrice > Retail(car) * (1 + PricedHighOverGuide);

    /// <summary>What a buyer thinks the car is worth: the guide price, or with known problems kept quiet, the price as if it had none.</summary>
    public long BuyerValue(Car car) => car.DiscloseProblems
        ? Retail(car)
        : RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false, ValuationBasis.PrintedBook)), 25);

    /// <summary>
    /// The problems the store knows of (known defects, diagnosed or verified failing parts), as concealed comeback
    /// risks for a sale where they weren't disclosed.
    /// </summary>
    public IReadOnlyList<HiddenProblem> KnownProblems(Car car)
    {
        var problems = new List<HiddenProblem>();
        foreach (var defect in car.KnownDefects)
        {
            string name = _content.Defects.TryGet(defect.DefectId, out var def) ? def.Name : defect.DefectId;
            problems.Add(new HiddenProblem(name, EstimateLegacyRepair(defect.DefectId), Concealed: true));
        }

        var covered = car.Defects.Select(d => d.DefectId).ToHashSet(StringComparer.Ordinal);
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var part = car.Parts[i];
            var def = _content.VehicleParts[i];
            bool failing = part.FaultState is PartFaultState.Failing or PartFaultState.Failed;
            bool known = part.Knowledge == PartKnowledge.Diagnosed || (part.Knowledge == PartKnowledge.Verified && failing);
            if (!known || (def.LegacyDefectId is not null && covered.Contains(def.LegacyDefectId)))
            {
                continue;
            }

            double partMult = _partsMarket?.PriceMultiplierFor((PartId)i) ?? 1.0;
            long cost = (long)Math.Round(def.BasePartsCost * partMult) + (long)Math.Round(def.BaseLaborHours * 25.0);
            problems.Add(new HiddenProblem(def.Name, cost, Concealed: true));
        }

        return problems;
    }

    /// <summary>What it's really worth if actual mileage, hidden health, live buyer index, and every defect were known.</summary>
    public long TrueRetail(Car car) =>
        RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: true, includeHiddenState: true, ValuationBasis.LiveRetail) - TrueRepairCost(car) * 1.2), 25);

    /// <summary>What a wholesaler pays today using live wholesale segment index and pricing in half of unknown defects.</summary>
    public long Wholesale(Car car)
    {
        long actualBook = RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: true, includeHiddenState: false, ValuationBasis.LiveWholesale) - KnownRepairCost(car) * 1.2), 25);
        double unknown = Math.Max(0, TrueRepairCost(car) - KnownRepairCost(car)) * 0.5;
        return RoundTo(Math.Max(SalvageFloor, actualBook * Balance.WholesaleRate - unknown), 25);
    }

    /// <summary>Live auction wholesale value from visible wear, known defects, and the segment's live wholesale index.</summary>
    public long AuctionWholesale(Car car)
    {
        long liveRetailAtDisplayed = RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false, ValuationBasis.LiveWholesale) - KnownRepairCost(car) * 1.2), 25);
        return RoundTo(Math.Max(SalvageFloor, liveRetailAtDisplayed * Balance.WholesaleRate), 25);
    }

    /// <summary>
    /// What the store believes the car needs: known defects, plus parts a tech diagnosed (even if the diagnosis is
    /// wrong, since the store can't tell) or verified as failing. Never reads hidden fault state for unverified parts.
    /// </summary>
    public long KnownRepairCost(Car car) => RepairCostOf(car, knownOnly: true);

    internal long EstimateLegacyRepair(string defectId) => (long)Math.Round(RepairCost(defectId) * LegacyRepairPriceIndex);

    private double LegacyRepairPriceIndex =>
        _partsMarket is { Categories.Count: > 0 } ? _partsMarket.Categories.Values.Average(c => c.PriceIndex) : 1.0;

    /// <summary>What the car really needs: every defect and every failing part.</summary>
    private long TrueRepairCost(Car car) => RepairCostOf(car, knownOnly: false);

    private long RepairCostOf(Car car, bool knownOnly)
    {
        var defects = knownOnly ? car.KnownDefects : car.Defects;
        long bridge = defects.Sum(d => (long)RepairCost(d.DefectId));
        var covered = defects.Select(d => d.DefectId).ToHashSet(StringComparer.Ordinal);
        long extraParts = 0;
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var part = car.Parts[i];
            bool failing = part.FaultState is PartFaultState.Failing or PartFaultState.Failed;
            bool counts = knownOnly
                ? part.Knowledge == PartKnowledge.Diagnosed || (part.Knowledge == PartKnowledge.Verified && failing)
                : failing;
            if (!counts)
            {
                continue;
            }

            var def = _content.VehicleParts[i];
            if (def.LegacyDefectId is not null && covered.Contains(def.LegacyDefectId))
            {
                continue;
            }

            double partMult = _partsMarket?.PriceMultiplierFor((PartId)i) ?? 1.0;
            extraParts += (long)Math.Round(def.BasePartsCost * partMult) + (long)Math.Round(def.BaseLaborHours * 25.0);
        }

        return (long)Math.Round(bridge * LegacyRepairPriceIndex) + extraParts;
    }

    /// <summary>
    /// What can bring a buyer back: defects not yet found, failing parts nobody has diagnosed, and patched parts;
    /// with <paramref name="includeWear"/> (a warranty sale), worn parts too. Priced like <see cref="TrueRepairCost"/>.
    /// </summary>
    public IReadOnlyList<HiddenProblem> HiddenProblems(Car car, bool includeWear = false)
    {
        var problems = new List<HiddenProblem>();
        double bridgeMult = _partsMarket is { Categories.Count: > 0 } ? _partsMarket.Categories.Values.Average(c => c.PriceIndex) : 1.0;
        foreach (var defect in car.Defects.Where(d => !d.Known))
        {
            string name = _content.Defects.TryGet(defect.DefectId, out var def) ? def.Name : defect.DefectId;
            problems.Add(new HiddenProblem(name, (long)Math.Round(RepairCost(defect.DefectId) * bridgeMult)));
        }

        var covered = car.Defects.Select(d => d.DefectId).ToHashSet(StringComparer.Ordinal);
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var part = car.Parts[i];
            var def = _content.VehicleParts[i];
            if (def.LegacyDefectId is not null && covered.Contains(def.LegacyDefectId))
            {
                continue;
            }

            bool known = part.Knowledge == PartKnowledge.Diagnosed || part.Knowledge == PartKnowledge.Verified;
            (double chance, bool warrantyOnly)? risk = part.FaultState switch
            {
                PartFaultState.Failing or PartFaultState.Failed when !known => (Systems.Comebacks.HiddenChance, false),
                PartFaultState.Patched => (Systems.Comebacks.PatchedChance, false),
                PartFaultState.Worn when includeWear => (Systems.Comebacks.WornChance, true),
                _ => null,
            };
            if (risk is not { } r)
            {
                continue;
            }

            problems.Add(new HiddenProblem(def.Name, ClaimCost((PartId)i), r.chance, r.warrantyOnly));
        }

        return problems;
    }

    private long ClaimCost(PartId id)
    {
        var def = _content.VehicleParts[(int)id];
        return (long)Math.Round(def.BasePartsCost * (_partsMarket?.PriceMultiplierFor(id) ?? 1.0))
            + (long)Math.Round(def.BaseLaborHours * 25.0);
    }

    private RepairOutcome MethodOutcome(Simulation sim, Car car, PartId id, RepairTier tier)
    {
        if (tier == RepairTier.Skip) return new(null, null, false, null, 0, false);
        var spec = DiagnosticEngine.ReplacementFor(_content.VehicleParts[(int)id], tier);
        bool warranty = car.BuyersGuide == BuyersGuide.Warranty30;
        double chance = Systems.Comebacks.PatchedChance;
        if (spec is { } replacement)
        {
            int count = replacement.High - replacement.Low + 1;
            int worn = Enumerable.Range(replacement.Low, count).Count(h => PartState.FaultForHealth(h) == PartFaultState.Worn);
            chance = warranty ? Systems.Comebacks.WornChance * worn / count : 0;
        }
        if (car.IsFactoryNew) chance = 0;
        long cost = chance > 0 ? ClaimCost(id) : 0;
        return new(spec?.Low, spec?.High, spec?.Cures ?? false, chance, cost,
            chance > 0 && (warranty || cost <= sim.State.Rules.AsIsGoodwillLimit));
    }

    /// <summary>
    /// What a plan's remaining work should add to the guide price. Putting right a bad part removes the guide's
    /// deduction for it; replacing a part that still works only lifts the car's condition, which is worth far less.
    /// </summary>
    public long ProjectedGain(Car car, ReconPlan plan)
    {
        long gain = 0;
        double lift = 0;
        foreach (var item in plan.Items.Where(i => !i.Completed && i.Tier != RepairTier.Skip))
        {
            var part = car.Part(item.PartId);
            if (DiagnosticEngine.IsKnownBad(part))
            {
                gain += item.ProjectedRetailGain;
                continue;
            }

            var system = VehicleComponentCatalog.SystemOf(item.PartId);
            double systemParts = Enumerable.Range(0, VehicleComponentCatalog.PartCount)
                .Where(i => VehicleComponentCatalog.SystemOf((PartId)i) == system)
                .Sum(i => _content.VehicleParts[i].ValueWeight);
            int believed = part.Knowledge switch
            {
                PartKnowledge.Verified => part.Health,
                PartKnowledge.Checked => part.CheckedHealth,
                _ => 75,
            };
            lift += _content.VehicleSystems[(int)system].Weight
                * _content.VehicleParts[(int)item.PartId].ValueWeight / Math.Max(0.001, systemParts)
                * Math.Max(0, 96 - believed);
        }

        if (lift > 0)
        {
            int better = Math.Min(99, car.Condition + (int)Math.Round(lift));
            gain += (long)Math.Round(
                RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false, ValuationBasis.PrintedBook, better)
                - RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false, ValuationBasis.PrintedBook));
        }

        return gain;
    }

    /// <summary>Reprice an editable plan just as changing one method would, without ordering kits or editing the car.</summary>
    public IReadOnlyList<RepairMethodQuote> CompareRepairMethods(Simulation sim, Car car, PartId partId)
    {
        if (!sim.CanEditRepairMethods(car) || car.ActiveReconPlan is not { } plan ||
            plan.Items.FirstOrDefault(i => i.PartId == partId) is not { } current) return [];

        var draft = new ReconPlan();
        foreach (var item in plan.Items)
            draft.MutableItems.Add(new ReconPlanItem(item.PartId, item.Tier, 0, 0, 0));
        var target = draft.Items.First(i => i.PartId == partId);
        var tools = DiagnosticEngine.CollectBayToolTags(sim);
        var quotes = new List<RepairMethodQuote>();
        foreach (var tier in Enum.GetValues<RepairTier>())
        {
            // Keeping the current method doesn't execute a command or reprice the plan.
            if (tier == current.Tier)
            {
                quotes.Add(new(tier, current.EstimatedCost, current.LaborHours, EstimateReconRoi(sim, car),
                    MethodOutcome(sim, car, partId, tier)));
                continue;
            }
            if (!DiagnosticEngine.IsRepairTierAllowed(sim.Content, car, partId, tier)) continue;
            target.Tier = tier;
            draft.RecalculateTotals(sim.Content, sim.State.Catalog, car, sim.State.PartsMarket, tools);
            quotes.Add(new(tier, target.EstimatedCost, target.LaborHours, EstimateReconRoi(sim, car, draft),
                MethodOutcome(sim, car, partId, tier)));
        }
        return quotes;
    }

    public ReconRoiEstimate EstimateReconRoi(Simulation sim, Car car) => EstimateReconRoi(sim, car, car.ActiveReconPlan);

    private ReconRoiEstimate EstimateReconRoi(Simulation sim, Car car, ReconPlan? repairPlan)
    {
        long immediateWholesale = Wholesale(car);
        long wholesaleProfit = immediateWholesale - car.TotalInvested;

        long estReconCost;
        int leadDays = 0;
        long projectedGain;
        bool repairs;
        if (repairPlan is { } plan)
        {
            // Only work still to do: finished items are already in TotalInvested (and in the car's value).
            var remaining = plan.Items.Where(i => !i.Completed && i.Tier != RepairTier.Skip).ToList();
            estReconCost = remaining.Sum(i => i.EstimatedCost);
            projectedGain = ProjectedGain(car, plan);
            repairs = remaining.Count > 0;
            if (car.WaitingForPartsUntilDay != 0)
            {
                // Negative means the order has been fulfilled, including kits pulled from stock.
                leadDays = Math.Max(0, car.WaitingForPartsUntilDay - sim.Today);
            }
            else
            {
                // Match the shop's ordering sequence without reserving any kits for this preview.
                var used = new Dictionary<string, int>();
                foreach (var item in remaining)
                {
                    int days = DiagnosticEngine.ComputeLeadDays(sim.Content, sim.State.Catalog, sim.State.PartsMarket, car, item.PartId, item.Tier);
                    if (days == 0) continue;
                    string category = PartCategoryCatalog.CategoryOf(item.PartId);
                    int count = used.GetValueOrDefault(category);
                    if (count < sim.PartsMarket.StockCount(category)) used[category] = count + 1;
                    else leadDays = Math.Max(leadDays, days);
                }
            }
        }
        else
        {
            // Fixing every known issue undoes exactly the guide's known-repair deduction, no more.
            long knownCost = KnownRepairCost(car);
            estReconCost = knownCost;
            projectedGain = (long)Math.Round(knownCost * 1.2);
            repairs = knownCost > 0;
        }

        // Every visit with repairs ends in a cleaning. It only adds to a car not already shining from the last one:
        // a repair has the condition reassessed, and cleaning then puts back what it had.
        if (repairs || !car.Detailed)
        {
            estReconCost += (long)sim.Content.Balance.Staff.DetailCost;
        }

        int cleanedCondition = car.Detailed ? car.Condition
            : Math.Max(car.Condition, Math.Min(98, car.Condition + sim.Content.Balance.Staff.DetailConditionGain));

        long cleaningGain = (long)Math.Round(
            RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false, ValuationBasis.PrintedBook, cleanedCondition)
            - RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false, ValuationBasis.PrintedBook));

        long Carry(int days) => sim.State.Rules.Sandbox ? 0 :
            Systems.DailySystem.ProjectCarLoan(sim, car, sim.NextBillingDay, days).Interest;
        const int estimatedRetailDays = 2;
        long estInterest = Carry(leadDays + estimatedRetailDays);

        // A repaired car can't list above its clean (no-known-defect) guide value. Without this cap a car pinned at
        // the salvage floor would "gain" its whole repair bill back and recon would always look profitable.
        long cleanRetail = RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false, ValuationBasis.PrintedBook, cleanedCondition)), 25);
        long retail = Retail(car);
        long projectedRetail = RoundTo(Math.Min(cleanRetail, Math.Max(SalvageFloor, retail + projectedGain + cleaningGain)), 25);
        long retailProfit = projectedRetail - car.TotalInvested - estReconCost - estInterest;
        long unrepairedProfit = retail - car.TotalInvested - Carry(estimatedRetailDays);
        return new ReconRoiEstimate(estReconCost, leadDays, estInterest, projectedRetail, retailProfit, unrepairedProfit,
            immediateWholesale, wholesaleProfit, retailProfit > Math.Max(wholesaleProfit, unrepairedProfit));
    }

    private double RetailBeforeDefects(Car car, bool useActualMileage, bool includeHiddenState, ValuationBasis basis, int? condition = null)
    {
        int shape = condition ?? car.Condition;
        var (msrp, popularity, maker) = ResolveModelMetrics(car);
        int dayIndex = _dayIndexProvider();
        double age = _calendar.FractionalAgeYears(dayIndex, car.Year);
        double earlyDep = Math.Pow(1 - Balance.AnnualDepreciation, Math.Min(age, 10.0));
        double lateDep = Math.Pow(0.95, Math.Max(0.0, age - 10.0));
        double value = msrp * (car.IsFactoryNew ? 1.0 : Balance.FirstYearFactor) * earlyDep * lateDep;

        // Mileage bands against expected miles for fractional age.
        double expectedMiles = Balance.MilesPerYear * Math.Max(0.5, age);
        double apparentMiles = useActualMileage ? car.ActualMileage : car.DisplayedMileage;
        if (!useActualMileage && car.HasFiveDigitOdometer)
        {
            // Sharp buyers notice worn pedals/paint on a "low-mile" old 5-digit car and suspect rollover (TMU).
            // Each cue ramps in smoothly (age over the sixth year, miles below 45k, wear below condition 60) so the
            // book never jumps overnight when a car crosses a threshold.
            double wearCue = Math.Clamp((60 - shape) / 28.0, 0, 0.85);
            double suspicion = includeHiddenState
                ? (car.ActualMileage >= 100_000 ? wearCue : 0)
                : Math.Clamp(age - 5.0, 0, 1) * Math.Clamp((45_000 - car.DisplayedMileage) / 15_000.0, 0, 1) * wearCue;
            if (suspicion > 0)
            {
                double impliedMiles = includeHiddenState ? car.ActualMileage : Math.Max(100_000 + car.DisplayedMileage, expectedMiles);
                apparentMiles = apparentMiles * (1 - suspicion) + impliedMiles * suspicion;
            }
        }

        double mileageFactor = MileageBandFactor(apparentMiles, expectedMiles);

        // Condition 0-100 maps to 55%-100%; hidden powertrain health is never leaked in the public book.
        double conditionFactor = 0.55 + 0.45 * Math.Clamp(shape, 0, 100) / 100.0;
        double componentFactor = 1.0;
        double bulletproofFactor = 1.0;
        if (!string.IsNullOrEmpty(car.ModelYearSpecId))
        {
            if (includeHiddenState)
            {
                double ptHealth = car.SystemHealth(VehicleSystem.EngineCore, _content) * 0.55
                                  + car.SystemHealth(VehicleSystem.TransmissionDrivetrain, _content) * 0.45;
                componentFactor = Math.Clamp(0.92 + 0.08 * (ptHealth / 75.0), 0.86, 1.07);
            }

            int bulletproofCount = car.Parts.Count(p =>
                (p.QualityTier == PartQualityTier.Upgraded || p.QuirkCured)
                && (includeHiddenState || p.Knowledge is PartKnowledge.Diagnosed or PartKnowledge.Verified));
            bulletproofFactor = Math.Clamp(1.0 + bulletproofCount * 0.025, 1.0, 1.10);
        }

        // Popular models hold value; orphan/defunct brands decay with years defunct.
        double orphanDiscount = OrphanDiscountFor(maker);
        string segmentId = SegmentIdFor(car);
        double collectorFactor = 1.0;
        if (age >= Balance.CollectorMinAgeYears
            && shape >= Balance.CollectorMinCondition
            && msrp >= Balance.CollectorMinMsrp)
        {
            double excessYears = age - Balance.CollectorMinAgeYears;
            collectorFactor = Math.Clamp(1.0 + excessYears * Balance.CollectorAnnualAppreciation, 1.0, Balance.CollectorMaxMultiplier);
        }

        double segmentIndex = 1.0;
        if (_market?.FindSegment(segmentId) is { } segState)
        {
            segmentIndex = basis switch
            {
                ValuationBasis.LiveWholesale => segState.WholesaleIndex,
                ValuationBasis.LiveRetail => segState.RetailIndex,
                _ => segState.PublishedBookIndex,
            };
        }

        // Import taxes move imports' prices whoever buys them.
        double importFactor = maker is not null && !string.Equals(maker.NationId, "usa", StringComparison.OrdinalIgnoreCase) && _market is not null
            ? 1.0 + (_market.ImportTariffIndex - 1.0) * Balance.ImportTariffPriceWeight
            : 1.0;

        double demandFactor = (0.9 + 0.2 * popularity) * (1.0 - orphanDiscount) * collectorFactor * segmentIndex * importFactor;
        double titleBrandFactor = string.Equals(car.TitleBrand, "Salvage", StringComparison.OrdinalIgnoreCase) ? 0.78 : 1.0;

        return Math.Max(SalvageFloor, value * mileageFactor * conditionFactor * componentFactor * bulletproofFactor * demandFactor * titleBrandFactor);
    }

    private static double MileageBandFactor(double miles, double expectedMiles)
    {
        double ratio = miles / Math.Max(5_000.0, expectedMiles);
        double delta = (miles - expectedMiles) / 100_000.0;
        double baseCurve = 1.0 - delta * 0.35;
        if (miles < 35_000 && ratio < 0.85)
        {
            baseCurve += 0.05;
        }
        else if (miles > 110_000)
        {
            baseCurve -= (miles - 110_000) / 150_000.0 * 0.08;
        }

        return Math.Clamp(baseCurve, 0.50, 1.15);
    }

    private (int Msrp, double Popularity, Manufacturer? Maker) ResolveModelMetrics(Car car)
    {
        if (_catalog is not null)
        {
            if (!string.IsNullOrEmpty(car.ModelYearSpecId) && _catalog.FindSpec(car.ModelYearSpecId) is { } spec)
            {
                var cModel = _catalog.FindModel(spec.ModelId);
                var maker = _catalog.FindManufacturer(spec.ManufacturerId);
                return (spec.Msrp, cModel?.Popularity ?? 0.5, maker);
            }

            if (_catalog.FindModel(car.ModelId) is { } catalogModel)
            {
                var yearSpec = _catalog.FindSpec(catalogModel.Id, car.Year);
                var maker = _catalog.FindManufacturer(catalogModel.ManufacturerId);
                return (yearSpec?.Msrp ?? 7800, catalogModel.Popularity, maker);
            }
        }

        var model = _content.CarModels.Get(car.ModelId);
        return (model.Msrp, model.Popularity, null);
    }

    private int RepairCost(string defectId) =>
        _content.Defects.TryGet(defectId, out var def) ? def.RepairCost : 0;

    public static long RoundTo(double value, int step) => Math.Max(step, (long)Math.Round(value / step) * step);

    /// <summary>A sticker that looks like a sticker: guide x (1 + markup), ending in 95.</summary>
    public static long StickerFor(long guide, double markup)
    {
        long target = (long)Math.Round(guide * (1 + markup) / 100.0) * 100;
        return markup < -0.5 ? Math.Max(1, target - 5) : Math.Max(195, target - 5);
    }
}
