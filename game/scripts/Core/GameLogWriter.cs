using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Save;
using Godot;

namespace DealershipTycoon.Game.Core;

/// <summary>
/// Streams the simulation's diagnostic log (every event, command, economy/funnel/loans/city summary,
/// staff task/needs, UI layout/UX friction, performance samples/hitches, and unhandled exceptions) to
/// user://logs/game-&lt;time&gt;.log, one file per play session. Keeps the newest 15 files.
/// </summary>
public sealed partial class GameLogWriter : Node
{
    private const int FilesKept = 15;
    private GameSession _session = null!;
    private StreamWriter? _file;
    private Simulation? _attached;
    private double _sinceFlush;
    private double _perfSampleTimer;
    private DateTime _startedUtc;
    private DateTime _attachedUtc;
    private long _lastHitchTicksMs = -60_000;
    private int _startDay;

    // Daily performance accumulators
    private int _perfDay = -1;
    private int _perfSamples;
    private double _perfFpsSum;
    private double _perfMinFps = double.MaxValue;
    private double _perfMsTickSum;
    private double _perfMaxFrameMs;
    private int _perfDroppedSum;

    // Session summary & UX friction tracking
    private int _commandsTotal;
    private int _commandsRefused;
    private int _clippedWindows;
    private int _perfHitches;
    private readonly Dictionary<string, Queue<long>> _recentCommands = new(StringComparer.Ordinal);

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
        _startedUtc = DateTime.UtcNow;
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
            _file.WriteLine($"Dealership Tycoon ({GameVersion.FullLabel}) log, started {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            GD.Print($"Game log: {FilePath}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Could not open the game log: {ex.Message}");
        }

