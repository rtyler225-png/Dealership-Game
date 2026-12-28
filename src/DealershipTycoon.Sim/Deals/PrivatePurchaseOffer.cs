namespace DealershipTycoon.Sim.Deals;

public enum PrivateOfferStatus
{
    Open,
    Accepted,
    Declined,
    WalkedAway,
}

public enum PrivateSellerArchetype
{
    FairLocal,
    NeedsCash,
    DumpingProblem,
}

/// <summary>
/// A live negotiation with a walk-in private seller who wants cash for their car.
/// Live only (not saved), mirroring <see cref="Deal"/>.
/// </summary>
public sealed class PrivatePurchaseOffer
{
    public required int Id { get; init; }
    public required int SellerPersonId { get; init; }
    public required int CarId { get; init; }
    public int PersonProfileId { get; init; }
    public int CityCitizenId { get; init; }
    public string SellerName { get; init; } = string.Empty;
    public string Hometown { get; init; } = string.Empty;
    public string Occupation { get; init; } = string.Empty;
    public int BirthYear { get; init; }
    public required PrivateSellerArchetype Archetype { get; init; }

    /// <summary>Hidden minimum price the seller will accept.</summary>
    public required long MinAccept { get; init; }

    public required int MaxRounds { get; init; }
    public string RivalDealerName { get; init; } = string.Empty;
    public long RivalOffer { get; init; }

    public long AskingPrice { get; internal set; }
    public long LastOffer { get; internal set; }
    public long AgreedPrice { get; internal set; }
    public int Round { get; internal set; }
    public double Mood { get; internal set; } = 0.75;
    public bool PlayerControlled { get; internal set; }
    public int SalespersonId { get; internal set; }
    public bool Appraised { get; internal set; }
    public string AppraiserSummary { get; internal set; } = string.Empty;
    public int DefectsSpottedOnAppraisal { get; internal set; }
    public int SymptomsSpottedOnAppraisal { get; internal set; }
    public TradeInPlan AcquisitionPlan { get; internal set; } = TradeInPlan.Keep;
    public PrivateOfferStatus Status { get; internal set; } = PrivateOfferStatus.Open;
    public string LastReply { get; internal set; } = string.Empty;
}
