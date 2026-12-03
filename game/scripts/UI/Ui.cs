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
            grid.AddChild(Term(name));
            var value = Label();
            grid.AddChild(value);
            values[name] = value;
        }

        return grid;
    }

    /// <summary>
    /// A muted label for a term. If the glossary explains it, hovering shows the explanation (and the cursor turns
    /// into a help pointer so players learn they can hover).
    /// </summary>
    public static Label Term(string text, Color? color = null, int? fontSize = null)
    {
        var label = Label(text, color ?? UiTheme.Muted, fontSize);
        if (Glossary.Explain(text) is { } explanation)
        {
            Explain(label, explanation);
        }

        return label;
    }

    /// <summary>Gives any control a plain-language hover explanation.</summary>
    public static T Explain<T>(T control, string explanation)
        where T : Control
    {
        control.TooltipText = explanation;
        control.MouseFilter = Control.MouseFilterEnum.Pass;
        control.MouseDefaultCursorShape = Control.CursorShape.Help;
        return control;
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
/// A floating panel with a title bar, like the windows in Software Inc or RollerCoaster Tycoon: drag the title bar
/// to move it, the – button (or a double-click on the title) rolls it up into just its title bar where it sits, and
/// × closes it. Subclasses fill <see cref="Body"/> and refresh themselves in <see cref="Refresh"/>, which runs a few
/// times a second while the panel is open and not rolled up.
/// </summary>
public abstract partial class HudWindow : PanelContainer
{
    private double _refreshTimer;
    private Vector2 _minSize;
    private HSeparator _separator = null!;
    private Button _minimizeButton = null!;
    private bool _dragging;

    protected VBoxContainer Body { get; private set; } = null!;

    protected Label TitleLabel { get; private set; } = null!;

    /// <summary>Rolled up to its title bar.</summary>
    public bool Minimized { get; private set; }

    /// <summary>True once the player has moved or rolled it up: its spot is theirs now, not the default.</summary>
    public bool Detached { get; private set; }

    public event Action? Closed;

    /// <summary>Clicked, dragged or opened: the window manager brings it to the front.</summary>
    public event Action? Focused;

    protected void BuildFrame(string title, Vector2 minSize)
    {
        MouseFilter = MouseFilterEnum.Stop;
        _minSize = minSize;
        CustomMinimumSize = minSize;
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        AddChild(column);

        TitleLabel = Ui.Label(title, UiTheme.TextPrimary, 19);
        TitleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        TitleLabel.MouseFilter = MouseFilterEnum.Ignore;
        _minimizeButton = UiTheme.Ghost(Ui.Button("–", () => SetMinimized(!Minimized), "Roll up / down (or double-click the title)"));
        _minimizeButton.AddThemeFontSizeOverride("font_size", 20);
        var close = UiTheme.Ghost(Ui.Button("×", Close, "Close (Esc)  ·  Ctrl+X closes every window"));
        close.AddThemeFontSizeOverride("font_size", 22);

        // The title bar is the handle: drag to move, double-click to roll up.
        var bar = Ui.Row(4, TitleLabel, _minimizeButton, close);
        bar.MouseFilter = MouseFilterEnum.Stop;
        bar.MouseDefaultCursorShape = CursorShape.Move;
        bar.GuiInput += OnTitleBarInput;
        column.AddChild(bar);

        _separator = new HSeparator();
        column.AddChild(_separator);

        Body = new VBoxContainer();
        Body.AddThemeConstantOverride("separation", 6);
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(Body);
    }

    private void OnTitleBarInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true }:
                SetMinimized(!Minimized);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                _dragging = true;
                Detach();
                Focused?.Invoke();
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                _dragging = false;
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _dragging:
                MoveBy(motion.Relative);
                AcceptEvent();
                break;
        }
    }

    /// <summary>Moves the window, keeping its title bar on screen.</summary>
    private void MoveBy(Vector2 delta)
    {
        var screen = GetViewportRect().Size;
        var to = Position + delta;
        to.X = Math.Clamp(to.X, 80 - Size.X, screen.X - 80);
        to.Y = Math.Clamp(to.Y, 0, screen.Y - 50);
        Position = to;
    }

    /// <summary>
    /// From its default spot (pinned above the dock) to a plain top-left position, so moving and rolling up keep the
    /// title bar where it is.
    /// </summary>
    private void Detach()
    {
        if (Detached)
        {
            return;
        }

        var position = Position;
        var size = Size;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        GrowHorizontal = GrowDirection.End;
        GrowVertical = GrowDirection.End;
        Position = position;
        Size = size;
        Detached = true;
    }

    /// <summary>Rolls the window up to its title bar, or back down.</summary>
    public void SetMinimized(bool minimized)
    {
        if (minimized == Minimized)
        {
            return;
        }

        Detach();
        Minimized = minimized;
        Body.Visible = !minimized;
        _separator.Visible = !minimized;
        _minimizeButton.Text = minimized ? "□" : "–";
        CustomMinimumSize = minimized ? new Vector2(Size.X, 0) : _minSize;
        ResetSize();
        if (!minimized)
        {
            Refresh();
        }
    }

    public void Close()
    {
        Visible = false;
        _dragging = false;
        Closed?.Invoke();
    }

    public void Open()
    {
        Visible = true;
        Focused?.Invoke();
        if (!Minimized)
        {
            Refresh();
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || Minimized)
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