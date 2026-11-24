using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Access to the real game content and to editable in-memory copies of it.</summary>
internal static class TestContent
{
    private static readonly Lazy<ContentDatabase> Shipped = new(() => ContentDatabase.Load(new DirectoryContentSource(DataDirectory)));

    public const string Scenario = "used_lot_1985";

    /// <summary>The content in game/data, loaded once.</summary>
    public static ContentDatabase Database => Shipped.Value;

    public static string DataDirectory => Path.Combine(RepoRoot, "game", "data");

    public static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DealershipTycoon.sln")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new DirectoryNotFoundException("Could not find the repo root (DealershipTycoon.sln).");
        }
    }

    /// <summary>A new game with its start-up events (like the first auction list) already drained.</summary>
    public static Simulation NewGame(ulong seed = 12345)
    {
        var sim = Simulation.NewGame(Database, Scenario, seed);
        sim.DrainEvents([]);
        return sim;
    }

    /// <summary>A copy of the shipped content files in memory, so tests can break one on purpose.</summary>
    public static MemoryContentSource CopyOfShipped()
    {
        var source = new MemoryContentSource();
        foreach (string file in Directory.GetFiles(DataDirectory, "*.json", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(DataDirectory, file).Replace(Path.DirectorySeparatorChar, '/');
            source.Files[relative] = File.ReadAllText(file);
        }

        return source;
    }
}

internal sealed class MemoryContentSource : IContentSource
{
    public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);

    public string Description => "memory";

    public bool Exists(string path) => Files.ContainsKey(path);

    public string ReadText(string path) => Files[path];

    public IReadOnlyList<string> ListFiles(string directory) =>
        Files.Keys
            .Where(k => k.StartsWith(directory.TrimEnd('/') + "/", StringComparison.Ordinal) && k.IndexOf('/', directory.Length + 1) < 0)
            .Order(StringComparer.Ordinal)
            .ToList();

    public void Replace(string path, string oldText, string newText)
    {
        string content = Files[path];
        if (!content.Contains(oldText, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"'{oldText}' not found in {path}; the test needs updating.");
        }

        Files[path] = content.Replace(oldText, newText, StringComparison.Ordinal);
    }
}
