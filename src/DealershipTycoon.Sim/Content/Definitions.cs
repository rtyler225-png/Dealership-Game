using System.Globalization;
using System.Text.Json.Serialization;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Content;

// Content definitions: the shapes of the JSON files in game/data. They are read-only after loading.
// Properties marked `required` must be present in the file; unknown properties are an error, so typos
// in data files are caught on load. See docs/content.md for each file's format.

/// <summary>Anything with a unique id in a content file.</summary>
public interface IContentDef
{
    string Id { get; }
}

// ---------------------------------------------------------------- floors.json

public enum FloorLayer
{
    /// <summary>Natural ground the map starts with (grass, dirt). Ground floor only.</summary>
    Terrain,

    /// <summary>Outdoor surfaces you can pave (gravel, asphalt, concrete) and the public road.</summary>
    Paving,

    /// <summary>Floors that go inside a building (tile, carpet, linoleum).</summary>
    Interior,
}

public sealed record FloorTypeDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required FloorLayer Layer { get; init; }

    /// <summary>Price to paint one tile.</summary>
    public required int Cost { get; init; }

    /// <summary>False for tiles the player can never build on, such as the public road.</summary>
    public bool Buildable { get; init; } = true;

    /// <summary>Flat color for placeholder art, as #RRGGBB. The sim ignores it.</summary>
    public required string PlaceholderColor { get; init; }
}

// ---------------------------------------------------------------- objects.json

public enum PlacementArea
{
    Indoor,
    Outdoor,
    Any,
}

public sealed record ObjectDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>Build catalog tab, for example "office" or "lot".</summary>
    public required string Category { get; init; }

    /// <summary>Footprint in tiles before rotation.</summary>
    public required int Width { get; init; }

    public required int Height { get; init; }
    public required int Cost { get; init; }
    public required PlacementArea Placement { get; init; }

    /// <summary>What the object counts as for room recognition and for people's needs (for example "desk", "toilet").</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    public required string PlaceholderColor { get; init; }

    /// <summary>One or two sentences for the build menu: what it's for. The sim ignores it.</summary>
    public string Description { get; init; } = "";
}

// ---------------------------------------------------------------- rooms.json

public sealed record RoomRequirement
{
    /// <summary>An object tag; any object with this tag counts.</summary>
    public required string Tag { get; init; }

    public int Count { get; init; } = 1;
}

public sealed record RoomDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>When a room's contents match several room types, the highest priority wins.</summary>
    public int Priority { get; init; }

    public required IReadOnlyList<RoomRequirement> Requires { get; init; }

    /// <summary>What the room does, for the build menu. The sim ignores it.</summary>
    public string Description { get; init; } = "";
}

// ---------------------------------------------------------------- cars.json

public sealed record BodyTypeDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
}

public sealed record BrandDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>Market segment, for example "domestic" or "import". Flavor for now.</summary>
    public required string Origin { get; init; }
}

public sealed record PaintColorDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>Tint applied to the car sprite's color mask, as #RRGGBB.</summary>
    public required string Hex { get; init; }

    /// <summary>Relative chance a car comes in this color (0 to 1).</summary>
    public required double Popularity { get; init; }
}

public sealed record CarModelDef : IContentDef
{
    public required string Id { get; init; }
    public required string BrandId { get; init; }
    public required string Name { get; init; }
    public required string BodyType { get; init; }

    /// <summary>First and last model years this car was built.</summary>
    public required int FirstYear { get; init; }

    public required int LastYear { get; init; }

    /// <summary>Price new, in dollars of the model year.</summary>
    public required int Msrp { get; init; }

    /// <summary>Body size in meters, for drawing and for fitting stalls.</summary>
    public required double LengthM { get; init; }

    public required double WidthM { get; init; }

    /// <summary>0 to 1. Lower means more hidden defects.</summary>
    public required double Reliability { get; init; }

    /// <summary>0 to 1. How much buyers want this model.</summary>
    public required double Popularity { get; init; }
}

public sealed record CarsFile
{
    public required IReadOnlyList<BodyTypeDef> BodyTypes { get; init; }
    public required IReadOnlyList<BrandDef> Brands { get; init; }
    public required IReadOnlyList<PaintColorDef> PaintColors { get; init; }
    public required IReadOnlyList<CarModelDef> Models { get; init; }
}

