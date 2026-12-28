using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Save;
using Godot;
using FileAccess = Godot.FileAccess;

namespace DealershipTycoon.Game.Core;

/// <summary>Reads and writes save files under user://saves. The sim builds and parses the save text.</summary>
public static class SaveFiles
{
    public const string Directory = "user://saves";
    public const string QuickSaveName = "quicksave";
    public const string AutoSaveName = "autosave";

    public static string PathFor(string name) => $"{Directory}/{name}.json";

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

    public static SaveData ReadInfo(string name)
    {
        using var file=FileAccess.Open(PathFor(name),FileAccess.ModeFlags.Read);
        if(file is null) throw new SaveLoadException("Could not read this save.");
        return SaveSerializer.Deserialize(file.GetAsText());
    }

    /// <summary>The real folder on disk, for showing the player where saves are.</summary>
    public static string GlobalDirectory => ProjectSettings.GlobalizePath(Directory);
}
