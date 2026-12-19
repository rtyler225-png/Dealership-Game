using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Parts;

public sealed record KitActivity(int Day, string Category, int Requests, int Shortages, int Installed, int LongestWait);

public readonly record struct KitUsage(int Requests, int Shortages, int Installed, int PeakRequests, int LongestWait);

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
    private readonly List<KitActivity> _activity = [];
    internal IReadOnlyList<KitActivity> Activity => _activity;

    internal void PruneActivity(int today) => _activity.RemoveAll(a => a.Day <= today - 7);

    internal void RestoreActivity(IEnumerable<KitActivity> rows, int today)
    {
        _activity.Clear();
        _activity.AddRange(rows.Where(a => a.Day > today - 7 && a.Day <= today && _categories.ContainsKey(a.Category)));
    }

    // Requests happen when the mechanic checks the shelf. Installation may be days later.
    internal void RecordRequest(int day, string category, int wait) =>
        Record(day, category, 1, wait > 0 ? 1 : 0, 0, wait);

    internal void RecordInstallation(int day, PartId part) =>
        Record(day, PartCategoryCatalog.CategoryOf(part), 0, 0, 1, 0);

    private void Record(int day, string category, int requests, int shortages, int installed, int wait)
    {
        int index = _activity.FindLastIndex(a => a.Day == day && a.Category == category);
        if (index < 0) _activity.Add(new(day, category, requests, shortages, installed, wait));
        else
        {
            var old = _activity[index];
            _activity[index] = new(day, category, old.Requests + requests, old.Shortages + shortages,
                old.Installed + installed, Math.Max(old.LongestWait, wait));
        }
    }

    public KitUsage RecentUsage(string category, int today)
    {
        int requests = 0, shortages = 0, installed = 0, peak = 0, wait = 0;
        foreach (var row in _activity)
        {
            if (row.Category != category || row.Day <= today - 7 || row.Day > today) continue;
            requests += row.Requests;
            shortages += row.Shortages;
            installed += row.Installed;
            peak = Math.Max(peak, row.Requests);
            wait = Math.Max(wait, row.LongestWait);
        }
        return new(requests, shortages, installed, peak, wait);
    }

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
    public static int ReservedKits(Simulation sim, string? category = null) => sim.Cars.Values.Sum(car =>
        car.ActiveReconPlan?.Items.Count(item => !item.Completed && item.StockKitCredit > 0
            && (category is null || PartCategoryCatalog.CategoryOf(item.PartId) == category)) ?? 0);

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