// ---------------------------------------------------------------- traits.json, roles.json

public sealed record TraitDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }

    /// <summary>Roles that can roll this trait (empty = any role).</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>Stat modifiers keyed by <see cref="TraitModifiers"/> names, for example { "closeChance": 0.15 }.</summary>
    public IReadOnlyDictionary<string, double> Modifiers { get; init; } = new Dictionary<string, double>();
}

/// <summary>The stat names a trait may modify. Data files are checked against this list.</summary>
public static class TraitModifiers
{
    public const string CloseChance = "closeChance";
    public const string ReviewScore = "reviewScore";
    public const string WorkSpeed = "workSpeed";
    public const string CustomerPatience = "customerPatience";
    public const string HagglePower = "hagglePower";
    public const string DiagnosticAccuracy = "diagnosticAccuracy";
    public const string RepairQuality = "repairQuality";
    public const string NeedDrain = "needDrain";
    public const string WageDemand = "wageDemand";
    public const string CarefulHandling = "carefulHandling";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        CloseChance,
        ReviewScore,
        WorkSpeed,
        CustomerPatience,
        HagglePower,
        DiagnosticAccuracy,
        RepairQuality,
        NeedDrain,
        WageDemand,
        CarefulHandling,
    };
}

public sealed record RoleDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }

    /// <summary>Range that hiring candidates' daily wages are drawn from.</summary>
    public required int DailyWageMin { get; init; }

    public required int DailyWageMax { get; init; }
}

// ---------------------------------------------------------------- balance.json

public sealed record TimePacingDef
{
    /// <summary>Real seconds one in-game minute lasts at 1x speed.</summary>
    public required double RealSecondsPerGameMinute { get; init; }

    /// <summary>Extra speed-up while the store is closed.</summary>
    public required double ClosedHoursSpeedMultiplier { get; init; }

    /// <summary>Most ticks run in one frame before dropping time to protect the frame rate.</summary>
    public required int MaxTicksPerFrame { get; init; }

    /// <summary>Compressed calendar days per game month (recommended default: 8).</summary>
    public int DaysPerMonth { get; init; } = 8;
}

public sealed record BuildingBalanceDef
{
    /// <summary>Share of the build cost refunded on demolish.</summary>
    public required double DemolishRefundRate { get; init; }

    /// <summary>Cost of one 1-meter wall section.</summary>
    public required int WallCost { get; init; }

    /// <summary>Cost of a door or window fitted into a wall section.</summary>
    public required int DoorCost { get; init; }

    public required int WindowCost { get; init; }

    /// <summary>Cost of painting one 3x6 parking stall.</summary>
    public required int StallCost { get; init; }

    /// <summary>What a square meter of the neighbouring ground costs when the lot grows.</summary>
    public required int LandCostPerTile { get; init; }
}

public sealed record FloorplanBalanceDef
{
    /// <summary>Interest per day on what is owed for each car.</summary>
    public required double DailyInterestRate { get; init; }

    /// <summary>Share of a car's cost due when it reaches <see cref="CurtailmentDays"/> in stock.</summary>
    public required double CurtailmentRate { get; init; }

    public required int CurtailmentDays { get; init; }
}

public sealed record InventoryBalanceDef
{
    /// <summary>Days in stock after which a car is flagged as aged.</summary>
    public required int AgedCarDays { get; init; }

    /// <summary>New stock is priced at guide value times (1 + this).</summary>
    public required double DefaultMarkup { get; init; }
}

public sealed record MarketBalanceDef
{
    public required double FirstYearFactor { get; init; }
    public required double AnnualDepreciation { get; init; }
    public required int MilesPerYear { get; init; }
    public required double WholesaleRate { get; init; }
    public double BaselinePrimeRate { get; init; } = 0.105;
    public double OrphanBaseDiscount { get; init; } = 0.10;
    public double OrphanAnnualDecay { get; init; } = 0.02;
    public double OrphanMaxDiscount { get; init; } = 0.30;
    public double CollectorMinAgeYears { get; init; } = 20;
    public int CollectorMinCondition { get; init; } = 72;
    public double CollectorAnnualAppreciation { get; init; } = 0.035;
    public double CollectorMaxMultiplier { get; init; } = 1.65;

