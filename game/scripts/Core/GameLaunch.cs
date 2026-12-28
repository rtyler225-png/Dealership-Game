namespace DealershipTycoon.Game.Core;

/// <summary>A one-use request crossing from the title scene into the game; never holds a live simulation.</summary>
public sealed record GameLaunchRequest(string ScenarioId, ulong Seed, string? SaveName = null, bool EnableTutorial = true);
public static class GameLaunch
{
    private static GameLaunchRequest? _pending;
    public static void Set(GameLaunchRequest request) => _pending = request;
    public static GameLaunchRequest? Take() { var request = _pending; _pending = null; return request; }
}
