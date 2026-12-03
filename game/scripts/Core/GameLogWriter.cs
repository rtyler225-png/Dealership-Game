using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Core;
using Godot;

namespace DealershipTycoon.Game.Core;

/// <summary>
/// Streams the simulation's diagnostic log (every event, command, staff task and need, and a daily summary) to
/// user://logs/game-&lt;time&gt;.log, one file per play session. Keeps the newest few files.
/// </summary>
public sealed partial class GameLogWriter : Node
{
    private const int FilesKept = 10;
    private GameSession _session = null!;
    private StreamWriter? _file;
    private Simulation? _attached;
    private double _sinceFlush;

    /// <summary>Godot builds nodes with no arguments; call this before adding it to the tree.</summary>
    public GameLogWriter For(GameSession session)
    {
        _session = session;
        return this;
    }

    /// <summary>The file being written, as an OS path.</summary>
    public string? FilePath { get; private set; }

    public override void _Ready()
    {
        try
        {
            string folder = ProjectSettings.GlobalizePath("user://logs");
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder, "game-*.log").OrderByDescending(f => f, StringComparer.Ordinal).Skip(FilesKept - 1))
            {
                File.Delete(old);
            }

            FilePath = Path.Combine(folder, $"game-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            _file = new StreamWriter(FilePath, append: false, new System.Text.UTF8Encoding(false));
            _file.WriteLine($"Dealership Tycoon log, started {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            GD.Print($"Game log: {FilePath}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Could not open the game log: {ex.Message}");
        }

        Attach();
        _session.SimulationReplaced += Attach;
    }

    public override void _Process(double delta)
    {
        _sinceFlush += delta;
        if (_sinceFlush >= 1)
        {
            _sinceFlush = 0;
            _file?.Flush();
        }
    }

    public override void _ExitTree()
    {
        _session.SimulationReplaced -= Attach;
        if (_attached is not null)
        {
            _attached.Log.Written -= Write;
        }

        _file?.Flush();
        _file?.Dispose();
        _file = null;
    }

    private void Attach()
    {
        if (_attached is not null)
        {
            _attached.Log.Written -= Write;
        }

        _attached = _session.Sim;
        _file?.WriteLine($"--- {_attached.State.ScenarioId}: started, {Math.Min(_attached.Log.TotalWritten, SimLog.Capacity)} lines before this point follow ---");
        foreach (var earlier in _attached.Log.Recent())
        {
            _file?.WriteLine(earlier.ToString());
        }

        _attached.Log.Written += Write;
    }

    private void Write(SimLogEntry entry) => _file?.WriteLine(entry.ToString());
}
