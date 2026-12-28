using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Parts;

namespace DealershipTycoon.Sim.Vehicles;

public enum ReconPreset
{
    QuickFlip = 0,
    StandardRetail = 1,
    QualityBulletproof = 2,
    ShadyBandAid = 3,
}

public enum ReconPolicyBand
{
    Budget = 0,
    Retail = 1,
    Premium = 2,
}

public sealed class ReconPolicyRule
{
    public ReconPolicyRule(
        ReconPolicyBand band,
        ReconPreset preset = ReconPreset.StandardRetail,
        bool enableAutoCutoff = false,
        double autoCutoffMaxPctOfRetail = 0.35)
    {
        Band = band;
        Preset = preset;
        EnableAutoCutoff = enableAutoCutoff;
        AutoCutoffMaxPctOfRetail = Math.Clamp(autoCutoffMaxPctOfRetail, 0.05, 1.0);
    }

    public ReconPolicyBand Band { get; }
    public ReconPreset Preset { get; internal set; }
    public bool EnableAutoCutoff { get; internal set; }
    public double AutoCutoffMaxPctOfRetail { get; internal set; }
    public const long MaxAdvantage = 1_000_000;
    public bool ReviewLowAdvantage { get; internal set; }
    public long MinimumAdvantage { get; internal set; }

    internal bool NeedsReview(long advantage) => ReviewLowAdvantage && advantage < MinimumAdvantage;
}

/// <summary>Store/price-band default reconditioning policies persisted per career.</summary>
public sealed class ReconPolicies
{
    private readonly List<ReconPolicyRule> _rules =
    [
        new(ReconPolicyBand.Budget, ReconPreset.StandardRetail, false, 0.35),
        new(ReconPolicyBand.Retail, ReconPreset.StandardRetail, false, 0.35),
        new(ReconPolicyBand.Premium, ReconPreset.QualityBulletproof, false, 0.35),
    ];

    public IReadOnlyList<ReconPolicyRule> Rules => _rules;

    public ReconPolicyRule ForBand(ReconPolicyBand band) => _rules[(int)band];

    public ReconPolicyRule ForRetail(long retailValue) => retailValue switch
    {
        < 4_000 => ForBand(ReconPolicyBand.Budget),
        <= 10_000 => ForBand(ReconPolicyBand.Retail),
        _ => ForBand(ReconPolicyBand.Premium),
    };
}

public sealed class ReconPlanItem
{
    public ReconPlanItem(
        PartId partId,
        RepairTier tier,
        long estimatedCost,
        double laborHours,
        long projectedRetailGain,
        bool isMisdiagnosis = false,
        PartId? actualRootPartId = null,
        bool completed = false,
        bool manuallyEdited = false)
    {
        PartId = partId;
        Tier = tier;
        EstimatedCost = estimatedCost;
        LaborHours = laborHours;
        ProjectedRetailGain = projectedRetailGain;
        IsMisdiagnosis = isMisdiagnosis;
        ActualRootPartId = actualRootPartId;
        Completed = completed;
        ManuallyEdited = manuallyEdited;
    }

    public PartId PartId { get; }
    public RepairTier Tier { get; internal set; }
    public long EstimatedCost { get; internal set; }
    public double LaborHours { get; internal set; }
    public long ProjectedRetailGain { get; internal set; }
    public bool IsMisdiagnosis { get; internal set; }
    public PartId? ActualRootPartId { get; internal set; }
    public bool Completed { get; internal set; }
    public bool ManuallyEdited { get; internal set; }

    /// <summary>
    /// Cost basis of a Parts Room kit this item used to skip its order wait (0 if none). The kit was paid for when
    /// it was stocked, so the repair bills only the rest, and the kit's cost moves into the car's recon spend.
    /// </summary>
    public long StockKitCredit { get; internal set; }
}

/// <summary>Per-car reconditioning plan produced after shop diagnosis, editable via commands before execution.</summary>
public sealed class ReconPlan
{
    private readonly List<ReconPlanItem> _items = [];

    public IReadOnlyList<ReconPlanItem> Items => _items;
    internal List<ReconPlanItem> MutableItems => _items;

    public bool DeepTeardown { get; internal set; }
    public bool AwaitingApproval { get; internal set; }
    public long EstimatedTotalCost { get; internal set; }
    public long ProjectedRetailGain { get; internal set; }
    public int DiagnosedCount { get; internal set; }
    public int MisdiagnosedCount { get; internal set; }

    internal void RecalculateTotals(
        ContentDatabase content,
        WorldCatalog catalog,
        Car car,
        PartsMarketState? partsMarket = null,
        IReadOnlySet<string>? bayToolTags = null)
    {
        long cost = 0;
        long gain = 0;
        foreach (var item in _items)
        {
            if (item.Tier == RepairTier.Skip)
            {
                item.EstimatedCost = 0;
                item.LaborHours = 0;
                item.ProjectedRetailGain = 0;
                continue;
            }

            var (c, hrs, rg) = DiagnosticEngine.EstimateItem(content, catalog, car, item.PartId, item.Tier, partsMarket, bayToolTags);
            item.EstimatedCost = c;
            item.LaborHours = hrs;
            item.ProjectedRetailGain = rg;
            cost += c;
            gain += rg;
        }

        EstimatedTotalCost = cost;
        ProjectedRetailGain = gain;
    }
}