    /// <summary>Cars this expensive new can become collectors' cars; cheaper ones just wear out.</summary>
    public int CollectorMinMsrp { get; init; } = 6_500;

    /// <summary>How far an import's price moves with import taxes: 0.1 means a 10% tax rise lifts it 1%.</summary>
    public double ImportTariffPriceWeight { get; init; } = 0.08;
}

public sealed record AuctionBalanceDef
{
    /// <summary>The shortest weekly list, for a small new store.</summary>
    public required int LotsPerWeek { get; init; }

    /// <summary>Cars listed for each parking space the store has, so there are always more than it can hold.</summary>
    public double LotsPerSpace { get; init; } = 1.25;

    /// <summary>A safety limit for very large lots.</summary>
    public int MaxLotsPerWeek { get; init; } = 500;
    public required int BuyerFee { get; init; }
    public required double RivalBidSpread { get; init; }

    /// <summary>How many other dealers want each car.</summary>
    public required int MinRivals { get; init; }

    public required int MaxRivals { get; init; }

    /// <summary>Where the auctioneer opens, as a share of the book wholesale value.</summary>
    public required double OpeningShare { get; init; }

    /// <summary>Cost of a pre-sale inspection (cash).</summary>
    public required int InspectionCost { get; init; }

    /// <summary>Buyer's fee by hammer price: the first band whose <see cref="FeeBandDef.UpTo"/> covers the price.</summary>
    public IReadOnlyList<FeeBandDef> BuyerFeeBands { get; init; } = [];

    /// <summary>Seller's fee by hammer price when the store sells a car at auction.</summary>
    public IReadOnlyList<FeeBandDef> SellerFeeBands { get; init; } = [];

    /// <summary>
    /// How much more the room bids on a car the store sends in than dealers' usual limits: what selling at auction
    /// earns over a dealer's offer today, for the wait and the risk it doesn't sell.
    /// </summary>
    public double ConsignmentPremium { get; init; }

    /// <summary>Charged to the seller when bidding doesn't reach the reserve.</summary>
    public int NoSaleFee { get; init; } = 50;

    /// <summary>Days after the sale the buyer can take a car to arbitration.</summary>
    public int ArbitrationDays { get; init; } = 3;

    /// <summary>Paid by the buyer to file an arbitration claim (kept even when the claim wins).</summary>
    public int ArbitrationFee { get; init; } = 150;

    /// <summary>Serious problems the auction must announce; selling one unannounced makes the sale arbitrable.</summary>
    public IReadOnlyList<string> ArbitrableDefects { get; init; } = [];
}

/// <summary>One step of a price-banded fee table.</summary>
public sealed record FeeBandDef(long UpTo, int Fee);

public sealed record CustomerBalanceDef
{
    /// <summary>Walk-ins per open hour before the sign, stock, prices, lighting and reputation adjust it.</summary>
    public required double BaseArrivalsPerHour { get; init; }

    public required int MaxOnLot { get; init; }

    /// <summary>A lot with more for-sale spaces than <see cref="MaxOnLot"/> holds that many shoppers, up to this.</summary>
    public int MaxOnLargeLot { get; init; } = 70;

    /// <summary>Extra walk-ins, as a share, once <see cref="SalesForFullWordOfMouth"/> cars have been sold.</summary>
    public double WordOfMouthBonus { get; init; } = 0.5;

    public int SalesForFullWordOfMouth { get; init; } = 300;

    /// <summary>Share of visitors who are only browsing today.</summary>
    public required double JustLookingShare { get; init; }

    /// <summary>Budgets are log-normal around this median, with this spread (sigma of the log).</summary>
    public required double MedianBudget { get; init; }

    public required double BudgetSpread { get; init; }

    public required int MinCarsToBrowse { get; init; }
    public required int MaxCarsToBrowse { get; init; }
    public required double LookMinutes { get; init; }
    public required double MinPatienceMinutes { get; init; }
    public required double MaxPatienceMinutes { get; init; }

    /// <summary>Walking speed in meters per tick (a tick is 6 in-game seconds; movement is sped up to read well).</summary>
    public required double WalkMetersPerTick { get; init; }

    public required double DriveMetersPerTick { get; init; }

    /// <summary>Chance a customer who'd buy gives up when there's no salesperson to talk to.</summary>
    public required double NoSalespersonWalkout { get; init; }

    public required double StartingReputation { get; init; }
}

