using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Parts;

/// <summary>Live regional parts category pricing, order lead times, and active supply shocks.</summary>
public sealed class PartCategoryState
{
    public PartCategoryState(string categoryId)
    {
        CategoryId = categoryId;
    }

    public string CategoryId { get; }

    public double PriceIndex { get; internal set; } = 1.0;

    public int LeadDays { get; internal set; }

    public double NoiseState { get; internal set; }

    public string? ActiveShockHeadline { get; internal set; }

    public int ShockEndsDay { get; internal set; }
}

/// <summary>Regional replacement-parts market and optional in-house parts room inventory.</summary>
public sealed class PartsMarketState
{
    public const int SlotsPerShelf = 10;

    private readonly Dictionary<string, PartCategoryState> _categories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _stockUnits = new(StringComparer.Ordinal);

    public PartsMarketState(ulong careerSeed)
    {
        PartsRandom = new SimRandom(careerSeed ^ 0x70A4_7519_ABCD_1234UL);
    }

    internal PartsMarketState(SimRandom partsRandom)
    {
        PartsRandom = partsRandom;
    }

    internal SimRandom PartsRandom { get; }

    public IReadOnlyDictionary<string, PartCategoryState> Categories => _categories;

    internal Dictionary<string, PartCategoryState> MutableCategories => _categories;

    public IReadOnlyDictionary<string, int> StockUnits => _stockUnits;

    internal Dictionary<string, int> MutableStockUnits => _stockUnits;

    public int TotalStockUnits => _stockUnits.Values.Sum();

    // A pulled kit keeps its shelf space until installed so a canceled job can return it.
    public static int ReservedKits(Simulation sim) => sim.Cars.Values.Sum(car =>
        car.ActiveReconPlan?.Items.Count(item => !item.Completed && item.StockKitCredit > 0) ?? 0);

    internal void ReturnUnusedKits(ReconPlan? plan)
    {
        if (plan is null) return;
        foreach (var item in plan.Items)
        {
            if (item.Completed || item.StockKitCredit <= 0) continue;
            string category = PartCategoryCatalog.CategoryOf(item.PartId);
            _stockUnits[category] = StockCount(category) + 1;
            item.StockKitCredit = 0;
        }
    }

    public PartCategoryState? FindCategory(string categoryId) =>
        string.IsNullOrEmpty(categoryId) ? null : _categories.GetValueOrDefault(categoryId);

    public double PriceMultiplierFor(PartId partId) =>
        _categories.TryGetValue(PartCategoryCatalog.CategoryOf(partId), out var state) ? state.PriceIndex : 1.0;

    public int StockCount(string categoryId) => _stockUnits.GetValueOrDefault(categoryId);

    public static int PartsCapacity(Simulation sim)
    {
        int shelves = 0;
        for (int level = 0; level < sim.World.Floors.Count; level++)
        {
            var rooms = sim.RoomsOn(level);
            foreach (var obj in sim.World.Floors[level].Objects)
            {
                if (rooms.RoomAt(new TileCoord(obj.Footprint.X, obj.Footprint.Y))?.TypeId != "parts_room")
                {
                    continue;
                }

                if (sim.Content.Objects.TryGet(obj.DefId, out var def) && def.Tags.Contains("parts_shelf"))
                {
                    shelves++;
                }
            }
        }

        return shelves * SlotsPerShelf;
    }
}
