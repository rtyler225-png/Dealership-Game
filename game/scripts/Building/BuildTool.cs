namespace DealershipTycoon.Game.Building;

public enum BuildToolKind
{
    Floor,
    Walls,
    Door,
    Window,
    Object,
    Stall,

    /// <summary>Drag over parking spaces to set what they're for. <see cref="BuildTool.Id"/> is the StallRole name.</summary>
    SpaceUse,
    Demolish,

    /// <summary>Buying the ground beside the lot: click one of the outlined strips.</summary>
    Land,

    /// <summary>Drag a box: floor, walls all around and a door. <see cref="BuildTool.Id"/> is the floor type.</summary>
    Room,

    /// <summary>Carrying something already built to a new spot. <see cref="BuildTool.Target"/> says what.</summary>
    Move,
}

/// <summary>A Build mode tool. <see cref="Id"/> is the floor type (Floor, Room) or object id (Object).</summary>
public sealed record BuildTool(BuildToolKind Kind, string? Id = null)
{
    /// <summary>For <see cref="BuildToolKind.Move"/>: the object or stall being carried.</summary>
    public MoveTarget? Target { get; init; }
}

/// <summary>Something on the lot being moved: an object (with its content id) or a parking stall.</summary>
public sealed record MoveTarget(bool IsStall, int Id, string? ObjectDefId);
