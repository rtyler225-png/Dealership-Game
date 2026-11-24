namespace DealershipTycoon.Sim.Inventory;

public enum LotStatus
{
    Open,
    Won,
    Lost,
}

/// <summary>
/// One car on this week's auction list. The grade and announced defects are all a bidder sees; other
/// defects stay hidden until someone inspects the car. <see cref="RivalTopBid"/> is the most any other
/// bidder will pay and is never shown.
/// </summary>
public sealed class AuctionLot
{
    public AuctionLot(int id, Car car, double grade, long rivalTopBid)
    {
        Id = id;
        Car = car;
        Grade = grade;
        RivalTopBid = rivalTopBid;
    }

    public int Id { get; }

    public Car Car { get; }

    /// <summary>Auction condition grade, 1.0 (rough) to 5.0 (like new), in half steps.</summary>
    public double Grade { get; }

    public long RivalTopBid { get; }

    public LotStatus Status { get; set; } = LotStatus.Open;

    /// <summary>The hammer price once the lot is sold to anyone.</summary>
    public long SoldFor { get; set; }
}

/// <summary>The weekly wholesale auction. A new list comes out every Monday.</summary>
public sealed class AuctionHouse
{
    public List<AuctionLot> Lots { get; } = [];

    /// <summary>Day index of the Monday the current list came out, or -1 before the first list.</summary>
    public int ListDay { get; set; } = -1;
}
