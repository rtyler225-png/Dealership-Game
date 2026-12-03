using Godot;

namespace DealershipTycoon.Game.Core;

/// <summary>
/// Player preferences that outlive a game (not part of any save): stored in <c>user://settings.cfg</c>.
/// </summary>
public static class GameSettings
{
    private const string Path = "user://settings.cfg";
    private static bool _loaded;
    private static bool _edgePan = true;

    public static event Action? Changed;

    /// <summary>Pan the camera when the mouse touches the window edge.</summary>
    public static bool EdgePan
    {
        get
        {
            Load();
            return _edgePan;
        }
        set
        {
            Load();
            if (_edgePan == value)
            {
                return;
            }

            _edgePan = value;
            Save();
            Changed?.Invoke();
        }
    }

    private static void Load()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        var config = new ConfigFile();
        if (config.Load(Path) == Error.Ok)
        {
            _edgePan = config.GetValue("camera", "edge_pan", true).AsBool();
        }
    }

    private static void Save()
    {
        var config = new ConfigFile();
        config.SetValue("camera", "edge_pan", _edgePan);
        config.Save(Path);
    }
}
