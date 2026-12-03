using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim.Inventory;

/// <summary>
/// The in-game price guide ("the book"). Values a car by model/year spec, mileage and condition, minus the
/// cost of fixing the defects the store knows about. Everyone uses it: the player's pricing tools, the
/// auction's other bidders and customers judging a sticker price.
/// </summary>
public sealed class MarketGuide
{
    private readonly ContentDatabase _content;
    private readonly int _year;
    private readonly WorldCatalog? _catalog;

    public MarketGuide(ContentDatabase content, int currentYear, WorldCatalog? catalog = null)
    {
        _content = content;
        _year = currentYear;
        _catalog = catalog;
    }

    private MarketBalanceDef Balance => _content.Balance.Market;

    /// <summary>Retail value of the car as the store knows it (known defects only), rounded to $25.</summary>
    public long Retail(Car car) => RoundTo(RetailBeforeDefects(car) - KnownRepairCost(car) * 1.2, 25);

    /// <summary>What it's really worth if every defect were known. Only the sim's own judges use this.</summary>
    public long TrueRetail(Car car) =>
        RoundTo(RetailBeforeDefects(car) - car.Defects.Sum(d => RepairCost(d.DefectId)) * 1.2, 25);

    /// <summary>What a wholesaler pays today. They inspect, so they price in half of the unknown defects too.</summary>
    public long Wholesale(Car car)
    {
        double unknown = car.Defects.Where(d => !d.Known).Sum(d => RepairCost(d.DefectId)) * 0.5;
        return RoundTo(Retail(car) * Balance.WholesaleRate - unknown, 25);
    }

    /// <summary>Wholesale value as announced at auction: condition grade and announced defects only.</summary>
    public long AuctionWholesale(Car car) => RoundTo(Retail(car) * Balance.WholesaleRate, 25);

    public long KnownRepairCost(Car car) => car.KnownDefects.Sum(d => (long)RepairCost(d.DefectId));

    private double RetailBeforeDefects(Car car)
    {
        var (msrp, popularity, isOrphan) = ResolveModelMetrics(car);
        int age = Math.Max(0, _year - car.Year);
        double value = msrp * Balance.FirstYearFactor * Math.Pow(1 - Balance.AnnualDepreciation, age);

        // Mileage against the expected miles for its age.
        double expectedMiles = Balance.MilesPerYear * Math.Max(0.5, age);
        double mileageFactor = Math.Clamp(1 - (car.Mileage - expectedMiles) / 100_000.0 * 0.35, 0.55, 1.15);

        // Condition 0-100 maps to 55%-100%.
        double conditionFactor = 0.55 + 0.45 * Math.Clamp(car.Condition, 0, 100) / 100.0;

        // Popular models hold value; orphan/defunct brands trade at a parts-scarcity discount.
        double demandFactor = (0.9 + 0.2 * popularity) * (isOrphan ? 0.84 : 1.0);

        return Math.Max(300, value * mileageFactor * conditionFactor * demandFactor);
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
                var yearSpec = _catalog.ModelYearSpecs.FirstOrDefault(s => s.ModelId == catalogModel.Id && s.Year == car.Year);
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
