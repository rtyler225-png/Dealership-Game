using Godot;

namespace DealershipTycoon.Game.Core;

/// <summary>Preferences live in user://settings.cfg, outside career saves.</summary>
public static class GameSettings
{
    private const string Path = "user://settings.cfg";
    private static bool _loaded, _fullscreen;
    private static bool _edgePan = true;
    private static double _volume = .7;
    public static event Action? Changed;
    public static bool EdgePan { get { Load(); return _edgePan; } set { Load(); _edgePan = value; Save(); Changed?.Invoke(); } }
    public static bool Fullscreen { get { Load(); return _fullscreen; } set { Load(); _fullscreen = value; Save(); Apply(); Changed?.Invoke(); } }
    public static double MasterVolume { get { Load(); return _volume; } set { Load(); _volume = Math.Clamp(value,0,1); Save(); Apply(); Changed?.Invoke(); } }
    public static void Apply()
    {
        Load();
        AudioServer.SetBusMute(0,_volume <= 0);
        AudioServer.SetBusVolumeDb(0,Mathf.LinearToDb((float)Math.Max(.0001,_volume)));
        DisplayServer.WindowSetMode(_fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
    }
    private static void Load()
    {
        if (_loaded) return; _loaded = true;
        using var config = new ConfigFile();
        if(config.Load(Path) != Error.Ok) return;
        _edgePan = config.GetValue("camera","edge_pan",true).AsBool();
        _fullscreen = config.GetValue("display","fullscreen",false).AsBool();
        _volume = Math.Clamp(config.GetValue("audio","master_volume",.7).AsDouble(),0,1);
    }
    private static void Save()
    {
        using var config = new ConfigFile();
        config.SetValue("camera","edge_pan",_edgePan); config.SetValue("display","fullscreen",_fullscreen); config.SetValue("audio","master_volume",_volume);
        var error=config.Save(Path); if(error!=Error.Ok) GD.PushWarning("Could not save settings: "+error);
    }
}