public sealed record UpkeepBalanceDef
{
    public required double DailyBase { get; init; }
    public required double PerIndoorTile { get; init; }
    public required double PerLightPole { get; init; }
}

public sealed record StaffBalanceDef
{
    /// <summary>Need points lost per in-game hour at work (needs run 0 to 100).</summary>
    public required double EnergyPerHour { get; init; }

    public required double HungerPerHour { get; init; }
    public required double BladderPerHour { get; init; }

    /// <summary>Below this a staff member goes to deal with the need, if there's a room for it.</summary>
    public required double NeedThreshold { get; init; }

    /// <summary>Days in a row ending with a need near zero before someone quits.</summary>
    public required int BadDaysBeforeQuitting { get; init; }

    /// <summary>The shortest weekly hiring list; it grows with the lot and with cars sold.</summary>
    public required int CandidatesPerWeek { get; init; }

    public int SpacesPerExtraCandidate { get; init; } = 10;
    public int SalesPerExtraCandidate { get; init; } = 50;
    public int MaxCandidatesPerWeek { get; init; } = 24;

    /// <summary>Most a salesperson will knock off the sticker, as a share of it.</summary>
    public required double MaxDiscount { get; init; }

    public required double TestDriveMinutes { get; init; }
    public required double DetailCost { get; init; }
    public required int DetailConditionGain { get; init; }
}

public sealed record NamesFile
{
    public required IReadOnlyList<string> FirstNames { get; init; }
    public required IReadOnlyList<string> LastNames { get; init; }
    public required NamePartsDef Expanded { get; init; }
}

// ---------------------------------------------------------------- defects.json

public sealed record DefectDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int RepairCost { get; init; }
    public required double RepairHours { get; init; }

    /// <summary>Chance (0 to 1) a customer notices it on a test drive if nobody found it first.</summary>
    public required double FoundOnTestDrive { get; init; }
}

public sealed record DefectsFile
{
    public required IReadOnlyList<DefectDef> Defects { get; init; }
}

public sealed record CareerBalanceDef
{
    /// <summary>Consecutive days of negative cash that end a career game.</summary>
    public required int BankruptcyDaysNegativeCash { get; init; }
}

public sealed record BalanceDef
{
    public required TimePacingDef Time { get; init; }
    public required BuildingBalanceDef Building { get; init; }
    public required FloorplanBalanceDef Floorplan { get; init; }
    public required InventoryBalanceDef Inventory { get; init; }
    public required MarketBalanceDef Market { get; init; }
    public required AuctionBalanceDef Auction { get; init; }
    public required UpkeepBalanceDef Upkeep { get; init; }
    public required CustomerBalanceDef Customers { get; init; }
    public required StaffBalanceDef Staff { get; init; }
    public required CareerBalanceDef Career { get; init; }
}

// ---------------------------------------------------------------- scenarios/*.json

public sealed record TerrainFillDef
{
    public required string Floor { get; init; }
    public required TileRect Rect { get; init; }
}

public sealed record ScenarioMapDef
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required int MaxFloors { get; init; }
    public required TileRect LotBounds { get; init; }
    public TileCoord? VehicleEntry { get; init; }
    public TileCoord? VehicleExit { get; init; }

    /// <summary>Applied in order, so later fills paint over earlier ones.</summary>
    public required IReadOnlyList<TerrainFillDef> Terrain { get; init; }
}

public sealed record StoreHoursDef
{
    /// <summary>"HH:mm", 24-hour.</summary>
    public required string OpenTime { get; init; }

    public required string CloseTime { get; init; }
    public required IReadOnlyList<DayOfWeek> OpenDays { get; init; }
}

public enum ScenarioLayout { Starter, UsedLot, MixedDealer, Flagship }

