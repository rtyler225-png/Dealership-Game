using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.People;

public enum CustomerState
{
    /// <summary>Walking in from the street.</summary>
    Arriving,

    /// <summary>Walking to the next car to look at.</summary>
    Browsing,

    /// <summary>Standing at a car, looking it over.</summary>
    Looking,

    /// <summary>Walking to the car they want, to wait there for a salesperson.</summary>
    GoingToWait,

    /// <summary>At the car they want, waiting for a salesperson.</summary>
    WaitingForHelp,

    /// <summary>A salesperson has them: walking over, talking, test driving or negotiating.</summary>
    WithSalesperson,

    /// <summary>Doing the paperwork for a deal with no salesperson (the owner sells at sticker).</summary>
    Signing,

    /// <summary>Walking back to the street.</summary>
    Leaving,
}

public enum HaggleStyle
{
    /// <summary>Takes a fair price, few rounds.</summary>
    Easygoing,

    Normal,

    /// <summary>Starts low and pushes hard.</summary>
    Grinder,
}

/// <summary>One car a customer liked and the most they'd pay for it.</summary>
public sealed record ShortlistEntry(int CarId, long MaxPay, double Score);

/// <summary>What a customer wants and where they are in their visit.</summary>
public sealed class CustomerMind
{
    private readonly HashSet<int> _seenCars = [];
    private readonly List<ShortlistEntry> _shortlist = [];

    public required long Budget { get; init; }

    /// <summary>The demographic they shop as (an id from segments.json), or null if they're open to anything.</summary>
    public required string? WantedDemographic { get; init; }

    /// <summary>How many in-game minutes they'll wait for a salesperson.</summary>
    public required double PatienceMinutes { get; init; }

    public required HaggleStyle Haggle { get; init; }

    public required int CarsToBrowse { get; init; }

    /// <summary>Set for a buyer who needs the store to lend them the money; null pays cash or brings a bank loan.</summary>
    public Economy.CreditGrade? Credit { get; init; }

    /// <summary>Realistic personal credit score (300–850).</summary>
    public int CreditScore { get; init; } = 700;

    public int PersonProfileId { get; init; }
    public int CityCitizenId { get; init; }
    public string Name { get; init; } = string.Empty;
    public int BirthYear { get; init; }
    public long AnnualIncome { get; init; }
    public string Occupation { get; init; } = string.Empty;
    public string Hometown { get; init; } = string.Empty;

    /// <summary>The most a loan buyer can put down, as a percentage of the price.</summary>
    public int CanPutDown { get; init; }

    /// <summary>Only browsing today: they look and talk, but most leave without buying (good reputation wins some over).</summary>
    public bool JustLooking { get; init; }

    /// <summary>Where they came in from the street, and where they'll leave.</summary>
    public required TileCoord Entrance { get; init; }

    public CustomerState State { get; internal set; } = CustomerState.Arriving;

    /// <summary>When the current timed state (looking, signing) ends.</summary>
    public long StateUntil { get; internal set; }

    public long WaitStarted { get; internal set; }

    public IReadOnlySet<int> SeenCars => _seenCars;

    internal HashSet<int> MutableSeenCars => _seenCars;

    public IReadOnlyList<ShortlistEntry> Shortlist => _shortlist;

    internal List<ShortlistEntry> MutableShortlist => _shortlist;

    /// <summary>The car they're walking to or looking at, or the one they want to buy.</summary>
    public int TargetCarId { get; internal set; }

    public long TargetMaxPay { get; internal set; }
    internal Systems.LoanTerms? AgreedLoan { get; set; }

    public int SalespersonId { get; internal set; }
    public bool GreetedBySalesperson { get; internal set; }
    internal int GuidedCarsShown { get; set; }

    /// <summary>0 (furious) to 1 (delighted). Drops while waiting; affects reviews.</summary>
    public double Mood { get; internal set; } = 0.7;

    public bool Bought { get; internal set; }

    /// <summary>Set once they leave unhappy: they won't be counted twice.</summary>
    public bool Unhappy { get; internal set; }

    /// <summary>Why the last car they turned down didn't suit them.</summary>
    internal string? Rejection { get; set; }

    /// <summary>Why they're going home without a car, in the words the owner sees.</summary>
    public string? LeaveReason { get; internal set; }
}
