using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The UI look: flat and quiet, so the lot is what you look at (in the spirit of RimWorld and Prison Architect).
/// Dark panels with a hairline border and square-ish corners, flat buttons that only light up on hover, tabs with
/// an amber underline when active, and one strong accent for the thing that matters. Applied to the HUD root and
/// inherited by every panel; the helpers below give tabs, mode switches and primary buttons their own look.
/// </summary>
public static class UiTheme
{
    public static readonly Color PanelColor = Color.FromHtml("#1A1F27F7");
    public static readonly Color Raised = Color.FromHtml("#242B35");
    public static readonly Color Hover = Color.FromHtml("#2C3440");
    public static readonly Color PanelBorder = Color.FromHtml("#323C49");
    public static readonly Color TextPrimary = Color.FromHtml("#E8ECF1");
    public static readonly Color Muted = Color.FromHtml("#8D98A6");
    public static readonly Color Positive = Color.FromHtml("#6FCF8E");
    public static readonly Color Negative = Color.FromHtml("#EF7D6E");
    /// <summary>Yellow: middling or mixed. Together with <see cref="Positive"/> and <see cref="Negative"/> it reads as good, so-so, bad at a glance.</summary>
    public static readonly Color Mixed = Color.FromHtml("#E5C45A");
    public static readonly Color Accent = Color.FromHtml("#E8A33D");

    /// <summary>Green, yellow or red for a 0 to 1 score (a skill, a need): below a third is bad, above two thirds is good.</summary>
    public static Color Rate(double score) => score >= 0.62 ? Positive : score >= 0.34 ? Mixed : Negative;

    /// <summary>The skill as shown to the player: 1 to 5.</summary>
    public static int Stars(double skill) => Math.Clamp((int)Math.Round(skill * 5), 1, 5);

    /// <summary>A five-step bar, like "████░", for a 1 to 5 score.</summary>
    public static string Bar(int stars) => new string('█', stars) + new string('░', 5 - stars);
    public static readonly Color OnAccent = Color.FromHtml("#1A1F27");

