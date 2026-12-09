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

    /// <summary>The most the customer will pay for the car before the trade-in is counted. Hidden from the player.</summary>
    public required long Walkaway { get; init; }

    /// <summary>
    /// How much of a dollar the customer holds against the car's price for each dollar the allowance falls short of
    /// their own number for the trade. Under 1: lowballing the trade saves money but upsets them.
    /// </summary>
    public const double TradeShortfallWeight = 0.4;

    /// <summary>
    /// What the trade-in costs the deal in the customer's eyes: negative equity (a loan bigger than the allowance)
    /// comes out of their budget dollar for dollar; an allowance under their number counts at <see cref="TradeShortfallWeight"/>.
    /// Zero when the trade is declined (they keep their car and their loan).
    /// </summary>
    public long TradeInPenalty => !TradeInAccepted
        ? 0
        : Math.Min(
            (long)(Walkaway * MaxTradePenaltyShare),
            Math.Max(0, TradeInPayoff - TradeInAllowance)
            + (long)Math.Round(TradeShortfallWeight * Math.Max(0, CustomerTradeNumber - TradeInAllowance)));

    /// <summary>
    /// The trade never takes more than this share off what they'll pay for the car: past that they don't haggle
    /// lower, they just get annoyed (a $900 trade on a $300 car shouldn't turn into a $25 offer).
    /// </summary>
    public const double MaxTradePenaltyShare = 0.3;

    /// <summary>The most the customer will pay for the car on this deal, trade-in counted. Hidden from the player.</summary>
    public long EffectiveWalkaway => Math.Max(0, Walkaway + WarrantyBonus - TradeInPenalty);

    public bool WarrantyOfferedInDeal { get; internal set; }

    public long WarrantyBonus { get; internal set; }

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

    /// <summary>The store's appraisal of the trade (ACV): auction wholesale from what's known about it.</summary>
    public long TradeInAcv { get; init; }

    /// <summary>What the store offers for the trade-in, taken off the price. The player can change it.</summary>
    public long TradeInAllowance { get; internal set; }

    /// <summary>What the customer thinks their car is worth (usually more than the ACV). They say it out loud.</summary>
    public long CustomerTradeNumber { get; init; }

    /// <summary>What the customer still owes on the trade (0 if it's paid off). The store pays off the lender.</summary>
    public long TradeInPayoff { get; init; }

    /// <summary>The loan is bigger than the store's appraisal.</summary>
    public bool TradeUpsideDown => TradeInPayoff > TradeInAcv;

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
