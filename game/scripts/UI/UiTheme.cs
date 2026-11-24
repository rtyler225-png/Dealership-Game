using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>The placeholder UI look: dark translucent panels with padding. Applied to the HUD root and inherited.</summary>
public static class UiTheme
{
    public static readonly Color PanelColor = new(0.11f, 0.12f, 0.14f, 0.92f);
    public static readonly Color Positive = new(0.55f, 0.9f, 0.55f);
    public static readonly Color Negative = new(0.95f, 0.55f, 0.5f);
    public static readonly Color Muted = new(0.7f, 0.72f, 0.75f);
    public static readonly Color Accent = new(1f, 0.78f, 0.3f);

    public static Theme Create()
    {
        var theme = new Theme();
        theme.SetStylebox("panel", "PanelContainer", Box(PanelColor, 10, 6));
        theme.SetStylebox("panel", "PopupPanel", Box(PanelColor, 12, 10));
        return theme;
    }

    public static StyleBoxFlat Box(Color color, int padX, int padY) => new()
    {
        BgColor = color,
        ContentMarginLeft = padX,
        ContentMarginRight = padX,
        ContentMarginTop = padY,
        ContentMarginBottom = padY,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
    };
}
