using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;
public static class SettingsPanel
{
    public static Control Create(float width = 520)
    {
        var edge=new CheckBox { Text="Pan when the mouse touches the window edge", ButtonPressed=GameSettings.EdgePan, FocusMode=Control.FocusModeEnum.None };
        edge.Toggled += value=>GameSettings.EdgePan=value;
        var fullscreen=new CheckBox { Text="Fullscreen", ButtonPressed=GameSettings.Fullscreen, FocusMode=Control.FocusModeEnum.None };
        fullscreen.Toggled += value=>GameSettings.Fullscreen=value;
        var volume=new HSlider { MinValue=0,MaxValue=100,Step=1,Value=GameSettings.MasterVolume*100, CustomMinimumSize=new Vector2(width-80,28) };
        var level=Ui.Label($"{volume.Value:0}%");
        volume.ValueChanged += value=>{GameSettings.MasterVolume=value/100;level.Text=$"{value:0}%";};
        return Ui.Column(12, Ui.Label("Display",UiTheme.Accent,18),fullscreen,new HSeparator(),Ui.Label("Sound volume",UiTheme.Accent,18),Ui.Row(10,volume,level),
            new HSeparator(),Ui.Label("Camera",UiTheme.Accent,18),edge,Ui.Text("Use WASD or the arrow keys to move the camera, the mouse wheel to zoom, and middle-mouse drag to pan.",width,UiTheme.Muted,13),
            Ui.Text("Changes apply immediately and are saved for the next time you play.",width,UiTheme.Muted,13));
    }
}
public partial class SettingsWindow : HudWindow
{
    public void Bind(GameSession session) { BuildFrame("Settings",new Vector2(590,0)); Body.AddChild(SettingsPanel.Create()); }
    protected override void Refresh() { }
}
