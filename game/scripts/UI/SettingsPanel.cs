using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

public static class SettingsPanel
{
    public static Control Create(Window window, float width = 520)
    {
        var fullscreen = new CheckBox { Text = "Fullscreen", FocusMode = Control.FocusModeEnum.None };
        var resolution = new OptionButton { Name = "WindowResolution", FocusMode = Control.FocusModeEnum.None };
        var scale = new OptionButton { Name = "GameScale", FocusMode = Control.FocusModeEnum.None };
        var displayInfo = Ui.Text(string.Empty, width, UiTheme.Muted, 13);
        resolution.AddItem("Default window size");
        foreach (var size in GameSettings.Resolutions) resolution.AddItem($"{size.X} × {size.Y}");
        foreach (int percent in GameSettings.ScaleOptions) scale.AddItem($"{percent}%", percent);
        fullscreen.Toggled += value => GameSettings.SetFullscreen(window, value);
        resolution.ItemSelected += i => GameSettings.SetResolution(window, i == 0 ? Vector2I.Zero : GameSettings.Resolutions[(int)i - 1]);
        scale.ItemSelected += i => GameSettings.SetScale(window, scale.GetItemId((int)i));

        var edge = new CheckBox { Text = "Pan when the mouse touches the window edge", FocusMode = Control.FocusModeEnum.None };
        edge.Toggled += value => GameSettings.EdgePan = value;
        var volume = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, CustomMinimumSize = new Vector2(width - 80, 28) };
        var level = Ui.Label();
        volume.ValueChanged += value => GameSettings.MasterVolume = value / 100;
        var panel = Ui.Column(10,
            Ui.Label("Display", UiTheme.Accent, 18), fullscreen,
            Ui.Row(10, Ui.Term("Window resolution"), resolution),
            Ui.Row(10, Ui.Term("Game and UI scale"), scale), displayInfo,
            new HSeparator(), Ui.Label("Sound volume", UiTheme.Accent, 18), Ui.Row(10, volume, level),
            new HSeparator(), Ui.Label("Camera", UiTheme.Accent, 18), edge);

        void Update()
        {
            fullscreen.SetPressedNoSignal(GameSettings.Fullscreen);
            edge.SetPressedNoSignal(GameSettings.EdgePan);
            resolution.Select(Array.IndexOf(GameSettings.Resolutions.ToArray(), GameSettings.Resolution) + 1);
            resolution.Disabled = GameSettings.Fullscreen;
            scale.Select(scale.GetItemIndex(GameSettings.ScalePercent));
            volume.SetValueNoSignal(GameSettings.MasterVolume * 100);
            level.Text = $"{volume.Value:0}%";
            var size = window.Size;
            string actual = $"{size.X} × {size.Y}";
            displayInfo.Text = GameSettings.Fullscreen ? $"Fullscreen uses the monitor’s native resolution. Current size {actual}."
                : $"Current window {actual}. Larger presets are fitted to the available desktop space.";
        }

        panel.TreeEntered += () => { GameSettings.Changed += Update; window.SizeChanged += Update; Update(); };
        panel.TreeExiting += () => { GameSettings.Changed -= Update; window.SizeChanged -= Update; };
        return panel;
    }
}

public partial class SettingsWindow : HudWindow
{
    public void Bind(Window window)
    {
        BuildFrame("Settings", new Vector2(590, 0));
        Body.AddChild(SettingsPanel.Create(window));
    }

    protected override void Refresh() { }
}
