using Godot;

namespace DealershipTycoon.Game.Core;

/// <summary>Preferences live in user://settings.cfg, outside career saves.</summary>
public static class GameSettings
{
    private const string Path = "user://settings.cfg";
    private static bool _loaded, _fullscreen;
    private static bool _edgePan = true;
    private static double _volume = .7;
    private static Vector2I _resolution;
    private static Vector2I _defaultWindowSize;
    private static Window? _appliedWindow;
    private static int _scalePercent = 100;

    public static IReadOnlyList<Vector2I> Resolutions { get; } =
    [new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3440, 1440), new(3840, 2160)];

    public static IReadOnlyList<int> ScaleOptions { get; } = [80, 90, 100, 110, 120];
    public static event Action? Changed;

    public static bool EdgePan { get { Load(); return _edgePan; } set { Load(); _edgePan = value; Save(); } }
    public static bool Fullscreen { get { Load(); return _fullscreen; } }
    public static Vector2I Resolution { get { Load(); return _resolution; } }
    public static int ScalePercent { get { Load(); return _scalePercent; } }

    public static double MasterVolume
    {
        get { Load(); return _volume; }
        set { Load(); _volume = Math.Clamp(value, 0, 1); ApplyAudio(); Save(); }
    }

    public static void Apply(Window window)
    {
        Load();
        if (_appliedWindow == window) return;
        _appliedWindow = window;
        _defaultWindowSize = window.Size;
        ApplyAudio();
        window.ContentScaleFactor = _scalePercent / 100f;
        if (_fullscreen || _resolution != Vector2I.Zero) ApplyDisplay(window);
    }

    public static void SetFullscreen(Window window, bool fullscreen)
    {
        Load();
        if (_fullscreen == fullscreen) return;
        if (fullscreen && _resolution == Vector2I.Zero) _defaultWindowSize = window.Size;
        _fullscreen = fullscreen;
        ApplyDisplay(window);
        Save();
    }

    public static void SetResolution(Window window, Vector2I resolution)
    {
        Load();
        _resolution = resolution;
        if (!_fullscreen) ApplyDisplay(window);
        Save();
    }

    public static void SetScale(Window window, int percent)
    {
        Load();
        _scalePercent = percent;
        window.ContentScaleFactor = percent / 100f;
        Save();
    }

    private static void ApplyAudio()
    {
        AudioServer.SetBusMute(0, _volume <= 0);
        AudioServer.SetBusVolumeDb(0, Mathf.LinearToDb((float)Math.Max(.0001, _volume)));
    }

    private static void ApplyDisplay(Window window)
    {
        if (_fullscreen)
        {
            window.Mode = Window.ModeEnum.Fullscreen;
            return;
        }

        window.Mode = Window.ModeEnum.Windowed;
        var requested = _resolution != Vector2I.Zero ? _resolution : _defaultWindowSize;
        var workArea = DisplayServer.ScreenGetUsableRect(window.CurrentScreen);
        if (workArea.Size.X <= 0 || workArea.Size.Y <= 0)
        {
            window.Size = requested;
            return;
        }

        var topLeftBorder = (window.Position - window.GetPositionWithDecorations()).Max(Vector2I.Zero);
        var frame = (window.GetSizeWithDecorations() - window.Size).Max(topLeftBorder);
        var available = (workArea.Size - frame).Max(Vector2I.One);
        float fit = Math.Min(1f, Math.Min(available.X / (float)requested.X, available.Y / (float)requested.Y));
        window.Size = (Vector2I)((Vector2)requested * fit);
        window.Position = workArea.Position + (workArea.Size - window.Size - frame) / 2 + topLeftBorder;
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        using var config = new ConfigFile();
        if (config.Load(Path) != Error.Ok) return;
        _edgePan = config.GetValue("camera", "edge_pan", true).AsBool();
        _fullscreen = config.GetValue("display", "fullscreen", false).AsBool();
        _volume = Math.Clamp(config.GetValue("audio", "master_volume", .7).AsDouble(), 0, 1);
        var resolution = config.GetValue("display", "resolution", Vector2I.Zero).AsVector2I();
        if (Resolutions.Contains(resolution)) _resolution = resolution;
        int scale = config.GetValue("display", "scale_percent", 100).AsInt32();
        if (ScaleOptions.Contains(scale)) _scalePercent = scale;
    }

    private static void Save()
    {
        using var config = new ConfigFile();
        config.SetValue("camera", "edge_pan", _edgePan);
        config.SetValue("display", "fullscreen", _fullscreen);
        config.SetValue("display", "resolution", _resolution);
        config.SetValue("display", "scale_percent", _scalePercent);
        config.SetValue("audio", "master_volume", _volume);
        var error = config.Save(Path);
        if (error != Error.Ok) GD.PushWarning($"Could not save settings: {error}");
        Changed?.Invoke();
    }
}
