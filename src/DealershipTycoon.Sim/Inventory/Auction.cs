namespace DealershipTycoon.Sim.Inventory;

public enum LotStatus
{
    Open,
    Won,
    Lost,
}

public enum AuctionHouseKind
{
    Local = 0,
    ScrapYard = 1,
    Repo = 2,
    Salvage = 3,
}

/// <summary>
/// Another dealer in the room. <see cref="MaxBid"/> is the most they'll pay and is never shown; the player reads
/// it from how they behave as the price climbs. <see cref="Nerve"/> (0 to 1) is how well they hold up when
/// someone jumps the bid: low-nerve dealers can fold even below their limit.
/// </summary>
public sealed record AuctionRival(string Name, long MaxBid, double Nerve);

/// <summary>
/// One car on this week's auction list. The grade and announced defects are all a bidder sees; other defects
/// stay hidden until someone inspects the car. The rivals are the other dealers who want it.
/// </summary>
public sealed class AuctionLot
{
    private readonly List<AuctionRival> _rivals;

    public AuctionLot(
        int id,
        int carId,
        double grade,
        IReadOnlyList<AuctionRival> rivals,
        long openingBid,
        AuctionHouseKind house = AuctionHouseKind.Local)
    {
        Id = id;
        CarId = carId;
        Grade = grade;
        _rivals = rivals.ToList();
        OpeningBid = openingBid;
        House = house;
    }

    public int Id { get; }

    public int CarId { get; }

    /// <summary>Which auction house lists this lot.</summary>
    public AuctionHouseKind House { get; }

    /// <summary>Auction condition grade, 1.0 (rough) to 5.0 (like new) in half steps, or 0 when sold ungraded (as-is).</summary>
    public double Grade { get; }

    public bool HasGrade => Grade > 0;

    public IReadOnlyList<AuctionRival> Rivals => _rivals;

    /// <summary>The most any other dealer will pay.</summary>
    public long RivalTopBid => _rivals.Count == 0 ? 0 : _rivals.Max(r => r.MaxBid);

    /// <summary>Where the auctioneer starts the bidding.</summary>
    public long OpeningBid { get; }

    /// <summary>True once the player paid for an inspection (hidden problems may now be known).</summary>
    public bool Inspected { get; internal set; }

    public LotStatus Status { get; internal set; } = LotStatus.Open;

    /// <summary>The hammer price once the lot is sold to anyone (0 if passed with no bids).</summary>
    public long SoldFor { get; internal set; }

    /// <summary>Who bought it when it went to another dealer.</summary>
    public string? SoldTo { get; internal set; }
}

/// <summary>The weekly wholesale auction. A new list comes out every Monday.</summary>
public sealed class AuctionHouse
{
    private readonly List<AuctionLot> _lots = [];

    public IReadOnlyList<AuctionLot> Lots => _lots;

    internal List<AuctionLot> MutableLots => _lots;

    /// <summary>Day index of the Monday the current list came out, or -1 before the first list.</summary>
    public int ListDay { get; internal set; } = -1;

    /// <summary>The bid step at a given price: $25 under $1,000, $50 under $3,000, $100 under $6,000, then $250.</summary>
    public static long Step(long price) => price switch
    {
        < 1000 => 25,
        < 3000 => 50,
        < 6000 => 100,
        _ => 250,
    };
}

/// <summary>What a rival is showing the room right now: the player's read on how close they are to their limit.</summary>
public enum RivalMood
{
    /// <summary>Has the high bid.</summary>
    Leading,

    /// <summary>Far below their limit: answers fast.</summary>
    Eager,

    /// <summary>Getting closer: takes a moment.</summary>
    Thinking,

    /// <summary>Near their limit: slow, may miss the hammer.</summary>
    Hesitating,

    /// <summary>Done for this car.</summary>
    Out,
}

/// <summary>
/// A live sale of one lot, run in auctioneer beats (a quarter of a real second each) sent by the auction screen.
/// Live only: if the game is saved mid-sale, the lot is simply still open when loaded.
/// </summary>
public sealed class AuctionRun
{
    public const int BeatsPerCall = 8;

    public sealed class Bidder
    {
        public required AuctionRival Rival { get; init; }

        public RivalMood Mood { get; internal set; } = RivalMood.Eager;

        /// <summary>The beat they'll bid on (or drop out on), or -1 when they haven't decided.</summary>
        public int ActAt { get; internal set; } = -1;

        public bool WillBid { get; internal set; }
    }

    private readonly List<Bidder> _bidders = [];
    private readonly List<string> _log = [];

    public required int LotId { get; init; }

    public IReadOnlyList<Bidder> Bidders => _bidders;

    internal List<Bidder> MutableBidders => _bidders;

    /// <summary>The high bid, or the opening ask while nobody has bid.</summary>
    public long Price { get; internal set; }

    /// <summary>True once anyone has bid; until then <see cref="Price"/> is the asking price.</summary>
    public bool HasBid { get; internal set; }

    /// <summary>Index into <see cref="Bidders"/> of the leading rival, or -1 if the player leads or nobody has bid.</summary>
    public int LeaderBidderIndex { get; internal set; } = -1;

    public bool PlayerLeads => HasBid && LeaderBidderIndex < 0;

    public string? LeaderName => LeaderBidderIndex >= 0 && LeaderBidderIndex < _bidders.Count
        ? _bidders[LeaderBidderIndex].Rival.Name
        : null;

    public bool PlayerOut { get; internal set; }

    public int Beat { get; internal set; }

    public int LastBidBeat { get; internal set; }

    /// <summary>0 = bidding, 1 = going once, 2 = going twice.</summary>
    public int Calls => Math.Min(2, (Beat - LastBidBeat) / BeatsPerCall);

    public bool Finished { get; internal set; }

    /// <summary>The auctioneer's calls and the bids, newest last.</summary>
    public IReadOnlyList<string> Log => _log;

    internal List<string> MutableLog => _log;

    /// <summary>What the next bid would be.</summary>
    public long NextBid => HasBid ? Price + AuctionHouse.Step(Price) : Price;

    /// <summary>The price after one bid or a jump of several bid steps.</summary>
    public long PriceForBid(int steps)
    {
        long price = NextBid;
        for (int step = 1; step < steps; step++) price += AuctionHouse.Step(price);
        return price;
    }
}
