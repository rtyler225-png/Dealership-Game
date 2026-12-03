using System.Globalization;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Small helpers for building placeholder UI in code.</summary>
public static class Ui
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    public static string Money(long amount) =>
        amount < 0 ? "-$" + (-amount).ToString("N0", Culture) : "$" + amount.ToString("N0", Culture);

    public static string SignedMoney(long amount) => amount > 0 ? "+" + Money(amount) : Money(amount);

    public static string Miles(int miles) => miles.ToString("N0", Culture) + " mi";

    public static Label Label(string text = "", Color? color = null, int? fontSize = null)
    {
        var label = new Label { Text = text };
        if (color is { } c)
        {
            label.Modulate = c;
        }

        if (fontSize is { } size)
        {
            label.AddThemeFontSizeOverride("font_size", size);
        }

        return label;
    }

    public static Button Button(string text, Action onPressed, string? tooltip = null)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, TooltipText = tooltip ?? string.Empty };
        button.Pressed += onPressed;
        return button;
    }

    public static HBoxContainer Row(int separation, params Control[] children)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", separation);
        foreach (var child in children)
        {
            row.AddChild(child);
        }

        return row;
    }

    public static VBoxContainer Column(int separation, params Control[] children)
    {
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", separation);
        foreach (var child in children)
        {
            column.AddChild(child);
        }

        return column;
    }

    /// <summary>A two-column grid of "name: value" labels. Returns the value labels so they can be updated.</summary>
    public static GridContainer Facts(out Dictionary<string, Label> values, params string[] names)
    {
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 2);
        values = [];
        foreach (string name in names)
        {
            grid.AddChild(Label(name, UiTheme.Muted));
            var value = Label();
            grid.AddChild(value);
            values[name] = value;
        }

        return grid;
    }

    public static Control Spacer(float height = 6) => new Control { CustomMinimumSize = new Vector2(0, height) };

    /// <summary>A spin box for dollar amounts that doesn't steal the game's keyboard shortcuts more than needed.</summary>
    public static SpinBox MoneyBox(double min, double max, double step, double value)
    {
        var box = new SpinBox
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = value,
            Prefix = "$",
            CustomMinimumSize = new Vector2(120, 0),
            SelectAllOnFocus = true,
        };
        return box;
    }
}

/// <summary>
/// A floating panel with a title bar and close button. Subclasses fill <see cref="Body"/> and refresh
/// themselves in <see cref="Refresh"/>, which runs a few times a second while the window is open.
/// </summary>
public abstract partial class HudWindow : PanelContainer
{
    private double _refreshTimer;

    protected VBoxContainer Body { get; private set; } = null!;

    protected Label TitleLabel { get; private set; } = null!;

    public event Action? Closed;

    protected void BuildFrame(string title, Vector2 minSize)
    {
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = minSize;
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        AddChild(column);

        TitleLabel = Ui.Label(title, UiTheme.TextPrimary, 19);
        TitleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var close = UiTheme.Ghost(Ui.Button("×", Close, "Close (Esc)"));
        close.AddThemeFontSizeOverride("font_size", 22);
        column.AddChild(Ui.Row(8, TitleLabel, close));
        column.AddChild(new HSeparator());

        Body = new VBoxContainer();
        Body.AddThemeConstantOverride("separation", 6);
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(Body);
    }

    public void Close()
    {
        Visible = false;
        Closed?.Invoke();
    }

    public void Open()
    {
        Visible = true;
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _refreshTimer -= delta;
        if (_refreshTimer <= 0)
        {
            _refreshTimer = 0.25;
            Refresh();
        }
    }

    protected abstract void Refresh();
}
