using DealershipTycoon.Sim.Catalog;

namespace DealershipTycoon.Sim.Inventory;

public sealed record RivalDealer(string Id, string Name, string Owner, string Town, int FoundedYear, string Blurb);
public sealed record RivalPurchase(int Day, string ModelId, string Description, long Price, bool FromPlayer);

public sealed class RivalTrackRecord
{
    private readonly List<RivalPurchase> _recentBuys = [];
    public int CarsBought { get; internal set; }
    public long TotalSpent { get; internal set; }
    public int TimesBeatYou { get; internal set; }
    public int TimesYouBeatThem { get; internal set; }
    public int CarsBoughtFromYou { get; internal set; }
    public IReadOnlyList<RivalPurchase> RecentBuys => _recentBuys;
    internal List<RivalPurchase> MutableRecentBuys => _recentBuys;

    internal void Buy(RivalPurchase purchase, bool beatPlayer)
    {
        CarsBought++;
        TotalSpent += purchase.Price;
        if (beatPlayer) TimesBeatYou++;
        if (purchase.FromPlayer) CarsBoughtFromYou++;
        _recentBuys.Insert(0, purchase);
        if (_recentBuys.Count > 8) _recentBuys.RemoveAt(8);
    }
}

public static class RivalDealers
{
    internal static readonly string[] Names =
    [
        "Big Earl's Motors", "Discount Dan", "Sal's Auto Sales", "Westside Wholesale", "Honest Hank",
        "Patty's Pre-Owned", "Route 9 Cars", "Midstate Motors", "Lucky Lou", "Fast Freddie",
        "Bargain Barn Autos", "Dottie's Car Corral",
    ];
    private static readonly string[] Owners = ["Earl Davis", "Dan Miller", "Sal Russo", "Jo Morgan", "Hank Reed", "Patty Brooks", "Robin Cole", "Alex Turner", "Lou Marino", "Freddie Bell", "Sam Carter", "Dottie Hayes"];
    private static readonly string[] Towns = ["Mill Creek", "Westfield", "Fairview", "Oak Ridge", "Riverton", "Lakewood"];
    private static readonly string[] Blurbs =
    [
        "A familiar name at the local auctions, buying used cars for the town's drivers.",
        "An independent used-car lot serving families and commuters in the surrounding towns.",
        "A small dealership built around repeat customers and a regular spot at the auction.",
    ];
    public static IReadOnlyList<RivalDealer> Generate(ulong seed) => Names.Select((name, i) =>
    {
        ulong h = IndustryNotices.Hash(seed, "rival:" + i);
        return new RivalDealer("dealer_" + i, name, Owners[i], Towns[(int)(h % (ulong)Towns.Length)],
            1955 + (int)((h >> 8) % 26), Blurbs[(int)((h >> 16) % (ulong)Blurbs.Length)]);
    }).ToList();
}
