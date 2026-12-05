using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim.Market;

/// <summary>Monthly and live demand indexes for one buyer demographic.</summary>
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
/// Macro-economic conditions, a demand index for each buyer demographic, monthly printed book snapshots, and historical news ticker.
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
}