public sealed record ScenarioDef : IContentDef
{
    public const string DateFormat = "yyyy-MM-dd";
    public const string TimeFormat = "HH:mm";

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }

    /// <summary>The year the scenario is set in; decides which car models exist.</summary>
    public required int Year { get; init; }

    /// <summary>"yyyy-MM-dd".</summary>
    public required string StartDate { get; init; }

    /// <summary>"HH:mm", 24-hour.</summary>
    public required string StartTime { get; init; }

    public required ScenarioMapDef Map { get; init; }
    public required StoreHoursDef Store { get; init; }
    public required int StartingCash { get; init; }
    public required int FloorplanCreditLimit { get; init; }
    public ScenarioLayout Layout { get; init; } = ScenarioLayout.Starter;

    /// <summary>Local walk-in traffic relative to the standard used lot market.</summary>
    public double WalkInMultiplier { get; init; } = 1;

    /// <summary>Local median shopper budget relative to the standard used lot market.</summary>
    public double BuyerBudgetMultiplier { get; init; } = 1;

    [JsonIgnore]
    public DateOnly StartDateValue => DateOnly.ParseExact(StartDate, DateFormat, CultureInfo.InvariantCulture);

    [JsonIgnore]
    public TimeOnly StartTimeValue => ParseTime(StartTime);

    public static TimeOnly ParseTime(string text) => TimeOnly.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture);

    public static bool TryParseTime(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    public static bool TryParseDate(string? text, out DateOnly date) =>
        DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}

// ---------------------------------------------------------------- file wrappers

public sealed record FloorsFile
{
    public required IReadOnlyList<FloorTypeDef> FloorTypes { get; init; }
}

public sealed record ObjectsFile
{
    public required IReadOnlyList<ObjectDef> Objects { get; init; }
}

public sealed record RoomsFile
{
    public required IReadOnlyList<RoomDef> Rooms { get; init; }
}

public sealed record TraitsFile
{
    public required IReadOnlyList<TraitDef> Traits { get; init; }
}

public sealed record RolesFile
{
    public required IReadOnlyList<RoleDef> Roles { get; init; }
}

// ---------------------------------------------------------------- nations.json

public sealed record NationEraProfileDef
{
    public required int FromYear { get; init; }
    public required double PowertrainQuality { get; init; }
    public required double Rustproofing { get; init; }
    public required double Complexity { get; init; }
    public required double PartsCostMultiplier { get; init; }
    public required double AvgDisplacementL { get; init; }
    public required double EfiShare { get; init; }
    public required double OverdriveShare { get; init; }
    public required double TurboShare { get; init; }
}

public sealed record NationDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Origin { get; init; }
    public required int FirstEntryYear { get; init; }
    public required IReadOnlyList<NationEraProfileDef> EraProfiles { get; init; }
}

public sealed record NationsFile
{
    public required IReadOnlyList<NationDef> Nations { get; init; }
}

// ---------------------------------------------------------------- company_names.json

public sealed record NationNamePoolDef : IContentDef
{
    public required string Id { get; init; }
    public required IReadOnlyList<string> BrandNames { get; init; }
    public required IReadOnlyList<string> EngineNames { get; init; }
    public required NamePartsDef ExpandedBrands { get; init; }
    public required NamePartsDef ExpandedEngines { get; init; }
}

public sealed record ModelNamePoolDef : IContentDef
{
    public required string Id { get; init; }
    public required IReadOnlyList<string> Names { get; init; }
    public required NamePartsDef Expanded { get; init; }
}

public sealed record NamePartsDef
{
    public required IReadOnlyList<string> Starts { get; init; }
    public required IReadOnlyList<string> Ends { get; init; }
    public string Separator { get; init; } = "";
}

public sealed record CompanyNamesFile
{
    public required IReadOnlyList<NationNamePoolDef> Nations { get; init; }
    public required IReadOnlyList<ModelNamePoolDef> ModelPools { get; init; }
    public required NamePartsDef RivalTowns { get; init; }
    public required IReadOnlyList<string> RivalBusinessTypes { get; init; }
}

// ---------------------------------------------------------------- body_archetypes.json

public sealed record BodyArchetypeDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required double LengthMinM { get; init; }
    public required double LengthMaxM { get; init; }
    public required double WidthMinM { get; init; }
    public required double WidthMaxM { get; init; }
    public required int CurbWeightMinLbs { get; init; }
    public required int CurbWeightMaxLbs { get; init; }
    public required int MsrpMin { get; init; }
    public required int MsrpMax { get; init; }
    public required double Popularity { get; init; }
    public required double DisplacementBias { get; init; }
    public required IReadOnlyList<DrivetrainKind> AllowedDrivetrains { get; init; }
}

public sealed record BodyArchetypesFile
{
    public required IReadOnlyList<BodyArchetypeDef> BodyArchetypes { get; init; }
}

