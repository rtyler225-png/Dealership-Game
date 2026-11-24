using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.State;

namespace DealershipTycoon.Sim.Save;

/// <summary>Gameplay state beyond the map and money: filled in as systems are added.</summary>
public sealed record GameplaySave
{
}

internal static partial class SaveMapper
{
    private static GameplaySave SaveExtra(SimState state, ContentDatabase content) => new();

    private static void LoadExtra(SimState state, ContentDatabase content, GameplaySave save)
    {
    }
}
