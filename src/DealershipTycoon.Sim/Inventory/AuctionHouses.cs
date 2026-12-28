using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Inventory;

public sealed record AuctionHouseProfile(
    AuctionHouseKind Kind,
    string Name,
    string ShortName,
    string Tagline,
    string UnlockId,
    bool HasGrade,
    bool AllowsArbitration,
    bool AllowsInspection,
    double BuyerFeeMultiplier,
    double InspectionCostMultiplier,
    double OpeningShare,
    double RivalBidMultiplier,
    double RivalBidSpread,
    double AnnouncedDefectChance,
    double PreviewInspectorSkill,
    IReadOnlyList<string> SpecialistRivals);

public sealed record AuctionHouseStatus(
    AuctionHouseKind Kind,
    bool Unlocked,
    string Summary,
    IReadOnlyList<string> ProgressLines);

/// <summary>Catalog of auction houses and their rules. Profiles are read-only definitions; state lives on Simulation/SimState.</summary>
public static class AuctionHouses
{
    public static readonly IReadOnlyList<AuctionHouseKind> All =
    [
        AuctionHouseKind.Local,
        AuctionHouseKind.ScrapYard,
        AuctionHouseKind.Repo,
        AuctionHouseKind.Salvage,
    ];

    private static readonly AuctionHouseProfile LocalProfile = new(
        AuctionHouseKind.Local,
        "Local dealer auction",
        "Local",
        "Mixed local trade-ins with grades, optional inspections, and 3-day arbitration.",
        string.Empty,
        HasGrade: true,
        AllowsArbitration: true,
        AllowsInspection: true,
        BuyerFeeMultiplier: 1.0,
        InspectionCostMultiplier: 1.0,
        OpeningShare: 0,
        RivalBidMultiplier: 1.0,
        RivalBidSpread: 0,
        AnnouncedDefectChance: 0.50,
        PreviewInspectorSkill: 0.30,
        SpecialistRivals: []);

    private static readonly AuctionHouseProfile ScrapYardProfile = new(
        AuctionHouseKind.ScrapYard,
        "Scrap yard",
        "Scrap yard",
        "Worn-out, high-mileage, and non-running cars. Cheap with low fees, sold ungraded and as-is.",
        Unlocks.ScrapYardAuction,
        HasGrade: false,
        AllowsArbitration: false,
        AllowsInspection: false,
        BuyerFeeMultiplier: 0.50,
        InspectionCostMultiplier: 0.0,
        OpeningShare: 0.42,
        RivalBidMultiplier: 0.78,
        RivalBidSpread: 0.20,
        AnnouncedDefectChance: 0.15,
        PreviewInspectorSkill: 0.10,
        SpecialistRivals:
        [
            "Rusty's Pull-A-Part",
            "Creekside Scrap & Metal",
            "B&J Auto Wreckers",
            "Iron Mill Salvage",
            "Miller's Pick-N-Pull",
            "Southside Crusher & Parts",
        ]);

    private static readonly AuctionHouseProfile RepoProfile = new(
        AuctionHouseKind.Repo,
        "Repo auction",
        "Repo",
        "Bank and finance-company repossessions. Lower bids and fees, often neglected with hidden surprises.",
        Unlocks.RepoAuction,
        HasGrade: true,
        AllowsArbitration: true,
        AllowsInspection: true,
        BuyerFeeMultiplier: 0.85,
        InspectionCostMultiplier: 1.0,
        OpeningShare: 0.55,
        RivalBidMultiplier: 0.88,
        RivalBidSpread: 0.16,
        AnnouncedDefectChance: 0.25,
        PreviewInspectorSkill: 0.20,
        SpecialistRivals:
        [
            "Metro Bank Remarketing",
            "Cornerstone Credit Recovery",
            "Tri-County Lenders Group",
            "Midwest Auto Finance",
            "Harbor Capital Remarketing",
        ]);

    private static readonly AuctionHouseProfile SalvageProfile = new(
        AuctionHouseKind.Salvage,
        "Salvage auction",
        "Salvage",
        "Insurance write-offs, flood cars, and theft recoveries. Salvage titles, no arbitration, big rebuilder swing.",
        Unlocks.SalvageAuction,
        HasGrade: true,
        AllowsArbitration: false,
        AllowsInspection: true,
        BuyerFeeMultiplier: 1.15,
        InspectionCostMultiplier: 1.25,
        OpeningShare: 0.45,
        RivalBidMultiplier: 0.82,
        RivalBidSpread: 0.24,
        AnnouncedDefectChance: 0.60,
        PreviewInspectorSkill: 0.35,
        SpecialistRivals:
        [
            "Valley Rebuilders",
            "Twin Oaks Body & Frame",
            "Keystone Collision & Rebuild",
            "Redline Auto Restoration",
            "Oakridge Export & Salvage",
            "Summit Frame Works",
        ]);

    public static AuctionHouseProfile Profile(AuctionHouseKind kind) => kind switch
    {
        AuctionHouseKind.ScrapYard => ScrapYardProfile,
        AuctionHouseKind.Repo => RepoProfile,
        AuctionHouseKind.Salvage => SalvageProfile,
        _ => LocalProfile,
    };
}
