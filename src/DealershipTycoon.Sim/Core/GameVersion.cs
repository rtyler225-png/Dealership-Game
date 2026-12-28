using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Core;

/// <summary>Single source of truth for the game build version shown in UI, logs, and packaging.</summary>
public static class GameVersion
{
    public const int Build = 248;
    public const string Channel = "Playtest";
    public static string Label => $"{Channel} Build {Build}";
    public static string FullLabel => $"{Label} · Save v{SaveData.CurrentVersion}";
    public static string ProjectVersion => $"0.{Build}";
}
