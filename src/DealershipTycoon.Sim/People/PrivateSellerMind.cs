using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.People;

public enum PrivateSellerState
{
    Arriving,
    Waiting,
    Leaving,
}

/// <summary>Live state for a local resident who walked in to sell their personal car outright.</summary>
public sealed class PrivateSellerMind
{
    public required int OfferId { get; init; }
    public required int CarId { get; init; }
    public int PersonProfileId { get; init; }
    public int CityCitizenId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Hometown { get; init; } = string.Empty;
    public string Occupation { get; init; } = string.Empty;
    public int BirthYear { get; init; }
    public required TileCoord Entrance { get; init; }
    public required double PatienceMinutes { get; init; }

    public PrivateSellerState State { get; internal set; } = PrivateSellerState.Arriving;
    public long WaitStarted { get; internal set; }
    public long StateUntil { get; internal set; }
    public bool Sold { get; internal set; }
    public bool LeftPublished { get; internal set; }
    public string LeaveReason { get; internal set; } = string.Empty;
}
