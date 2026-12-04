using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>The names and map colors of the kinds of parking space.</summary>
public static class SpaceUse
{
    public static readonly (StallRole Role, string Name)[] All =
        [(StallRole.Display, "For sale"), (StallRole.ServiceQueue, "Waiting for repair"), (StallRole.OffSale, "Off sale")];

    public static string Name(StallRole role) => All.FirstOrDefault(use => use.Role == role).Name ?? "For sale";

    /// <summary>How a space that isn't for sale is marked on the map, or null for an ordinary one.</summary>
    public static (string Tag, Color Color)? Of(StallRole role) => role switch
    {
        StallRole.ServiceQueue => ("REPAIR", new Color(0.85f, 0.48f, 0.18f)),
        StallRole.OffSale => ("OFF SALE", new Color(0.36f, 0.55f, 0.82f)),
        _ => null,
    };
}