    public static Theme Create()
    {
        var theme = new Theme();
        theme.DefaultFontSize = 15;

        var panel = Box(PanelColor, 12, 10);
        panel.BorderColor = PanelBorder;
        panel.SetBorderWidthAll(1);
        panel.SetCornerRadiusAll(3);
        theme.SetStylebox("panel", "PanelContainer", panel);
        theme.SetStylebox("panel", "PopupPanel", panel);
        theme.SetStylebox("panel", "TooltipPanel", Box(Raised, 8, 5));
        theme.SetStylebox("panel", "PopupMenu", panel);
        theme.SetStylebox("hover", "PopupMenu", Box(Hover, 8, 5));
        theme.SetColor("font_color", "PopupMenu", TextPrimary);
        theme.SetColor("font_hover_color", "PopupMenu", Colors.White);
        theme.SetColor("font_disabled_color", "PopupMenu", Muted);

        // Buttons are flat: a raised tile, lighter on hover, accent text while pressed or toggled on.
        theme.SetStylebox("normal", "Button", Box(Raised, 12, 6));
        theme.SetStylebox("hover", "Button", Box(Hover, 12, 6));
        theme.SetStylebox("pressed", "Button", Box(Hover, 12, 6));
        theme.SetStylebox("hover_pressed", "Button", Box(Hover, 12, 6));
        theme.SetStylebox("disabled", "Button", Box(Raised with { A = 0.45f }, 12, 6));
        theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
        theme.SetColor("font_color", "Button", TextPrimary);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", Accent);
        theme.SetColor("font_hover_pressed_color", "Button", Accent);
        theme.SetColor("font_disabled_color", "Button", Muted with { A = 0.5f });

        theme.SetColor("font_color", "Label", TextPrimary);
        theme.SetColor("font_color", "CheckBox", TextPrimary);
        theme.SetColor("font_hover_color", "CheckBox", Colors.White);
        theme.SetColor("font_pressed_color", "CheckBox", TextPrimary);
        theme.SetColor("font_hover_pressed_color", "CheckBox", Colors.White);
        theme.SetColor("font_disabled_color", "CheckBox", Muted with { A = 0.5f });
        theme.SetStylebox("normal", "CheckBox", new StyleBoxEmpty());
        theme.SetStylebox("hover", "CheckBox", new StyleBoxEmpty());
        theme.SetStylebox("pressed", "CheckBox", new StyleBoxEmpty());
        theme.SetStylebox("hover_pressed", "CheckBox", new StyleBoxEmpty());
        theme.SetStylebox("disabled", "CheckBox", new StyleBoxEmpty());
        theme.SetStylebox("focus", "CheckBox", new StyleBoxEmpty());
        theme.SetConstant("h_separation", "CheckBox", 8);
        theme.SetIcon("unchecked", "CheckBox", CheckBoxIcon(checkedBox: false, disabled: false));
        theme.SetIcon("checked", "CheckBox", CheckBoxIcon(checkedBox: true, disabled: false));
        theme.SetIcon("unchecked_disabled", "CheckBox", CheckBoxIcon(checkedBox: false, disabled: true));
        theme.SetIcon("checked_disabled", "CheckBox", CheckBoxIcon(checkedBox: true, disabled: true));

        var field = Color.FromHtml("#12161C");
        theme.SetStylebox("normal", "LineEdit", Box(field, 8, 4));
        theme.SetStylebox("focus", "LineEdit", Underlined(field, Accent, 8, 4));
        theme.SetColor("font_color", "LineEdit", TextPrimary);
        theme.SetColor("font_placeholder_color", "LineEdit", Muted);

        theme.SetStylebox("background", "ProgressBar", Box(field, 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Box(Accent, 0, 0));
        theme.SetColor("font_color", "ProgressBar", TextPrimary);

        theme.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = PanelBorder, Thickness = 1 });
        theme.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = PanelBorder, Thickness = 1, Vertical = true });

        // Tab strips (the Desk, the Wiki's pages) look like the dock's tabs: plain text, an amber underline on the open one.
        var tabClear = new StyleBoxFlat { BgColor = Colors.Transparent, ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 8, ContentMarginBottom = 8 };
        var tabActive = Underlined(Hover with { A = 0.35f }, Accent, 14, 8);
        tabActive.BorderWidthBottom = 3;
        theme.SetStylebox("tab_unselected", "TabContainer", tabClear);
        theme.SetStylebox("tab_disabled", "TabContainer", tabClear);
        theme.SetStylebox("tab_hovered", "TabContainer", Box(Hover with { A = 0.6f }, 14, 8));
        theme.SetStylebox("tab_selected", "TabContainer", tabActive);
        theme.SetStylebox("tab_focus", "TabContainer", new StyleBoxEmpty());
        theme.SetStylebox("panel", "TabContainer", new StyleBoxEmpty());
        theme.SetStylebox("tabbar_background", "TabContainer", new StyleBoxFlat { BgColor = Colors.Transparent });
        theme.SetColor("font_unselected_color", "TabContainer", Muted);
        theme.SetColor("font_hovered_color", "TabContainer", TextPrimary);
        theme.SetColor("font_selected_color", "TabContainer", Colors.White);
        theme.SetColor("font_disabled_color", "TabContainer", Muted with { A = 0.5f });
        theme.SetConstant("side_margin", "TabContainer", 0);

        // Lists and tables.
        theme.SetStylebox("panel", "Tree", Box(field, 4, 4));
        theme.SetStylebox("selected", "Tree", Box(Hover, 4, 2));
        theme.SetStylebox("selected_focus", "Tree", Box(Hover, 4, 2));
        theme.SetStylebox("focus", "Tree", new StyleBoxEmpty());
        theme.SetStylebox("title_button_normal", "Tree", Box(PanelColor, 6, 4));
        theme.SetStylebox("title_button_hover", "Tree", Box(Raised, 6, 4));
        theme.SetStylebox("title_button_pressed", "Tree", Box(Raised, 6, 4));
        theme.SetColor("title_button_color", "Tree", Muted);
        theme.SetColor("font_color", "Tree", TextPrimary);
        theme.SetColor("font_selected_color", "Tree", Colors.White);
        theme.SetColor("guide_color", "Tree", PanelBorder with { A = 0.5f });

        var hGrabber = SplitGrabberIcon(horizontal: true);
        var vGrabber = SplitGrabberIcon(horizontal: false);
        theme.SetIcon("grabber", "VSplitContainer", hGrabber);
        theme.SetIcon("h_grabber", "VSplitContainer", hGrabber);
        theme.SetIcon("grabber", "HSplitContainer", vGrabber);
        theme.SetIcon("v_grabber", "HSplitContainer", vGrabber);
        return theme;
    }

    public static StyleBoxFlat Box(Color color, int padX, int padY)
    {
        var box = new StyleBoxFlat
        {
            BgColor = color,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = padY,
        };
        box.SetCornerRadiusAll(3);
        return box;
    }

    private static StyleBoxFlat Underlined(Color color, Color line, int padX, int padY)
    {
        var box = Box(color, padX, padY);
        box.BorderColor = line;
        box.BorderWidthBottom = 2;
        return box;
    }

    /// <summary>A tab: plain text, a faint tile on hover, an amber underline and white text while it's the open one.</summary>
    public static T Tab<T>(T button, int padX = 14) where T : Button
    {
        var clear = new StyleBoxFlat { BgColor = Colors.Transparent, ContentMarginLeft = padX, ContentMarginRight = padX, ContentMarginTop = 8, ContentMarginBottom = 8 };
        var hover = Box(Hover with { A = 0.6f }, padX, 8);
        var active = Underlined(Hover with { A = 0.35f }, Accent, padX, 8);
        active.BorderWidthBottom = 3;
        button.AddThemeStyleboxOverride("normal", clear);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", active);
        button.AddThemeStyleboxOverride("hover_pressed", active);
        button.AddThemeColorOverride("font_color", Muted);
        button.AddThemeColorOverride("font_hover_color", TextPrimary);
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        button.ToggleMode = true;
        button.FocusMode = Control.FocusModeEnum.None;
        return button;
    }

    /// <summary>The Live/Build switch: big segments, the active one filled amber.</summary>
    public static T Mode<T>(T button) where T : Button
    {
        var normal = Box(Raised, 18, 10);
        var active = Box(Accent, 18, 10);
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", Box(Hover, 18, 10));
        button.AddThemeStyleboxOverride("pressed", active);
        button.AddThemeStyleboxOverride("hover_pressed", active);
        button.AddThemeColorOverride("font_color", Muted);
        button.AddThemeColorOverride("font_hover_color", TextPrimary);
        button.AddThemeColorOverride("font_pressed_color", OnAccent);
        button.AddThemeColorOverride("font_hover_pressed_color", OnAccent);
        button.AddThemeFontSizeOverride("font_size", 16);
        button.ToggleMode = true;
        button.FocusMode = Control.FocusModeEnum.None;
        return button;
    }

    /// <summary>The main action in a panel: filled amber.</summary>
    public static T Primary<T>(T button) where T : Button
    {
        button.AddThemeStyleboxOverride("normal", Box(Accent, 14, 7));
        button.AddThemeStyleboxOverride("hover", Box(Accent.Lightened(0.12f), 14, 7));
        button.AddThemeStyleboxOverride("pressed", Box(Accent.Darkened(0.1f), 14, 7));
        button.AddThemeStyleboxOverride("disabled", Box(Accent with { A = 0.3f }, 14, 7));
        button.AddThemeColorOverride("font_color", OnAccent);
        button.AddThemeColorOverride("font_hover_color", OnAccent);
        button.AddThemeColorOverride("font_pressed_color", OnAccent);
        button.AddThemeColorOverride("font_disabled_color", OnAccent with { A = 0.6f });
        return button;
    }

    /// <summary>A borderless text button, for small things like a close cross.</summary>
    public static T Ghost<T>(T button) where T : Button
    {
        var clear = new StyleBoxFlat { BgColor = Colors.Transparent, ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 2, ContentMarginBottom = 2 };
        button.AddThemeStyleboxOverride("normal", clear);
        button.AddThemeStyleboxOverride("hover", Box(Hover, 8, 2));
        button.AddThemeStyleboxOverride("pressed", Box(Hover, 8, 2));
        button.AddThemeColorOverride("font_color", Muted);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        return button;
    }

    /// <summary>A small upper-case section label.</summary>
    public static Label Caption(string text)
    {
        var label = Ui.Label(text.ToUpperInvariant(), Muted, 12);
        return label;
    }

    private static ImageTexture SplitGrabberIcon(bool horizontal)
    {
        int width = horizontal ? 44 : 6;
        int height = horizontal ? 6 : 44;
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        var color = PanelBorder.Lightened(0.35f);
        if (horizontal)
        {
            for (int y = 2; y <= 3; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    image.SetPixel(x, y, x == 0 || x == width - 1 ? color with { A = 0.6f } : color);
                }
            }
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 2; x <= 3; x++)
                {
                    image.SetPixel(x, y, y == 0 || y == height - 1 ? color with { A = 0.6f } : color);
                }
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    private static ImageTexture CheckBoxIcon(bool checkedBox, bool disabled)
    {
        const int size = 18;
        const float center = size * 0.5f;
        const float halfSize = 8.0f;
        const float radius = 3.0f;
        const float border = 1.75f;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var inner = new Vector2(halfSize - radius, halfSize - radius);

        Color fill = checkedBox
            ? (disabled ? Accent with { A = 0.45f } : Accent)
            : (disabled ? Color.FromHtml("#141921") with { A = 0.45f } : Color.FromHtml("#141921"));
        Color stroke = checkedBox
            ? fill
            : (disabled ? Muted with { A = 0.40f } : Color.FromHtml("#A6B4C6"));
        Color mark = disabled ? OnAccent with { A = 0.70f } : OnAccent;

        var a = new Vector2(4.6f, 9.3f);
        var b = new Vector2(7.7f, 12.4f);
        var c = new Vector2(13.4f, 5.9f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                var q = new Vector2(MathF.Abs(p.X - center) - inner.X, MathF.Abs(p.Y - center) - inner.Y);
                float d = new Vector2(MathF.Max(q.X, 0f), MathF.Max(q.Y, 0f)).Length()
                    + MathF.Min(MathF.Max(q.X, q.Y), 0f) - radius;
                float outerAlpha = Math.Clamp(0.5f - d, 0f, 1f);
                if (outerAlpha <= 0f)
                {
                    image.SetPixel(x, y, Colors.Transparent);
                    continue;
                }

                float borderMix = Math.Clamp(d + border, 0f, 1f);
                var color = fill.Lerp(stroke, borderMix);
                if (checkedBox)
                {
                    float dist = MathF.Min(SegmentDistance(p, a, b), SegmentDistance(p, b, c));
                    float checkMix = Math.Clamp(1.5f - dist, 0f, 1f);
                    color = color.Lerp(mark, checkMix);
                }

                color.A *= outerAlpha;
                image.SetPixel(x, y, color);
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return p.DistanceTo(a + ab * t);
    }
}
