using DealershipTycoon.Sim.Catalog;

namespace DealershipTycoon.Sim.Save;

// The on-disk save format. These records are plain data, separate from the live sim classes, so the
// sim can change shape without breaking old saves: bump SaveData.CurrentVersion and add a migration
// in SaveSerializer when the format changes. Content is referenced by id, never by index.

public sealed record SaveData
{
    public const string FormatId = "dealership-tycoon-save";
    public const int CurrentVersion = 53;

    /// <summary>Saves older than this can't be migrated (prototype builds changed the format freely).</summary>
    public const int OldestSupportedVersion = 7;

    public required string Format { get; init; }
    public required int Version { get; init; }

    /// <summary>When the save was written, in UTC. Informational.</summary>
    public required DateTime SavedAtUtc { get; init; }

    public required string ScenarioId { get; init; }
    public ulong CareerSeed { get; init; }
    public int CatalogYear { get; init; }
    public CareerNaming Naming { get; init; }
    public required ClockSave Clock { get; init; }

    /// <summary>xoshiro256** state, 4 values.</summary>
    public required IReadOnlyList<ulong> Random { get; init; }

    public required StoreHoursSave StoreHours { get; init; }
    public required WorldSave World { get; init; }
    public required LedgerSave Ledger { get; init; }
    public required RulesSave Rules { get; init; }
    public required int NextId { get; init; }

    /// <summary>Cars, people, auctions and other gameplay state (see SaveMapper.Gameplay.cs).</summary>
    public GameplaySave Extra { get; init; } = new();
}

public sealed record RulesSave(bool Sandbox, bool Bankrupt, bool EverSandbox = false, bool AcceptTradeIns = true, bool FreezeMarket = false,
    string DefaultBuyersGuide = "AsIs", long AsIsGoodwillLimit = Systems.Comebacks.DefaultGoodwillLimit,
    int MinSaleCondition = Simulation.DefaultMinSaleCondition, bool HoldKnownProblems = false,
    bool LendingEnabled = false, string WeakestCredit = "Fair", int MinDownPercent = Systems.StoreLoans.DefaultDownPercent, bool OwnsTowTruck = false,
    int TradeInOfferPercent = Simulation.DefaultTradeInOfferPercent, int TradeInMinCondition = 0,
    int TradeInMaxMiles = 0, bool RefuseUpsideDownTradeIns = false, string? FranchiseMakerId = null, int FranchiseEndsDay = 0,
    double? StoreLoanApr = null, double? DefaultMarkup = null, Inventory.MarkdownPolicy? Markdowns = null,
    Inventory.AuctionBuyingRule? AuctionBuying = null, Inventory.WholesalePolicy? AutoWholesale = null,
    Parts.PartsReplenishment? PartsRestock = null, int? StaffDiscountPercent = null, bool AutoBuyPrivateCars = true);

public sealed record LedgerSave
{
    public required long Cash { get; init; }
    public required long FloorplanLimit { get; init; }
    public required long FloorplanBalance { get; init; }
    public required int DaysNegativeCash { get; init; }
    public int CreditScore { get; init; }
    public long BaseFloorplanLimit { get; init; }
    public required IReadOnlyList<LedgerEntrySave> Entries { get; init; }
    public IReadOnlyList<DisposalSave> Disposals { get; init; } = [];
}

public sealed record DisposalSave(int Day, string Kind, string Description, long Price, long Invested, int DaysInStock, string ModelId = "", bool OnStoreLoan = false, int LoanId = 0, int BuyerPersonId = 0, string BuyerName = "");

public sealed record LedgerEntrySave(long Tick, int Day, string Category, long Amount, string Memo);

public sealed record PlacedObjectSave(int Id, string DefId, int X, int Y, int Rotation);

public sealed record StallSave(int Id, int X, int Y, int Rotation, int CarId, string Role = nameof(Grid.StallRole.Display));

public sealed record CoordSave(int X, int Y);

public sealed record ClockSave
{
    /// <summary>"yyyy-MM-dd".</summary>
    public required string StartDate { get; init; }

    public required long Tick { get; init; }

    public int DaysPerMonth { get; init; } = Core.SimCalendar.DefaultDaysPerMonth;
}

public sealed record StoreHoursSave
{
    /// <summary>"HH:mm".</summary>
    public required string OpenTime { get; init; }

    public required string CloseTime { get; init; }
    public required IReadOnlyList<DayOfWeek> OpenDays { get; init; }
}

public sealed record RectSave(int X, int Y, int Width, int Height);

public sealed record WorldSave
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required int MaxFloors { get; init; }
    public required RectSave LotBounds { get; init; }
    public CoordSave? VehicleEntry { get; init; }
    public CoordSave? VehicleExit { get; init; }
    public required IReadOnlyList<FloorSave> Floors { get; init; }
}

public sealed record FloorSave
{
    public required int Level { get; init; }

    /// <summary>Floor type ids used on this level. "" means no floor.</summary>
    public required IReadOnlyList<string> Palette { get; init; }

    /// <summary>Run-length encoded tiles in row-major order: pairs of [palette index, run length].</summary>
    public required IReadOnlyList<int> Runs { get; init; }

    /// <summary>Built edges as groups of 4 ints: x, y, axis (0 horizontal, 1 vertical), kind (1 wall, 2 door, 3 window).</summary>
    public IReadOnlyList<int> Edges { get; init; } = [];

    public IReadOnlyList<PlacedObjectSave> Objects { get; init; } = [];

    public IReadOnlyList<StallSave> Stalls { get; init; } = [];
}
