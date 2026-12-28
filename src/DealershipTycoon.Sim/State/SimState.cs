using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.State;

/// <summary>Game rules chosen for this save.</summary>
public sealed class GameRules
{
    /// <summary>Unlimited cash and no bankruptcy. Once turned on, the game no longer counts as a career.</summary>
    public bool Sandbox { get; internal set; }

    /// <summary>Set when a career game ends in bankruptcy.</summary>
    public bool Bankrupt { get; internal set; }

    /// <summary>True once sandbox has been used, so the save no longer counts as a career.</summary>
    public bool EverSandbox { get; internal set; }

    /// <summary>Store policy: salespeople take customers' trade-ins on deals.</summary>
    public bool AutoBuyPrivateCars { get; internal set; } = true;
    public bool AcceptTradeIns { get; internal set; } = true;

    /// <summary>What the store offers for a trade-in, as a percentage of its trade-in guide value.</summary>
    public int TradeInOfferPercent { get; internal set; } = Simulation.DefaultTradeInOfferPercent;

    /// <summary>Trade-ins in worse condition than this (0-100) are turned down. 0 takes anything.</summary>
    public int TradeInMinCondition { get; internal set; }

    /// <summary>Trade-ins with more miles than this are turned down. 0 takes any mileage.</summary>
    public int TradeInMaxMiles { get; internal set; }

    /// <summary>Turn down trade-ins that still owe more than they are worth.</summary>
    public bool RefuseUpsideDownTradeIns { get; internal set; }

    /// <summary>Store policy: the Buyers Guide new stock gets.</summary>
    public BuyersGuide DefaultBuyersGuide { get; internal set; } = BuyersGuide.AsIs;

    public WholesalePolicy AutoWholesale { get; internal set; } = new();
    public PartsReplenishment PartsRestock { get; internal set; } = PartsReplenishment.Off;
    public MarkdownPolicy Markdowns { get; internal set; } = new();
    public AuctionBuyingRule AuctionBuying { get; internal set; } = new();

    /// <summary>Store policy: default markup over retail guide applied to newly acquired cars (null uses balance default).</summary>
    public double? DefaultMarkup { get; internal set; }
    public int? StaffDiscountPercent { get; internal set; }

    /// <summary>Store policy: As Is buyers who come back get repairs up to this much paid for; above it, they're refused.</summary>
    public long AsIsGoodwillLimit { get; internal set; } = Systems.Comebacks.DefaultGoodwillLimit;

    /// <summary>Cars below this condition (0-100) are held off sale when they arrive. 0 puts everything on sale.</summary>
    public int MinSaleCondition { get; internal set; } = Simulation.DefaultMinSaleCondition;

    /// <summary>Store policy: also hold arrivals that have problems the store knows about.</summary>
    public bool HoldKnownProblems { get; internal set; }

    /// <summary>Store policy: lend buyers the money (Buy Here Pay Here, <see cref="Systems.StoreLoans"/>).</summary>
    public bool LendingEnabled { get; internal set; }

    /// <summary>The weakest credit the store lends to.</summary>
    public CreditGrade WeakestCredit { get; internal set; } = CreditGrade.Fair;

    /// <summary>The smallest down payment the store takes, as a percentage of the price.</summary>
    public int MinDownPercent { get; internal set; } = Systems.StoreLoans.DefaultDownPercent;
    public double? StoreLoanApr { get; internal set; }

    /// <summary>The store owns a tow truck: repossessions are cheap and happen the same day.</summary>
    public bool OwnsTowTruck { get; internal set; }

    public string? FranchiseMakerId { get; internal set; }
    public int FranchiseEndsDay { get; internal set; }

    /// <summary>When true, macro and segment indexes remain frozen at 1.00 (for controlled baseline tests).</summary>
    public bool FreezeMarket { get; internal set; }
}

/// <summary>
/// Everything that is saved. If it isn't reachable from here, it isn't in a save file, so derived
/// data (caches, path graphs, room detection results) must be rebuildable from this state.
/// </summary>
public sealed class SimState
{
    private readonly Dictionary<int, Car> _cars = [];
    private readonly Dictionary<int, Car> _auctionCars = [];
    private readonly List<StaffMember> _staff = [];
    private readonly List<StaffMember> _candidates = [];
    private readonly List<int> _reconQueue = [];
    private readonly List<WorldHistoryEntry> _worldHistory = [];
    private readonly List<SoldCar> _soldCars = [];
    /// <summary>Recent retail sales that can still come back (see <see cref="Systems.Comebacks"/>).</summary>
    public IReadOnlyList<SoldCar> SoldCars => _soldCars;
    internal List<SoldCar> MutableSoldCars => _soldCars;
    private readonly List<StoreLoan> _loans = [];
    /// <summary>Every sale the store has lent on, finished ones included.</summary>
    public IReadOnlyList<StoreLoan> Loans => _loans;
    internal List<StoreLoan> MutableLoans => _loans;
    private readonly List<BankLoan> _bankLoans = [];
    /// <summary>Fixed-term bank loans for construction, expansion, or working capital.</summary>
    public IReadOnlyList<BankLoan> BankLoans => _bankLoans;
    internal List<BankLoan> MutableBankLoans => _bankLoans;
    private readonly Dictionary<int, Car> _loanCars = [];
    /// <summary>Cars out with buyers who still owe on them, by id: they can come back.</summary>
    public IReadOnlyDictionary<int, Car> LoanCars => _loanCars;
    internal Dictionary<int, Car> MutableLoanCars => _loanCars;
    private readonly List<int> _complaints = [];
    /// <summary>Days consumer complaints were filed against the store (the last year's count toward a suspension).</summary>
    public IReadOnlyList<int> Complaints => _complaints;
    internal List<int> MutableComplaints => _complaints;