// ---------------------------------------------------------------- parts.json

public sealed record VehicleSystemDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required double Weight { get; init; }
}

public sealed record PartDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string SystemId { get; init; }
    public required int BasePartsCost { get; init; }
    public required double BaseLaborHours { get; init; }
    public required double BaseWearPer10kMiles { get; init; }
    public required int ServiceIntervalMiles { get; init; }
    public required double ValueWeight { get; init; }
    public bool CanRebuild { get; init; }
    public bool CanBulletproof { get; init; }
    public bool CanHackPatch { get; init; }
    public string? LegacyDefectId { get; init; }
}

public sealed record PartsFile
{
    public required IReadOnlyList<VehicleSystemDef> Systems { get; init; }
    public required IReadOnlyList<PartDef> Parts { get; init; }
}

// ---------------------------------------------------------------- quirk_templates.json

public sealed record QuirkTemplateDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required QuirkSeverity Severity { get; init; }
    public required QuirkScope Scope { get; init; }
    public required string TargetPartId { get; init; }
    public required double WearMultiplier { get; init; }
    public required int TriggerMileageStart { get; init; }
    public required int TriggerMileageEnd { get; init; }
    public required double IncidenceRate { get; init; }
    public EngineMaterial? HeadMaterial { get; init; }
    public EngineMaterial? BlockMaterial { get; init; }
    public TimingDriveKind? TimingDrive { get; init; }
    public bool? IsInterference { get; init; }
    public TransmissionKind? TransmissionKind { get; init; }
    public bool? RequiresNoExternalCooler { get; init; }
    public FuelDeliveryKind? FuelDelivery { get; init; }
    public AspirationKind? Aspiration { get; init; }
    public int? MinYear { get; init; }
    public int? MaxYear { get; init; }
    public double? MaxRustproofing { get; init; }
    public double? MinComplexity { get; init; }
}

public sealed record QuirkTemplatesFile
{
    public required IReadOnlyList<QuirkTemplateDef> Quirks { get; init; }
}

// ---------------------------------------------------------------- engineering_rules.json

public sealed record OwnerArchetypeDef
{
    public required OwnerArchetype Archetype { get; init; }
    public required int AnnualMilesMin { get; init; }
    public required int AnnualMilesMax { get; init; }
    public required double MaintenanceCompliance { get; init; }
    public required double WearMultiplier { get; init; }
    public required double RustExposure { get; init; }
}

public sealed record EngineeringRulesDef
{
    public required double HpPerLiterBase { get; init; }
    public required double TorquePerLiterBase { get; init; }
    public required double IronAluGasketMultiplier { get; init; }
    public required double IronAluOverheatMultiplier { get; init; }
    public required double TransTorqueOverloadThreshold { get; init; }
    public required double TransTorqueOverloadMultiplier { get; init; }
    public required double LowPowerToWeightThreshold { get; init; }
    public required double LowPowerToWeightMultiplier { get; init; }
    public required double HighSpecificOutputThreshold { get; init; }
    public required double HighSpecificOutputMultiplier { get; init; }
    public required double HeavyBrakeStressThreshold { get; init; }
    public required double HeavyBrakeStressMultiplier { get; init; }
    public required double CarbEmissionsWearMultiplier { get; init; }
    public required double CascadeCoolingToGasketChance { get; init; }
    public required double CascadeGasketToBearingsChance { get; init; }
    public required double CascadeTimingSnapChance { get; init; }
    public required double CascadeOilToBearingsChance { get; init; }
    public required double CascadeTransFluidToTransChance { get; init; }
    public required double CascadeSuspensionToTiresMultiplier { get; init; }
    public required IReadOnlyList<OwnerArchetypeDef> OwnerArchetypes { get; init; }
}

// ---------------------------------------------------------------- symptoms.json

public sealed record SymptomCandidateDef
{
    public required string PartId { get; init; }
    public required double Weight { get; init; }
}

public sealed record SymptomDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required double BaseClarity { get; init; }
    public required double TestDriveNoticeChance { get; init; }
    public required double AuctionPreviewNoticeChance { get; init; }
    public bool LeavesLotPuddle { get; init; }
    public string PuddleColor { get; init; } = "none";
    public int Severity { get; init; } = 1;
    public required IReadOnlyList<SymptomCandidateDef> Candidates { get; init; }
}

