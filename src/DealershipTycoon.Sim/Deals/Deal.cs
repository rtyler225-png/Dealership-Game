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

    public long CustomerOffer { get; internal set; }

    public long LastCounter { get; internal set; }

    public int Round { get; internal set; }

    /// <summary>0 (about to walk) to 1. Pushing too hard drops it.</summary>
    public double Mood { get; internal set; }

    public bool PlayerControlled { get; internal set; }

    public DealStatus Status { get; internal set; } = DealStatus.Open;

    public long AgreedPrice { get; internal set; }

    public string? LastReply { get; internal set; }

    /// <summary>Id of the customer's trade-in car in the live trade-in pool, or 0 if none.</summary>
    public int TradeInCarId { get; init; }

    public bool HasTradeIn => TradeInCarId != 0;

    /// <summary>What the store offers for the trade-in, taken off the price.</summary>
    public long TradeInAllowance { get; init; }

    /// <summary>What happens to the trade-in if the deal closes.</summary>
    public TradeInPlan TradeInPlan { get; internal set; }

    public bool TradeInAccepted => HasTradeIn && TradeInPlan != TradeInPlan.Decline;
}

/// <summary>What the store does with a customer's trade-in (choices from the Gemini Edition).</summary>
public enum TradeInPlan
{
    /// <summary>Turn it down. Some buyers walk over it.</summary>
    Decline,

    /// <summary>Take it and put it on the lot.</summary>
    Keep,

    /// <summary>Take it, put it on the lot and queue it for recon.</summary>
    KeepAndRecon,

    /// <summary>Take it and sell it straight on to a wholesaler.</summary>
    Wholesale,
}