    /// <summary>No customers come before this day (a licence suspension). 0 = never suspended.</summary>
    public int LicenceSuspendedUntilDay { get; internal set; }
    private readonly HashSet<string> _unlocked = [];
    /// <summary>Systems that have introduced themselves (see <see cref="Systems.Unlocks"/>).</summary>
    public IReadOnlySet<string> Unlocked => _unlocked;
    internal HashSet<string> MutableUnlocked => _unlocked;
    private readonly HashSet<string> _completedGoals = [];
    /// <summary>First-week goals reached (see <see cref="Systems.Goals"/>).</summary>
    public IReadOnlySet<string> CompletedGoals => _completedGoals;
    internal HashSet<string> MutableCompletedGoals => _completedGoals;
    public IReadOnlyList<WorldHistoryEntry> WorldHistory => _worldHistory;
    internal List<WorldHistoryEntry> MutableWorldHistory => _worldHistory;

    private readonly List<ShopperDeparture> _shopperDepartures = [];
    public IReadOnlyList<ShopperDeparture> ShopperDepartures => _shopperDepartures;
    internal List<ShopperDeparture> MutableShopperDepartures => _shopperDepartures;

    private readonly List<DailySnapshot> _dailyHistory = [];
    public IReadOnlyList<DailySnapshot> DailyHistory => _dailyHistory;
    internal List<DailySnapshot> MutableDailyHistory => _dailyHistory;

    public SimState(
        ContentDatabase content,
        string scenarioId,
        ulong careerSeed,
        WorldCatalog catalog,
        GameClock clock,
        SimRandom random,
        StoreHours storeHours,
        World world,
        Ledger ledger,
        MarketState? market = null,
        PartsMarketState? partsMarket = null,
        CityState? city = null)
    {
        ScenarioId = scenarioId;
        CareerSeed = careerSeed;
        Catalog = catalog;
        Clock = clock;
        Random = random;
        StoreHours = storeHours;
        World = world;
        Ledger = ledger;
        Market = market ?? new MarketState(careerSeed);
        PartsMarket = partsMarket ?? new PartsMarketState(careerSeed);
        City = city ?? new CityState(careerSeed);
        RivalDealers = Inventory.RivalDealers.Generate(content, catalog);
        _rivalRecords = RivalDealers.ToDictionary(d => d.Id, _ => new RivalTrackRecord(), StringComparer.Ordinal);
    }

    public string ScenarioId { get; }

    public ulong CareerSeed { get; }

    private readonly Dictionary<string, RivalTrackRecord> _rivalRecords;
    private readonly Dictionary<int, People.PersonProfile> _peopleRegistry = [];
    public IReadOnlyDictionary<int, People.PersonProfile> PeopleRegistry => _peopleRegistry;
    internal Dictionary<int, People.PersonProfile> MutablePeopleRegistry => _peopleRegistry;
    public IReadOnlyList<RivalDealer> RivalDealers { get; }
    public IReadOnlyDictionary<string, RivalTrackRecord> RivalRecords => _rivalRecords;
    internal Dictionary<string, RivalTrackRecord> MutableRivalRecords => _rivalRecords;

    public WorldCatalog Catalog { get; }

    public MarketState Market { get; }

    public PartsMarketState PartsMarket { get; }

    public CityState City { get; }

    public GameClock Clock { get; }

    public SimRandom Random { get; }

    public StoreHours StoreHours { get; internal set; }

    public World World { get; }

    public Ledger Ledger { get; }

    public GameRules Rules { get; } = new();

    /// <summary>Cars the store owns, by id.</summary>
    public IReadOnlyDictionary<int, Car> Cars => _cars;

    internal Dictionary<int, Car> MutableCars => _cars;

    /// <summary>Cars currently listed on the weekly auction, by id.</summary>
    public IReadOnlyDictionary<int, Car> AuctionCars => _auctionCars;

    internal Dictionary<int, Car> MutableAuctionCars => _auctionCars;

    public AuctionHouse Auction { get; } = new();

    /// <summary>People on the payroll.</summary>
    public IReadOnlyList<StaffMember> Staff => _staff;

    internal List<StaffMember> MutableStaff => _staff;

    /// <summary>This week's hiring candidates.</summary>
    public IReadOnlyList<StaffMember> Candidates => _candidates;

    internal List<StaffMember> MutableCandidates => _candidates;

    /// <summary>Cars waiting for (or in) the recon bay, in order.</summary>
    public IReadOnlyList<int> ReconQueue => _reconQueue;

    internal List<int> MutableReconQueue => _reconQueue;

    /// <summary>Store-wide default reconditioning presets & auto-wholesale cutoffs by retail price band.</summary>
    public ReconPolicies ReconPolicies { get; } = new();

    /// <summary>How the public sees the store, 0 to 1. Sales and happy customers raise it; walkouts lower it.</summary>
    public double Reputation { get; internal set; } = 0.5;

    /// <summary>The next id handed out to a placed object, stall, car or person. Ids are never reused.</summary>
    public int NextId { get; internal set; } = 1;

    internal int NewId() => NextId++;
}
