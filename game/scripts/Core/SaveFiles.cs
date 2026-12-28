using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Save;
using Godot;
using FileAccess = Godot.FileAccess;

namespace DealershipTycoon.Game.Core;

public sealed record SaveSummary(
    string Name,
    string Kind,
    string ScenarioName,
    string DateText,
    long Cash,
    int CreditScore,
    int Cars,
    bool Bankrupt,
    bool Sandbox,
    DateTime SavedAtUtc,
    long SizeBytes,
    string? Error)
{
    public bool Readable => Error is null;
}

/// <summary>Reads, writes, renames, lists, and deletes save files under user://saves.</summary>
public static class SaveFiles
{
    public const string Directory = "user://saves";
    public const string QuickSaveName = "quicksave";
    public const string AutoSaveName = "autosave";

    public static string PathFor(string name) => $"{Directory}/{name}.json";

    public static bool IsReservedSlot(string name) =>
        name.Equals(QuickSaveName, StringComparison.OrdinalIgnoreCase)
        || name.Equals(AutoSaveName, StringComparison.OrdinalIgnoreCase);

    public static string DisplayName(string name) =>
        name.Equals(QuickSaveName, StringComparison.OrdinalIgnoreCase) ? "Quicksave (F5)"
        : name.Equals(AutoSaveName, StringComparison.OrdinalIgnoreCase) ? "Autosave"
        : name;

    public static string KindLabel(string name) =>
        name.Equals(QuickSaveName, StringComparison.OrdinalIgnoreCase) ? "Quicksave"
        : name.Equals(AutoSaveName, StringComparison.OrdinalIgnoreCase) ? "Autosave"
        : "Manual";

    /// <summary>Commits a complete file by moving it into place from the same directory.</summary>
    public static void Save(Simulation sim, string name, bool overwrite = true)
    {
        string path = ProjectSettings.GlobalizePath(PathFor(name));
        System.IO.Directory.CreateDirectory(GlobalDirectory);
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            System.IO.File.WriteAllText(temp, SaveSerializer.Serialize(sim.CreateSave()));
            System.IO.File.Move(temp, path, overwrite);
        }
        finally
        {
            try { System.IO.File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { GD.PushWarning(ex.Message); }
        }
    }

    public static bool Exists(string name) => FileAccess.FileExists(PathFor(name));

