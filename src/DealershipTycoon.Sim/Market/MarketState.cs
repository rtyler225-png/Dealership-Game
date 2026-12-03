using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim.Market;

public enum MarketPriceTier
{
    Economy,
    Mainstream,
    Upscale,
}

public enum MarketOriginGroup
{
    Domestic,
    Import,
}

/// <summary>Monthly and live demand indexes for one body/price/origin market segment.</summary>
public sealed class SegmentMarketState
{
    private readonly List<double> _monthlyBookHistory = [];

    public SegmentMarketState(string segmentId)
    {
        SegmentId = segmentId;
    }

    public string SegmentId { get; }

    /// <summary>Live wholesale market multiplier; moves daily from macro + seasonal + random walk.</summary>
    public double WholesaleIndex { get; internal set; } = 1.0;

    /// <summary>Live customer willingness-to-pay multiplier; lags wholesale monthly.</summary>
    public double RetailIndex { get; internal set; } = 1.0;

    /// <summary>Printed monthly book value multiplier snapshotted at month start.</summary>
    public double PublishedBookIndex { get; internal set; } = 1.0;

    /// <summary>Prior month's printed book index for MoM delta display.</summary>
    public double PreviousBookIndex { get; internal set; } = 1.0;

    public double NoiseState { get; internal set; }

    public string DriverSummary { get; internal set; } = "Balanced demand";

    public IReadOnlyList<double> MonthlyBookHistory => _monthlyBookHistory;

    internal List<double> MutableMonthlyBookHistory => _monthlyBookHistory;
}

public sealed record MarketNewsItem(int DayIndex, int Year, int Month, string Headline, string Summary, string Category);

/// <summary>
/// Macro-economic conditions, 18 segment demand indexes, monthly printed book snapshots, and historical news ticker.
/// </summary>
public sealed class MarketState
{
    public const int MaxNewsItems = 16;
    public const int MaxHistoryMonths = 12;

    private readonly Dictionary<string, SegmentMarketState> _segments = new(StringComparer.Ordinal);
    private readonly List<MarketNewsItem> _news = [];

    public MarketState(ulong careerSeed)
    {
        // Independent deterministic stream so market walks never perturb car/customer/auction RNG.
        MarketRandom = new SimRandom(careerSeed ^ 0x5A17_9C3D_1234_5678UL);
    }

    internal MarketState(SimRandom marketRandom)
    {
        MarketRandom = marketRandom;
    }

    internal SimRandom MarketRandom { get; }

    public double PrimeRate { get; internal set; } = 0.105;

    public double GasPriceIndex { get; internal set; } = 1.0;

    public double ConsumerConfidence { get; internal set; } = 1.0;

    public double ImportTariffIndex { get; internal set; } = 1.0;

    public IReadOnlyDictionary<string, SegmentMarketState> Segments => _segments;

    internal Dictionary<string, SegmentMarketState> MutableSegments => _segments;

    public IReadOnlyList<MarketNewsItem> News => _news;

    internal List<MarketNewsItem> MutableNews => _news;

    public SegmentMarketState? FindSegment(string segmentId) =>
        string.IsNullOrEmpty(segmentId) ? null : _segments.GetValueOrDefault(segmentId);

    /// <summary>Maps original model spec attributes to a fixed market segment ID (never changes as a car depreciates).</summary>
    public static string ClassifySegmentId(ContentDatabase content, string bodyType, int msrp, string nationId)
    {
        string origin = string.Equals(nationId, "usa", StringComparison.OrdinalIgnoreCase) || string.Equals(nationId, "domestic", StringComparison.OrdinalIgnoreCase)
            ? "domestic"
            : "import";
        string tier = msrp switch
        {
            < 6500 => "economy",
            <= 11_500 => "mainstream",
            _ => "upscale",
        };
        string normalizedBody = bodyType switch
        {
            "pickup" => "pickup",
            "hatchback" => "hatchback",
            _ => "sedan",
        };

        string candidate = $"{normalizedBody}_{tier}_{origin}";
        return content.Segments.Contains(candidate) ? candidate : content.Segments[0].Id;
    }

    public static string ClassifySegmentId(ContentDatabase content, WorldCatalog? catalog, string modelId, int year, string modelYearSpecId)
    {
        if (catalog is not null)
        {
            var spec = !string.IsNullOrEmpty(modelYearSpecId)
                ? catalog.FindSpec(modelYearSpecId)
                : catalog.FindSpec(modelId, year);
            if (spec is not null
                && catalog.FindModel(spec.ModelId) is { } model
                && catalog.FindManufacturer(spec.ManufacturerId) is { } maker)
            {
                return !string.IsNullOrEmpty(spec.MarketSegmentId)
                    ? spec.MarketSegmentId
                    : ClassifySegmentId(content, model.BodyType, spec.Msrp, maker.NationId);
            }
        }

        if (content.CarModels.TryGet(modelId, out var legacyModel))
        {
            string nation = content.Brands.TryGet(legacyModel.BrandId, out var b)
                ? b.Origin.Equals("domestic", StringComparison.OrdinalIgnoreCase) ? "usa" : "import"
                : "usa";
            return ClassifySegmentId(content, legacyModel.BodyType, legacyModel.Msrp, nation);
        }

        return content.Segments[0].Id;
    }
}
