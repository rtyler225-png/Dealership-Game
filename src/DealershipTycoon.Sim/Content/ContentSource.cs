namespace DealershipTycoon.Sim.Content;

/// <summary>
/// Where content files come from. The sim never opens files itself: the game reads them through
/// Godot (res://, which also works inside exported packs) and tests read them from disk.
/// Paths are relative to the content root and use '/' separators, for example "scenarios/used_lot_1985.json".
/// </summary>
public interface IContentSource
{
    /// <summary>A readable name for error messages, such as the root folder.</summary>
    string Description { get; }

    bool Exists(string path);

    string ReadText(string path);

    /// <summary>Files directly inside <paramref name="directory"/>, as paths relative to the content root.</summary>
    IReadOnlyList<string> ListFiles(string directory);
}

/// <summary>Reads content from a folder on disk. Used by tests and tools.</summary>
public sealed class DirectoryContentSource : IContentSource
{
    private readonly string _root;

    public DirectoryContentSource(string root)
    {
        _root = Path.GetFullPath(root);
    }

    public string Description => _root;

    public bool Exists(string path) => File.Exists(Resolve(path));

    public string ReadText(string path) => File.ReadAllText(Resolve(path));

    public IReadOnlyList<string> ListFiles(string directory)
    {
        string full = Resolve(directory);
        if (!Directory.Exists(full))
        {
            return [];
        }

        return Directory.GetFiles(full)
            .Select(f => $"{directory.TrimEnd('/')}/{Path.GetFileName(f)}")
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private string Resolve(string path) => Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
}
