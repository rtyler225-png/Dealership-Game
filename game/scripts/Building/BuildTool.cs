namespace DealershipTycoon.Game.Building;

public enum BuildToolKind
{
    Floor,
    Walls,
    Door,
    Window,
    Object,
    Stall,
    Demolish,

    /// <summary>Drag a box: floor, walls all around and a door. <see cref="BuildTool.Id"/> is the floor type.</summary>
    Room,
}

/// <summary>A Build mode tool. <see cref="Id"/> is the floor type (Floor, Room) or object id (Object).</summary>
public sealed record BuildTool(BuildToolKind Kind, string? Id = null);
