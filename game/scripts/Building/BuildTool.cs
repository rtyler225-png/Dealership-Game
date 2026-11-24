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
}

/// <summary>A Build mode tool. <see cref="Id"/> is the floor type or object id for those tools.</summary>
public sealed record BuildTool(BuildToolKind Kind, string? Id = null);