        _session.SimulationReplaced += Attach;
        _session.DiagnosticLogged += WriteDiagnostic;
        _session.Notified += OnNotified;
        _session.ModeChanged += OnModeChanged;
        _session.SpeedChanged += OnSpeedChanged;
        _session.FloorChanged += OnFloorChanged;
        _session.ActionRequested += OnActionRequested;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        Attach();
    }

    public override void _Process(double delta)
    {
        _sinceFlush += delta;
        if (_sinceFlush >= 1.0)
        {
            _sinceFlush = 0;
            _file?.Flush();
        }

        _perfSampleTimer += delta;
        if (_perfSampleTimer >= 1.0)
        {
            _perfSampleTimer = 0;
            SamplePerformance();
        }
    }

    public override void _ExitTree()
    {
        _session.SimulationReplaced -= Attach;
        _session.DiagnosticLogged -= WriteDiagnostic;
        _session.Notified -= OnNotified;
        _session.ModeChanged -= OnModeChanged;
        _session.SpeedChanged -= OnSpeedChanged;
        _session.FloorChanged -= OnFloorChanged;
        _session.ActionRequested -= OnActionRequested;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;

        if (_attached is not null)
        {
            _attached.Log.Written -= Write;
            if (_perfSamples > 0 && _perfDay >= 0)
            {
                WritePerfDaySummary(_attached, _perfDay);
            }

            int daysPlayed = Math.Max(0, _attached.Today - _startDay);
            double realMin = Math.Max(0, (DateTime.UtcNow - _startedUtc).TotalMinutes);
            _file?.WriteLine($"--- Session ended: DaysPlayed={daysPlayed} RealMin={realMin:0.0} Commands={_commandsTotal} "
                + $"Refused={_commandsRefused} ClippedWindows={_clippedWindows} PerfHitches={_perfHitches} FinalCash={_attached.Ledger.Cash} ---");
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
        _attachedUtc = DateTime.UtcNow;
        _recentCommands.Clear();
        _startDay = _attached.Today;
        _perfDay = _attached.Today;
        ResetPerfSamples();

        int displayStalls = 0, offStalls = 0, shopStalls = 0;
        foreach (var floor in _attached.World.Floors)
        {
            foreach (var s in floor.Stalls)
            {
                if (s.Role == StallRole.Display) displayStalls++;
                else if (s.Role == StallRole.OffSale) offStalls++;
                else if (s.Role == StallRole.ServiceQueue) shopStalls++;
            }
        }
        int lifts = _attached.ReconLiftCount;
        var vp = GetViewport()?.GetVisibleRect().Size ?? Vector2.Zero;

        WriteLine("session", _attached.Clock.Tick,
            $"Scenario={_attached.State.ScenarioId} Seed={_attached.State.CareerSeed} SaveVer={SaveData.CurrentVersion} "
            + $"Day={_attached.Today} Viewport={vp.X:0}x{vp.Y:0} Cash={_attached.Ledger.Cash} "
            + $"Floorplan={_attached.Ledger.FloorplanBalance}/{_attached.Ledger.FloorplanLimit} "
            + $"Cars={_attached.Cars.Count} Staff={_attached.State.Staff.Count} "
            + $"Stalls={displayStalls}disp/{offStalls}off/{shopStalls}shop Lifts={lifts}");
        WriteLine(SimLog.Categories.Policy, _attached.Clock.Tick, $"Trigger=SessionStart {SimLogFormatter.FormatPolicies(_attached)}");

        _file?.WriteLine($"--- {_attached.State.ScenarioId}: started, {Math.Min(_attached.Log.TotalWritten, SimLog.Capacity)} lines before this point follow ---");
        foreach (var earlier in _attached.Log.Recent())
        {
            _file?.WriteLine(earlier.ToString());
        }

        _attached.Log.Written += Write;
    }

    private void Write(SimLogEntry entry)
    {
        _file?.WriteLine(entry.ToString());
        if (entry.Category != SimLog.Categories.Command)
        {
            return;
        }

        _commandsTotal++;
        if (entry.Text.Contains("REFUSED:", StringComparison.Ordinal))
        {
            _commandsRefused++;
        }

        if ((DateTime.UtcNow - _attachedUtc).TotalSeconds < 1.5)
        {
            return;
        }

        int space = entry.Text.IndexOf(' ');
        string cmdName = space > 0 ? entry.Text[..space] : entry.Text;
        long nowMs = (long)Time.GetTicksMsec();
        if (!_recentCommands.TryGetValue(cmdName, out var times))
        {
            times = new Queue<long>();
            _recentCommands[cmdName] = times;
        }
        times.Enqueue(nowMs);
        while (times.Count > 0 && nowMs - times.Peek() > 15_000)
        {
            times.Dequeue();
        }
        if (times.Count >= 4 && times.Count % 4 == 0)
        {
            double spanSec = Math.Max(0.1, (nowMs - times.Peek()) / 1000.0);
            WriteLine("ux", entry.Tick, $"RepeatedCommand cmd={cmdName} count={times.Count} window={spanSec:0.0}s");
        }
    }

    private void WriteDiagnostic(string category, string message)
    {
        long tick = _attached?.Clock.Tick ?? 0;
        if (category == "ui" && message.Contains("clipped=True", StringComparison.Ordinal))
        {
            _clippedWindows++;
        }
        WriteLine(category, tick, message);
    }

    private void OnNotified(string message) => WriteLine("toast", _attached?.Clock.Tick ?? 0, message.Replace('\n', ' '));
    private void OnModeChanged() => WriteLine("ui", _attached?.Clock.Tick ?? 0, $"ModeChanged mode={_session.Mode}");
    private void OnSpeedChanged() => WriteLine("ui", _attached?.Clock.Tick ?? 0, $"SpeedChanged speed={_session.Runner.Speed}");
    private void OnFloorChanged() => WriteLine("ui", _attached?.Clock.Tick ?? 0, $"FloorChanged floor={_session.CurrentFloor}");
    private void OnActionRequested(GameAction action) => WriteLine("ui", _attached?.Clock.Tick ?? 0, $"GameAction action={action}");

    private void SamplePerformance()
    {
        if (_attached is null) return;
        var perf = _session.Perf;
        if (perf.FramesPerSecond <= 0) return;

        int day = _attached.Today;
        if (_perfDay != day)
        {
            if (_perfSamples > 0 && _perfDay >= 0)
            {
                WritePerfDaySummary(_attached, _perfDay);
            }
            _perfDay = day;
            ResetPerfSamples();
        }

        _perfSamples++;
        _perfFpsSum += perf.FramesPerSecond;
        if (perf.FramesPerSecond < _perfMinFps) _perfMinFps = perf.FramesPerSecond;
        _perfMsTickSum += perf.MsPerTick;
        if (perf.MaxFrameSimMs > _perfMaxFrameMs) _perfMaxFrameMs = perf.MaxFrameSimMs;
        _perfDroppedSum += perf.DroppedFrames;

        if (perf.MaxFrameSimMs >= 33.0 || perf.DroppedFrames > 0)
        {
            if ((DateTime.UtcNow - _attachedUtc).TotalSeconds < 2.0) return;
            long nowMs = (long)Time.GetTicksMsec();
            if (nowMs - _lastHitchTicksMs >= 10_000)
            {
                _lastHitchTicksMs = nowMs;
                _perfHitches++;
                string open = string.Join(',', _session.OpenWindowNames);
                WriteLine("perf", _attached.Clock.Tick,
                    $"HITCH fps={perf.FramesPerSecond:0.0} maxFrameSimMs={perf.MaxFrameSimMs:0.0} msPerTick={perf.MsPerTick:0.00} "
                    + $"dropped={perf.DroppedFrames} speed={_session.Runner.Speed} people={_attached.People.Count} "
                    + $"cars={_attached.Cars.Count} openWindows=[{open}]");
            }
        }
    }

    private void WritePerfDaySummary(Simulation sim, int day)
    {
        double avgFps = _perfSamples > 0 ? _perfFpsSum / _perfSamples : 0;
        double minFps = _perfMinFps < double.MaxValue ? _perfMinFps : 0;
        double avgMs = _perfSamples > 0 ? _perfMsTickSum / _perfSamples : 0;
        WriteLine("perf", sim.Clock.Tick,
            $"Day={day} avgFps={avgFps:0.0} minFps={minFps:0.0} avgMsPerTick={avgMs:0.00} maxFrameSimMs={_perfMaxFrameMs:0.0} "
            + $"dropped={_perfDroppedSum} people={sim.People.Count} cars={sim.Cars.Count}");
    }

    private void ResetPerfSamples()
    {
        _perfSamples = 0;
        _perfFpsSum = 0;
        _perfMinFps = double.MaxValue;
        _perfMsTickSum = 0;
        _perfMaxFrameMs = 0;
        _perfDroppedSum = 0;
    }

    private void OnUnhandledException(object? sender, UnhandledExceptionEventArgs args) =>
        LogRuntimeException("UnhandledException", args.ExceptionObject as Exception, $"IsTerminating={args.IsTerminating}");

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs args) =>
        LogRuntimeException("UnobservedTaskException", args.Exception, "BackgroundTask");

    private void LogRuntimeException(string kind, Exception? ex, string detail)
    {
        long tick = _attached?.Clock.Tick ?? 0;
        string msg = ex is null ? detail : $"{ex.GetType().Name}: {ex.Message} ({detail})\n{ex.StackTrace}";
        WriteLine("error", tick, $"{kind} {msg}");
        _file?.Flush();
    }

    private void WriteLine(string category, long tick, string text) =>
        _file?.WriteLine($"{SimLog.FormatTick(tick)} [{category}] {text}");
}