    public static string? NameError(string name)
    {
        if (name.Length == 0) return "Enter a save name.";
        if (name.Length > 48 || !char.IsLetterOrDigit(name[0]) || name.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '-' or '_')))
            return "Use up to 48 letters, numbers, spaces, hyphens or underscores. Start with a letter or number.";

        string upper = name.ToUpperInvariant();
        if (upper == "QUICKSAVE") return "Quicksave is reserved for F5.";
        if (upper == "AUTOSAVE") return "Autosave is reserved for automatic checkpoints.";
        if (upper is "CON" or "PRN" or "AUX" or "NUL" || upper.Length == 4
            && (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal))
            && upper[^1] is >= '1' and <= '9') return "Choose a different save name.";
        return null;
    }

    private static bool IsSafeSlotName(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && !name.Contains('/')
        && !name.Contains('\\')
        && !name.Contains("..", StringComparison.Ordinal);

    /// <summary>Throws <see cref="SaveLoadException"/> if the file is damaged or doesn't fit the content.</summary>
    public static Simulation Load(ContentDatabase content, string name)
    {
        string path = PathFor(name);
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null)
        {
            throw new SaveLoadException($"Could not open {path}: {FileAccess.GetOpenError()}");
        }

        return Simulation.FromSave(content, SaveSerializer.Deserialize(file.GetAsText()));
    }

    public static void Delete(string name)
    {
        if (!IsSafeSlotName(name))
        {
            throw new ArgumentException("Invalid save name.", nameof(name));
        }

        string path = ProjectSettings.GlobalizePath(PathFor(name));
        if (System.IO.File.Exists(path))
        {
            System.IO.File.Delete(path);
        }
    }

    public static void Rename(string oldName, string newName)
    {
        if (!IsSafeSlotName(oldName))
        {
            throw new ArgumentException("Invalid save name.", nameof(oldName));
        }

        if (IsReservedSlot(oldName))
        {
            throw new InvalidOperationException("Quicksave and Autosave cannot be renamed.");
        }

        string trimmed = newName.Trim();
        if (NameError(trimmed) is { } err)
        {
            throw new InvalidOperationException(err);
        }

        if (oldName.Equals(trimmed, StringComparison.Ordinal))
        {
            return;
        }

        if (ListNames().Any(s => s.Equals(trimmed, StringComparison.OrdinalIgnoreCase) && !s.Equals(oldName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"A save named “{trimmed}” already exists.");
        }

        string src = ProjectSettings.GlobalizePath(PathFor(oldName));
        string dst = ProjectSettings.GlobalizePath(PathFor(trimmed));
        System.IO.File.Move(src, dst, overwrite: false);
    }

    public static IReadOnlyList<string> ListNames()
    {
        var directory = new DirectoryInfo(GlobalDirectory);
        if (!directory.Exists) return [];
        try
        {
            return directory.EnumerateFiles().Where(file => file.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(file => file.LastWriteTimeUtc).ThenBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
                .Select(file => System.IO.Path.GetFileNameWithoutExtension(file.Name)).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Could not list saved games: {ex.Message}");
            return [];
        }
    }

    public static SaveSummary ReadSummary(ContentDatabase content, string name)
    {
        string kind = KindLabel(name);
        long size = 0;
        DateTime fallbackTime = DateTime.MinValue;
        try
        {
            var info = new FileInfo(ProjectSettings.GlobalizePath(PathFor(name)));
            if (info.Exists)
            {
                size = info.Length;
                fallbackTime = info.LastWriteTimeUtc;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning(ex.Message);
        }

        try
        {
            var save = ReadInfo(name);
            if (string.IsNullOrEmpty(save.ScenarioId) || save.Clock is null || save.Ledger is null || save.Extra?.Cars is null)
                throw new SaveLoadException("The saved game is missing dealership information.");
            if (!content.Scenarios.TryGet(save.ScenarioId, out var scenario))
                throw new SaveLoadException("This save's scenario is not installed.");
            if (!DateOnly.TryParseExact(save.Clock.StartDate, "yyyy-MM-dd", out var start) || save.Clock.Tick < 0
                || save.Clock.Tick / SimTime.TicksPerDay > int.MaxValue)
                throw new SaveLoadException("The saved game has an invalid date.");

            var calendar = new SimCalendar(start, save.Clock.DaysPerMonth);
            int day = (int)(save.Clock.Tick / SimTime.TicksPerDay);
            return new SaveSummary(
                name,
                kind,
                scenario.Name,
                calendar.DateOf(day).FormatCompact(calendar.DaysPerMonth),
                save.Ledger.Cash,
                save.Ledger.CreditScore,
                save.Extra.Cars.Count,
                save.Rules.Bankrupt,
                save.Rules.Sandbox,
                save.SavedAtUtc == default ? fallbackTime : save.SavedAtUtc,
                size,
                null);
        }
        catch (Exception ex) when (ex is SaveLoadException or IOException or UnauthorizedAccessException or FormatException)
        {
            return new SaveSummary(name, kind, "Unreadable", "—", 0, 0, 0, false, false, fallbackTime, size, ex.Message);
        }
    }

    public static IReadOnlyList<SaveSummary> ListSummaries(ContentDatabase content) =>
        ListNames().Select(name => ReadSummary(content, name)).ToArray();

    public static SaveData ReadInfo(string name)
    {
        using var file = FileAccess.Open(PathFor(name), FileAccess.ModeFlags.Read);
        if (file is null) throw new SaveLoadException("Could not read this save.");
        return SaveSerializer.Deserialize(file.GetAsText());
    }

    /// <summary>The real folder on disk, for showing the player where saves are.</summary>
    public static string GlobalDirectory => ProjectSettings.GlobalizePath(Directory);
}
