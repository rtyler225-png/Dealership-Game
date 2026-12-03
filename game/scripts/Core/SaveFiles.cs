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

    public static string PathFor(string name) => $"{Directory}/{name}.json";

    /// <summary>Writes atomically: to a temp file first, then renamed over the old save.</summary>
    public static void Save(Simulation sim, string name)
    {
        DirAccess.MakeDirRecursiveAbsolute(Directory);
        string path = PathFor(name);
        string temp = path + ".tmp";

        using (var file = FileAccess.Open(temp, FileAccess.ModeFlags.Write))
        {
            if (file is null)
            {
                throw new IOException($"Could not write {temp}: {FileAccess.GetOpenError()}");
            }

            file.StoreString(SaveSerializer.Serialize(sim.CreateSave()));
        }

        var error = DirAccess.RenameAbsolute(temp, path);
        if (error != Error.Ok)
        {
            throw new IOException($"Could not replace {path}: {error}");
        }
    }

    public static bool Exists(string name) => FileAccess.FileExists(PathFor(name));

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

    public static IReadOnlyList<string> ListNames() => DirAccess.DirExistsAbsolute(Directory)
        ? DirAccess.GetFilesAt(Directory).Where(f=>f.EndsWith(".json",StringComparison.OrdinalIgnoreCase)).Select(f=>f[..^5]).OrderBy(f=>f).ToList()
        : [];

    public static SaveData ReadInfo(string name)
    {
        using var file=FileAccess.Open(PathFor(name),FileAccess.ModeFlags.Read);
        if(file is null) throw new SaveLoadException("Could not read this save.");
        return SaveSerializer.Deserialize(file.GetAsText());
    }

    /// <summary>The real folder on disk, for showing the player where saves are.</summary>
    public static string GlobalDirectory => ProjectSettings.GlobalizePath(Directory);
}
