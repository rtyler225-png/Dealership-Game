using DealershipTycoon.Sim.Content;
using Godot;
using FileAccess = Godot.FileAccess;

namespace DealershipTycoon.Game.Core;

/// <summary>
/// Reads content files through Godot's file API, so res:// paths work both in the editor and inside
/// an exported game's .pck. The sim only ever sees text.
/// </summary>
public sealed class GodotContentSource : IContentSource
{
    private readonly string _root;

    public GodotContentSource(string root)
    {
        _root = root.TrimEnd('/');
    }

    public string Description => _root;

    public bool Exists(string path) => FileAccess.FileExists(Resolve(path));

    public string ReadText(string path)
    {
        using var file = FileAccess.Open(Resolve(path), FileAccess.ModeFlags.Read);
        if (file is null)
        {
            throw new IOException($"Could not open {Resolve(path)}: {FileAccess.GetOpenError()}");
        }

        return file.GetAsText();
    }

    public IReadOnlyList<string> ListFiles(string directory)
    {
        using var dir = DirAccess.Open(Resolve(directory));
        if (dir is null)
        {
            return [];
        }

        // Exported games may list "name.json.remap"/".import" companions; keep only real file names once.
        return dir.GetFiles()
            .Select(f => f.EndsWith(".remap", StringComparison.Ordinal) ? f[..^".remap".Length] : f)
            .Where(f => !f.EndsWith(".import", StringComparison.Ordinal) && !f.EndsWith(".uid", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(f => $"{directory.TrimEnd('/')}/{f}")
            .ToList();
    }

    private string Resolve(string path) => $"{_root}/{path}";
}