public sealed record SymptomsFile
{
    public required IReadOnlyList<SymptomDef> Symptoms { get; init; }
}

// ---------------------------------------------------------------- segments.json & timeline_1985.json

public sealed record MarketSegmentDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>What this buyer is after, in plain words.</summary>
    public required string Wants { get; init; }

    /// <summary>How a car that suits them is named in a sentence ("family car", "work truck").</summary>
    public required string Car { get; init; }

    /// <summary>Share of the shoppers who want something in particular, before today's demand.</summary>
    public required double BuyerShare { get; init; }

    /// <summary>What these shoppers can spend, against a typical walk-in's money.</summary>
    public double BudgetFactor { get; init; } = 1.0;

    /// <summary>How much more (or less) often these cars turn up used than their factory sales alone would give.</summary>
    public required double SupplyWeight { get; init; }

    public required double GasSensitivity { get; init; }
    public required double RateSensitivity { get; init; }
    public required IReadOnlyList<double> SeasonalWeights { get; init; }
}

public sealed record SegmentsFile
{
    public required IReadOnlyList<MarketSegmentDef> Segments { get; init; }
}

public sealed record MacroKeyframeDef : IContentDef
{
    public required string Id { get; init; }
    public required int Year { get; init; }
    public required int Month { get; init; }
    public required double PrimeRate { get; init; }
    public required double GasPriceIndex { get; init; }
    public required double ConsumerConfidence { get; init; }
    public required double ImportTariffIndex { get; init; }
    public string Headline { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string Category { get; init; } = "Macro";
}

public sealed record TimelineFile
{
    public required IReadOnlyList<MacroKeyframeDef> Keyframes { get; init; }
}

// ---------------------------------------------------------------- part_categories.json

public sealed record PartCategoryDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public int BaseLeadDays { get; init; }
    public double OilSensitivity { get; init; }
    public double TariffSensitivity { get; init; }
    public required int StockUnitCost { get; init; }
    public IReadOnlyList<string> ShockTemplates { get; init; } = [];
}

public sealed record PartCategoriesFile
{
    public required IReadOnlyList<PartCategoryDef> Categories { get; init; }
}

// ---------------------------------------------------------------- trims.json

/// <summary>A piece of factory equipment a trim can carry (air conditioning, cruise control...).</summary>
public sealed record EquipmentDef : IContentDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>First model year it was offered.</summary>
    public int FromYear { get; init; } = 1950;

    /// <summary>Body types it fits; empty means all.</summary>
    public IReadOnlyList<string> BodyTypes { get; init; } = [];
}

/// <summary>One trim level, base (0) upward.</summary>
public sealed record TrimLevelDef
{
    /// <summary>Price over the base car with the same engine.</summary>
    public required double PriceFactor { get; init; }

    /// <summary>Relative share of the model's sales.</summary>
    public required double SalesShare { get; init; }

    /// <summary>1 = the next bigger engine the maker builds this year, when there is one.</summary>
    public int EngineStep { get; init; }

    public required IReadOnlyList<string> Equipment { get; init; }
}

/// <summary>A sporty top trim some models get instead of the luxury one.</summary>
public sealed record SportTrimDef
{
    public required double PriceFactor { get; init; }

    /// <summary>Chance a model with 2+ trims gets a sporty top trim.</summary>
    public required double Chance { get; init; }

    public required IReadOnlyList<string> Equipment { get; init; }
}

public sealed record TrimCountDef
{
    public required string BodyType { get; init; }
    public required int Min { get; init; }
    public required int Max { get; init; }
}

/// <summary>Trim badges for a nation's makers, base first ("" = no badge). A body-type ladder beats the general one.</summary>
public sealed record TrimLadderDef
{
    public required string Nation { get; init; }
    public string? BodyType { get; init; }
    public required IReadOnlyList<string> Names { get; init; }
    public string? SportName { get; init; }
}

public sealed record TrimsFile
{
    public required IReadOnlyList<EquipmentDef> Equipment { get; init; }
    public required IReadOnlyList<TrimLevelDef> Levels { get; init; }
    public required SportTrimDef Sport { get; init; }
    public required IReadOnlyList<TrimCountDef> TrimCounts { get; init; }
    public required IReadOnlyList<TrimLadderDef> Ladders { get; init; }
}
