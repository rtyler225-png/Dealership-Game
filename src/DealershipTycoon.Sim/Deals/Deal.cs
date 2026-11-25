using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Deals;

public enum DealStatus
{
    Open,
    Agreed,
    WalkedAway,
}

/// <summary>
/// A negotiation between a customer and the store over one car, possibly with a trade-in. The salesperson
/// runs it on their own unless the player takes over, in which case it's offer and counter: the customer
/// raises their offer toward a hidden limit and walks after a few rounds or if pushed too hard.
/// Live only, not saved.
/// </summary>
public sealed class Deal
{
    public required int Id { get; init; }

    public required int CustomerPersonId { get; init; }

    public required int SalespersonPersonId { get; init; }

    public required int CarId { get; init; }

    /// <summary>The most the customer will pay. Hidden from the player.</summary>
    public required long Walkaway { get; init; }

    public required int MaxRounds { get; init; }

    public long CustomerOffer { get; set; }

    public long LastCounter { get; set; }

    public int Round { get; set; }

    /// <summary>0 (about to walk) to 1. Pushing too hard drops it.</summary>
    public double Mood { get; set; }

    public bool PlayerControlled { get; set; }

    public DealStatus Status { get; set; } = DealStatus.Open;

    public long AgreedPrice { get; set; }

    public string? LastReply { get; set; }

    /// <summary>The customer's old car, if they have one to trade. Not yet owned by the store.</summary>
    public Car? TradeIn { get; init; }

    /// <summary>What the store offers for the trade-in, taken off the price.</summary>
    public long TradeInAllowance { get; init; }

    public bool TradeInAccepted { get; set; }
}
