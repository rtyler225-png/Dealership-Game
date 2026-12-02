using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The UI look, ported from the Gemini Edition: dark slate panels with a thin border and a soft shadow,
/// bordered buttons that light up amber, and matching inputs, progress bars and separators.
/// Applied to the HUD root and inherited by every window.
/// </summary>
public static class UiTheme
{
    public static readonly Color PanelColor = Color.FromHtml("#151B23F0");
    public static readonly Color PanelBorder = Color.FromHtml("#334155");
    public static readonly Color ButtonNormal = Color.FromHtml("#222B38");
    public static readonly Color ButtonHover = Color.FromHtml("#2E3B4E");
    public static readonly Color ButtonPressed = Color.FromHtml("#19202B");
    public static readonly Color TextPrimary = Color.FromHtml("#F1F5F9");
    public static readonly Color Positive = Color.FromHtml("#3DDC84");
    public static readonly Color Negative = new(0.95f, 0.55f, 0.5f);
    public static readonly Color Muted = Color.FromHtml("#94A3B8");
    public static readonly Color Accent = Color.FromHtml("#E09F3E");

    public static Theme Create()
    {
        var theme = new Theme();

        var panel = Box(PanelColor, 10, 6);
        panel.BorderColor = PanelBorder;
        panel.SetBorderWidthAll(1);
        panel.SetCornerRadiusAll(6);
        panel.ShadowColor = new Color(0, 0, 0, 0.35f);
        panel.ShadowSize = 6;
        theme.SetStylebox("panel", "PanelContainer", panel);
        theme.SetStylebox("panel", "PopupPanel", Bordered(PanelColor, PanelBorder, 12, 10, 6));

        theme.SetStylebox("normal", "Button", Bordered(ButtonNormal, PanelBorder, 10, 5, 5));
        theme.SetStylebox("hover", "Button", Bordered(ButtonHover, Accent with { A = 0.7f }, 10, 5, 5));
        theme.SetStylebox("pressed", "Button", Bordered(ButtonPressed, Accent, 10, 5, 5));
        theme.SetStylebox("hover_pressed", "Button", Bordered(ButtonPressed, Accent, 10, 5, 5));
        theme.SetStylebox("disabled", "Button", Bordered(Color.FromHtml("#1A1F28"), PanelBorder with { A = 0.45f }, 10, 5, 5));
        theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
        theme.SetColor("font_color", "Button", TextPrimary);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", Accent);
        theme.SetColor("font_hover_pressed_color", "Button", Accent);
        theme.SetColor("font_disabled_color", "Button", Muted with { A = 0.5f });

        theme.SetColor("font_color", "Label", TextPrimary);

        var field = Color.FromHtml("#0E131A");
        theme.SetStylebox("normal", "LineEdit", Bordered(field, PanelBorder, 8, 4, 4));
        theme.SetStylebox("focus", "LineEdit", Bordered(field, Accent, 8, 4, 4));
        theme.SetColor("font_color", "LineEdit", TextPrimary);
        theme.SetColor("font_placeholder_color", "LineEdit", Muted);

        theme.SetStylebox("background", "ProgressBar", Bordered(Color.FromHtml("#0F141B"), PanelBorder, 0, 0, 4));
        theme.SetStylebox("fill", "ProgressBar", Bordered(Accent, Accent.Lightened(0.15f), 0, 0, 4));
        theme.SetColor("font_color", "ProgressBar", TextPrimary);

        theme.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = PanelBorder with { A = 0.7f }, Thickness = 1 });
        theme.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = PanelBorder with { A = 0.7f }, Thickness = 1, Vertical = true });

        theme.SetStylebox("panel", "TooltipPanel", Bordered(PanelColor, PanelBorder, 8, 5, 4));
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

    private static StyleBoxFlat Bordered(Color color, Color border, int padX, int padY, int radius)
    {
        var box = Box(color, padX, padY);
        box.BorderColor = border;
        box.SetBorderWidthAll(1);
        box.SetCornerRadiusAll(radius);
        return box;
    }
}
