using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Inventory;

/// <summary>
/// The in-game price guide ("the book"). Values a car by model/year spec, mileage bands (including 5-digit
/// odometer rollover), component health, upgraded/bulletproof premiums, orphan brand discount, and known faults.
/// </summary>
public sealed class MarketGuide
{
    public const long SalvageFloor = 300;
    public const double DefaultOrphanDiscount = 0.16;
    private readonly ContentDatabase _content;
    private readonly Func<int> _yearProvider;
    private readonly WorldCatalog? _catalog;

    public MarketGuide(ContentDatabase content, int currentYear, WorldCatalog? catalog = null)
        : this(content, () => currentYear, catalog)
    {
    }

    public MarketGuide(ContentDatabase content, Func<int> yearProvider, WorldCatalog? catalog = null)
    {
        _content = content;
        _yearProvider = yearProvider;
        _catalog = catalog;
    }

    private MarketBalanceDef Balance => _content.Balance.Market;

    /// <summary>Retail value of the car as the store and buyers see it (displayed mileage + known faults, no hidden health), rounded to $25.</summary>
    public long Retail(Car car) =>
        RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: false, includeHiddenState: false) - KnownRepairCost(car) * 1.2), 25);

    /// <summary>What it's really worth if actual mileage, hidden health, and every defect were known. Only judges/true checks use this.</summary>
    public long TrueRetail(Car car) =>
        RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: true, includeHiddenState: true) - TrueRepairCost(car) * 1.2), 25);

    /// <summary>What a wholesaler pays today. Appraisers check real mileage/wear and price in half of unknown defects.</summary>
    public long Wholesale(Car car)
    {
        long actualBook = RoundTo(Math.Max(SalvageFloor, RetailBeforeDefects(car, useActualMileage: true, includeHiddenState: false) - KnownRepairCost(car) * 1.2), 25);
        double unknown = Math.Max(0, TrueRepairCost(car) - KnownRepairCost(car)) * 0.5;
        return RoundTo(Math.Max(SalvageFloor, actualBook * Balance.WholesaleRate - unknown), 25);
    }

    /// <summary>Wholesale value as announced at auction: condition grade, visible mileage cues, and announced defects.</summary>
    public long AuctionWholesale(Car car) => RoundTo(Math.Max(SalvageFloor, Retail(car) * Balance.WholesaleRate), 25);

    public long KnownRepairCost(Car car)
    {
        long bridgeKnown = car.KnownDefects.Sum(d => (long)RepairCost(d.DefectId));
        var covered = car.KnownDefects.Select(d => d.DefectId).ToHashSet(StringComparer.Ordinal);
        long extraParts = 0;
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var part = car.Parts[i];
            if (part.FaultState is not (PartFaultState.Failing or PartFaultState.Failed))
            {
                continue;
            }

            if (part.Knowledge is not (PartKnowledge.Diagnosed or PartKnowledge.Verified))
            {
                continue;
            }

            var def = _content.VehicleParts[i];
            if (def.LegacyDefectId is not null && covered.Contains(def.LegacyDefectId))
            {
                continue;
            }

            extraParts += def.BasePartsCost + (long)Math.Round(def.BaseLaborHours * 25.0);
        }

        return bridgeKnown + extraParts;
    }

    private long TrueRepairCost(Car car) => car.Defects.Sum(d => (long)RepairCost(d.DefectId));

    private double RetailBeforeDefects(Car car, bool useActualMileage, bool includeHiddenState)
    {
        var (msrp, popularity, isOrphan) = ResolveModelMetrics(car);
        int age = Math.Max(0, _yearProvider() - car.Year);
        double value = msrp * Balance.FirstYearFactor * Math.Pow(1 - Balance.AnnualDepreciation, age);

        // Mileage bands against expected miles for age.
        double expectedMiles = Balance.MilesPerYear * Math.Max(0.5, age);
        double apparentMiles = useActualMileage ? car.ActualMileage : car.DisplayedMileage;
        if (!useActualMileage && car.HasFiveDigitOdometer && (includeHiddenState ? car.ActualMileage >= 100_000 : age >= 6 && car.DisplayedMileage < 45_000) && car.Condition < 60)
        {
            // Sharp buyers notice worn pedals/paint on a "low-mile" old 5-digit car and suspect rollover (TMU).
            double suspicion = Math.Clamp((60 - car.Condition) / 28.0, 0.15, 0.85);
            double impliedMiles = includeHiddenState ? car.ActualMileage : Math.Max(100_000 + car.DisplayedMileage, expectedMiles);
            apparentMiles = apparentMiles * (1 - suspicion) + impliedMiles * suspicion;
        }

        double mileageFactor = MileageBandFactor(apparentMiles, expectedMiles);

        // Condition 0-100 maps to 55%-100%; hidden powertrain health is never leaked in the public book.
        double conditionFactor = 0.55 + 0.45 * Math.Clamp(car.Condition, 0, 100) / 100.0;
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

        // Popular models hold value; orphan/defunct brands trade at a parts-scarcity discount.
        double demandFactor = (0.9 + 0.2 * popularity) * (isOrphan ? 1.0 - DefaultOrphanDiscount : 1.0);

        return Math.Max(SalvageFloor, value * mileageFactor * conditionFactor * componentFactor * bulletproofFactor * demandFactor);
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

    private (int Msrp, double Popularity, bool IsOrphan) ResolveModelMetrics(Car car)
    {
        if (_catalog is not null)
        {
            if (!string.IsNullOrEmpty(car.ModelYearSpecId) && _catalog.FindSpec(car.ModelYearSpecId) is { } spec)
            {
                var cModel = _catalog.FindModel(spec.ModelId);
                var maker = _catalog.FindManufacturer(spec.ManufacturerId);
                return (spec.Msrp, cModel?.Popularity ?? 0.5, maker?.IsOrphan ?? false);
            }

            if (_catalog.FindModel(car.ModelId) is { } catalogModel)
            {
                var yearSpec = _catalog.FindSpec(catalogModel.Id, car.Year);
                var maker = _catalog.FindManufacturer(catalogModel.ManufacturerId);
                return (yearSpec?.Msrp ?? 7800, catalogModel.Popularity, maker?.IsOrphan ?? false);
            }
        }

        var model = _content.CarModels.Get(car.ModelId);
        return (model.Msrp, model.Popularity, false);
    }

    private int RepairCost(string defectId) =>
        _content.Defects.TryGet(defectId, out var def) ? def.RepairCost : 0;

    public static long RoundTo(double value, int step) => Math.Max(step, (long)Math.Round(value / step) * step);

    /// <summary>A sticker that looks like a sticker: guide x (1 + markup), ending in 95.</summary>
    public static long StickerFor(long guide, double markup)
    {
        long target = (long)Math.Round(guide * (1 + markup) / 100.0) * 100;
        return Math.Max(195, target - 5);
    }
}
