using System.Globalization;
using System.Runtime.CompilerServices;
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

    public static HFlowContainer WrappingRow(int separation, params Control[] children)
    {
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", separation);
        row.AddThemeConstantOverride("v_separation", separation);
        foreach (var child in children) row.AddChild(child);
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

    public static void WrapFactValues(IEnumerable<Label> values)
    {
        foreach (var value in values)
        {
            value.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            value.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            value.CustomMinimumSize = new Vector2(110, 0);
        }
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

    /// <summary>A label that wraps at the given width (for sentences in a detail panel).</summary>
    public static Label Text(string text, float width, Color? color = null, int? fontSize = null)
    {
        var label = Label(text, color, fontSize);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }

    /// <summary>
    /// The list half of a list + details screen: a few plain columns, whole-row selection. <paramref name="widths"/>
    /// gives each column's minimum width; the first column stretches.
    /// </summary>
    public static Tree List(string[] columns, int[] widths, Vector2 minSize, bool sortable = true)
    {
        var tree = new Tree
        {
            Columns = columns.Length,
            ColumnTitlesVisible = true,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = minSize with { X = minSize.X == 0 ? 0 : Math.Max(minSize.X, ListWidth(widths)) },
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.Click,
            AllowSearch = false, // type-to-find would swallow the game's letter and number keys
            ScrollHorizontalEnabled = true,
        };
        for (int i = 0; i < columns.Length; i++)
        {
            tree.SetColumnTitle(i, columns[i]);
            tree.SetColumnClipContent(i, true);
            tree.SetColumnExpand(i, i == 0);
            tree.SetColumnCustomMinimumWidth(i, widths[i]);
            tree.SetColumnTitleAlignment(i, HorizontalAlignment.Left);
        }

        if (sortable)
        {
            ListSorter.Attach(tree);
        }

        return tree;
    }

    private static readonly ConditionalWeakTable<Tree, MultiPick<string>> TableSelections = new();

    public static Tree DataList(string key, string[] titles, int[] widths, Vector2 minSize, Action columnsChanged,
        out ColumnChooser columns, int defaultColumns = int.MaxValue)
    {
        var tree = defaultColumns < titles.Length
            ? List(titles[..defaultColumns], widths[..defaultColumns], minSize)
            : List(titles, widths, minSize);
        columns = ColumnChooser.Attach(tree, key, titles, widths, columnsChanged, defaultColumns);
        TableSelections.Add(tree, new MultiPick<string>(tree, row => row.GetMetadata(0).ToString(), _ => true));
        return tree;
    }

    internal static MultiPick<string> TableSelection(Tree tree) =>
        TableSelections.TryGetValue(tree, out var selection) ? selection : throw new ArgumentException("Expected a DataList.", nameof(tree));

    public static void RestoreTableSelection(Tree tree, bool clear = false)
    {
        if (!TableSelections.TryGetValue(tree, out var selection)) return;
        if (clear) selection.Set([]);
        else selection.RestoreRows();
    }

    // The active row drives detail buttons. Multi-selection is independent of it.
    public static Action PreserveTableState(Tree tree)
    {
        var selected = tree.GetSelected()?.GetMetadata(0) ?? default;
        var position = CaptureListPosition(tree);
        return () =>
        {
            FindListRow(tree, selected)?.Select(0);
            RestoreTableSelection(tree);
            RestoreListPosition(tree, position);
        };
    }

    // For Back links only. The caller restores the page and its detail row first.
    public static Action CaptureTableReturn(Tree tree)
    {
        var restorePicks = TableSelection(tree).CaptureVisibleSelection();
        var sort = ListSorter.Capture(tree);
        var position = CaptureListPosition(tree);
        return () =>
        {
            ListSorter.Restore(tree, sort);
            restorePicks();
            RestoreListPosition(tree, position);
        };
    }

    public static void ResetTableSelections(Node parent)
    {
        foreach (var tree in parent.FindChildren("*", "Tree", true, false).OfType<Tree>())
        {
            if (!TableSelections.TryGetValue(tree, out var selection)) continue;
            tree.DeselectAll();
            selection.Set([]);
        }
    }

    // Room for the tree's frame, row indentation, and vertical scrollbar.
    public static int ListWidth(IEnumerable<int> widths) => widths.Sum() + 32;

    /// <summary>
    /// The car's name as a list shows it, short enough for a column: "'81 Maker Model", or "New Maker Model" for a
    /// factory-new one. The full name is on the car's card and in the cell's tooltip.
    /// </summary>
    public static string ShortCarName(string description, int year, bool factoryNew = false) =>
        description.StartsWith($"{year} ", StringComparison.Ordinal)
            ? (factoryNew ? "New " : $"'{year % 100:00} ") + description[(year.ToString().Length + 1)..]
            : description;

    /// <summary>The same for a car only known by its description, such as one already sold.</summary>
    public static string ShortCarName(string description) =>
        description.Length > 5 && description[4] == ' ' && int.TryParse(description.AsSpan(0, 4), out int year)
            ? ShortCarName(description, year)
            : description;

    /// <summary>Routes a right-click on a row with an integer ID to the screen's context actions.</summary>
    public static void OnRowContextClick(Tree tree, Action<int, Vector2> open)
    {
        OnRowContextClick(tree, Variant.Type.Int, (id, position) => open(id.AsInt32(), position));
    }

    public static void OnTextRowContextClick(Tree tree, Action<string, Vector2> open)
    {
        OnRowContextClick(tree, Variant.Type.String, (id, position) => open(id.AsString(), position));
    }

    private static void OnRowContextClick(Tree tree, Variant.Type keyType, Action<Variant, Vector2> open)
    {
        tree.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } click
                || tree.GetItemAtPosition(click.Position) is not { } row) return;
            var id = row.GetMetadata(0);
            if (id.VariantType != keyType) return;
            tree.AcceptEvent();
            open(id, tree.GetGlobalTransformWithCanvas() * click.Position);
        };
    }

    public static void OnContextClick(Control control, Action<Vector2> open)
    {
        control.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } click) return;
            control.AcceptEvent();
            open(click.Position);
        };
    }

    public static void OnRowDoubleClick(Tree tree, Action<Variant> activate) => OnDoubleClick(tree, position =>
    {
        if (tree.GetItemAtPosition(position) is { } row) activate(row.GetMetadata(0));
    });

    public static void OnDoubleClick(Control control, Action<Vector2> activate)
    {
        control.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true } click) return;
            control.AcceptEvent();
            activate(click.Position);
        };
    }

    public static Button ActionsButton(Action<Vector2> open)
    {
        var button = new Button { Text = "Actions ▾", TooltipText = "More actions (also available by right-clicking the row)" };
        button.Pressed += () => open(button.GetGlobalTransformWithCanvas() * new Vector2(0, button.Size.Y));
        return button;
    }

    /// <summary>
    /// Places the list next to a scrollable details pane with a draggable divider.
    /// </summary>
    public static HSplitContainer ListAndDetails(Control list, Control details, float detailsWidth, float height) =>
        ListAndDetails(list, details, detailsWidth, height, out _);

    public static HSplitContainer ListAndDetails(Control list, Control details, float detailsWidth, float height,
        out ScrollContainer scroll, float? minimumDetailsWidth = null)
    {
        float minimum = minimumDetailsWidth ?? Mathf.Round(detailsWidth * 0.72f);
        scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(minimum, height),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        details.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        AllowDetailsToWrap(details, minimum);
        scroll.AddChild(details);
        var split = SplitPanes(list, scroll, fixedPane: scroll, detailsWidth);
        var tables = details.FindChildren("*", "Tree", true, false).OfType<Tree>().ToArray();
        bool hasSplitOrTable = tables.Length > 0 || details.FindChildren("*", "VSplitContainer", true, false).Count > 0;
        if (hasSplitOrTable)
        {
            details.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        }
        if (tables.Length > 0)
        {
            // Protect a second spreadsheet without forcing a wide saved layout beyond the window.
            var pane = scroll;
            foreach (var table in tables) table.VisibilityChanged += split.QueueSort;
            split.PreSortChildren += () =>
            {
                float preferred = minimum;
                foreach (var table in tables)
                    if (table.IsVisibleInTree())
                        preferred = Math.Max(preferred, Math.Max(table.CustomMinimumSize.X, ColumnChooser.PreferredWidthFor(table)) + 16);
                float room = split.Size.X - list.GetCombinedMinimumSize().X - split.GetThemeConstant("separation");
                pane.CustomMinimumSize = new Vector2(Math.Clamp(preferred, minimum, Math.Max(minimum, room)), height);
            };
        }
        return split;
    }

    /// <summary>A two-pane vertical split whose divider resizes a table and its details pane.</summary>
    public static VSplitContainer VerticalSplit(Control top, Control bottom, float preferredBottomHeight,
        float topMinHeight = 100, float bottomMinHeight = 68)
    {
        top.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        float topMin = Math.Min(top.CustomMinimumSize.Y > 0 ? top.CustomMinimumSize.Y : topMinHeight, topMinHeight);
        top.CustomMinimumSize = top.CustomMinimumSize with { Y = topMin };

        Control bottomPane;
        if (bottom is ScrollContainer existing)
        {
            existing.CustomMinimumSize = new Vector2(existing.CustomMinimumSize.X, bottomMinHeight);
            existing.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            existing.SizeFlagsVertical = Control.SizeFlags.Fill;
            bottomPane = existing;
        }
        else
        {
            var scroll = new ScrollContainer
            {
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
                CustomMinimumSize = new Vector2(0, bottomMinHeight),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.Fill,
            };
            bottom.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            scroll.AddChild(bottom);
            bottomPane = scroll;
        }

        var split = new VSplitContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        split.AddThemeConstantOverride("separation", 10);
        split.AddThemeConstantOverride("autohide", 0);
        split.AddChild(top);
        split.AddChild(bottomPane);
        split.SplitOffsets = [-Mathf.RoundToInt(preferredBottomHeight)];
        foreach (var dragArea in split.GetDragAreaControls())
            dragArea.TooltipText = "Drag vertically to resize";
        return split;
    }

    /// <summary>A drag bar beneath a table or chart to adjust its height. Double-click to reset.</summary>
    public static Control VerticalResizeGrip(Control target, float minHeight = 96, float maxHeight = 900)
    {
        float defaultHeight = Math.Max(minHeight, target.CustomMinimumSize.Y);
        bool hovered = false;
        bool dragging = false;
        float dragHeight = defaultHeight;

        var grip = new Control
        {
            Name = "VerticalResizeGrip",
            CustomMinimumSize = new Vector2(0, 10),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.Vsize,
            TooltipText = "Drag vertically to resize · Double-click to reset",
        };
        grip.Draw += () =>
        {
            float barWidth = Math.Min(44f, grip.Size.X);
            float startX = (grip.Size.X - barWidth) * 0.5f;
            float y = grip.Size.Y * 0.5f;
            Color color = dragging || hovered ? UiTheme.Accent : UiTheme.PanelBorder.Lightened(0.35f);
            grip.DrawLine(new Vector2(startX, y), new Vector2(startX + barWidth, y), color, 2f, true);
        };
        grip.MouseEntered += () => { hovered = true; grip.QueueRedraw(); };
        grip.MouseExited += () => { hovered = false; grip.QueueRedraw(); };
        grip.GuiInput += input =>
        {
            switch (input)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: true }:
                    target.CustomMinimumSize = target.CustomMinimumSize with { Y = defaultHeight };
                    dragging = false;
                    grip.AcceptEvent();
                    grip.QueueRedraw();
                    break;
                case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                    dragging = true;
                    dragHeight = Math.Max(target.Size.Y, target.CustomMinimumSize.Y);
                    grip.AcceptEvent();
                    grip.QueueRedraw();
                    break;
                case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                    dragging = false;
                    grip.AcceptEvent();
                    grip.QueueRedraw();
                    break;
                case InputEventMouseMotion motion when dragging:
                    dragHeight = Math.Clamp(dragHeight + motion.Relative.Y, minHeight, maxHeight);
                    target.CustomMinimumSize = target.CustomMinimumSize with { Y = dragHeight };
                    grip.AcceptEvent();
                    break;
            }
        };
        return grip;
    }

    private static void AllowDetailsToWrap(Control control, float paneMinimum)
    {
        if (control is Label { AutowrapMode: not TextServer.AutowrapMode.Off } label
            && label.CustomMinimumSize.X > paneMinimum / 2)
        {
            label.CustomMinimumSize = label.CustomMinimumSize with { X = paneMinimum / 2 };
        }
        foreach (var child in control.GetChildren().OfType<Control>())
            AllowDetailsToWrap(child, paneMinimum);
    }

    private const string DraggedSplitMeta = "player_resized_split";

    internal static bool SplitHasBeenDragged(HSplitContainer split) => split.HasMeta(DraggedSplitMeta);

    /// <summary>A two-pane layout whose divider stops at the panes' minimum sizes.</summary>
    public static HSplitContainer SplitPanes(Control left, Control right, Control fixedPane, float preferredWidth)
    {
        left.SizeFlagsHorizontal = left == fixedPane ? Control.SizeFlags.Fill : Control.SizeFlags.ExpandFill;
        right.SizeFlagsHorizontal = right == fixedPane ? Control.SizeFlags.Fill : Control.SizeFlags.ExpandFill;
        var split = new HSplitContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 10);
        split.AddThemeConstantOverride("autohide", 0);
        split.AddChild(left);
        split.AddChild(right);
        split.SplitOffsets = [Mathf.RoundToInt(left == fixedPane ? preferredWidth : -preferredWidth)];
        split.Dragged += _ => split.SetMeta(DraggedSplitMeta, true);
        foreach (var dragArea in split.GetDragAreaControls())
            dragArea.TooltipText = "Drag to resize the panels";
        return split;
    }

    public static void RestoreListScroll(Tree tree, float scroll) => Callable.From(() =>
    {
        if (!GodotObject.IsInstanceValid(tree) || !tree.IsInsideTree()) return;
        SetListScroll(tree, scroll);
    }).CallDeferred();

    public readonly record struct ListPosition(Variant Anchor, float Offset, float Scroll);

    /// <summary>Keep the first visible row at the same position when the rows above it change.</summary>
    public static ListPosition CaptureListPosition(Tree tree)
    {
        float scroll = tree.GetScroll().Y;
        var first = tree.GetRoot()?.GetFirstChild();
        if (scroll <= 0 || first is null) return new(default, 0, scroll);

        float top = tree.GetItemAreaRect(first, 0).Position.Y + scroll;
        for (var row = first; row is not null; row = row.GetNext())
        {
            var rect = tree.GetItemAreaRect(row, 0);
            if (rect.End.Y > top) return new(row.GetMetadata(0), rect.Position.Y, scroll);
        }
        return new(default, 0, scroll);
    }

    public static void RestoreListPosition(Tree tree, ListPosition position) => Callable.From(() =>
    {
        if (!GodotObject.IsInstanceValid(tree) || !tree.IsInsideTree()) return;

        var row = FindListRow(tree, position.Anchor);
        float scroll = row is null ? position.Scroll
            : tree.GetScroll().Y + tree.GetItemAreaRect(row, 0).Position.Y - position.Offset;
        SetListScroll(tree, scroll);
    }).CallDeferred();

    public static void RevealListRow(Tree tree, Variant key) => Callable.From(() =>
    {
        if (GodotObject.IsInstanceValid(tree) && tree.IsInsideTree() && FindListRow(tree, key) is { } row)
            tree.ScrollToItem(row);
    }).CallDeferred();

    private static TreeItem? FindListRow(Tree tree, Variant key)
    {
        if (key.VariantType == Variant.Type.Nil) return null;
        for (var row = tree.GetRoot()?.GetFirstChild(); row is not null; row = row.GetNext())
        {
            var id = row.GetMetadata(0);
            if (id.VariantType != key.VariantType) continue;
            // Rebuilding a Tree creates fresh native strings for the same database IDs.
            if (id.VariantType == Variant.Type.String ? id.AsString() == key.AsString() : id.Equals(key))
                return row;
        }
        return null;
    }

    private static void SetListScroll(Tree tree, float scroll)
    {
        if (tree.GetChildren(includeInternal: true).OfType<VScrollBar>().FirstOrDefault() is { } bar)
            bar.Value = scroll;
    }

    public static void RestoreDetailScroll(ScrollContainer scroll, int position) => Callable.From(() =>
    {
        if (GodotObject.IsInstanceValid(scroll) && scroll.IsInsideTree()) scroll.ScrollVertical = position;
    }).CallDeferred();

    /// <summary>
    /// A collapsible section: a header you click to open or close it ("▸ Title" / "▾ Title"), then its contents.
    /// Used for everything past the essentials, so the first look stays short.
    /// </summary>
    public static VBoxContainer Section(string title, bool open, out VBoxContainer body, string? tooltip = null)
    {
        var content = Column(6);
        content.Visible = open;
        var header = UiTheme.Ghost(Button(string.Empty, () => { }, tooltip));
        header.Alignment = HorizontalAlignment.Left;
        header.AddThemeColorOverride("font_color", UiTheme.TextPrimary);
        void Apply() => header.Text = (content.Visible ? "▾  " : "▸  ") + title;
        header.Pressed += () =>
        {
            content.Visible = !content.Visible;
            Apply();
        };
        Apply();
        body = content;
        return Column(2, header, content);
    }

    /// <summary>A highlighted box for the one thing that matters most right now (a suggested next step, a result).</summary>
    public static PanelContainer Callout(Control content, Color border)
    {
        var panel = new PanelContainer();
        var style = UiTheme.Box(UiTheme.Raised, 10, 8);
        style.BorderColor = border;
        style.BorderWidthLeft = 3;
        panel.AddThemeStyleboxOverride("panel", style);
        panel.AddChild(content);
        return panel;
    }

    /// <summary>
    /// Turns a button on or off, and says why: enabled, hovering shows what it does; disabled, hovering shows why
    /// not (a greyed-out button with no reason is a dead end for a new player).
    /// </summary>
    public static void Allow(Button button, string? whyNot, string whatItDoes)
    {
        button.Disabled = whyNot is not null;
        button.TooltipText = whyNot ?? whatItDoes;
    }

    /// <summary>A spin box for dollar amounts that doesn't steal the game's keyboard shortcuts more than needed.</summary>
    public static SpinBox MoneyBox(double min, double max, double value, bool allowGreater = true)
    {
        var box = new NumberBox
        {
            MinValue = min,
            MaxValue = max,
            AllowGreater = allowGreater,
            Value = value,
            Prefix = "$",
            CustomMinimumSize = new Vector2(120, 0),
            SelectAllOnFocus = true,
        };
        return box;
    }
}

/// <summary>A numeric field with consistent pointer and keyboard increments.</summary>
public partial class NumberBox : SpinBox
{
    public NumberBox()
    {
        Step = 1;
        CustomArrowStep = 1;
        CustomArrowRound = false;
        GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click)
                CustomArrowStep = Increment(click.ShiftPressed);
        };
        GetLineEdit().GuiInput += input =>
        {
            if (!Editable || input is not InputEventKey
                { Pressed: true, CtrlPressed: false, AltPressed: false, MetaPressed: false, Keycode: Key.Up or Key.Down } key) return;
            double step = Increment(key.ShiftPressed);
            Value += key.Keycode == Key.Up ? step : -step;
            GetLineEdit().AcceptEvent();
        };
    }

    private static double Increment(bool shift) => shift ? 5 : 1;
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
    private static readonly Vector2 ResizeMinimum = new(300, 140);
    private Vector2 _defaultMinimum;
    private Vector2 _expandedSize;
    private Vector2? _preferredSize;
    private Vector2 _unclampedSize;
    private ScrollContainer _bodyViewport = null!;
    private Control _resizeGrip = null!;
    private HSeparator _separator = null!;
    private Button _minimizeButton = null!;
    private Button _returnButton = null!;
    private Action? _return;
    private bool _dragging;
    private bool _resizing;

    protected VBoxContainer Body { get; private set; } = null!;

    protected Label TitleLabel { get; private set; } = null!;

    /// <summary>Rolled up to its title bar.</summary>
    public bool Minimized { get; private set; }

    /// <summary>True once the player has moved or rolled it up: its spot is theirs now, not the default.</summary>
    public bool Detached { get; private set; }

    public event Action? Closed;

    /// <summary>Clicked, dragged or opened: the window manager brings it to the front.</summary>
    public event Action? Focused;

    internal Func<bool> IsFrontmost { get; set; } = () => true;

    protected virtual float ExtraOpeningWidth => 0;

    protected void BuildFrame(string title, Vector2 minSize)
    {
        MouseFilter = MouseFilterEnum.Stop;
        _defaultMinimum = minSize;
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
        _returnButton = UiTheme.Ghost(new Button { Visible = false });
        _returnButton.Pressed += () => _return?.Invoke();
        var bar = Ui.Row(4, TitleLabel, _returnButton, _minimizeButton, close);
        bar.MouseFilter = MouseFilterEnum.Stop;
        bar.MouseDefaultCursorShape = CursorShape.Move;
        bar.GuiInput += OnTitleBarInput;
        column.AddChild(bar);

        _separator = new HSeparator();
        column.AddChild(_separator);

        Body = new VBoxContainer();
        Body.AddThemeConstantOverride("separation", 6);
        Body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        _bodyViewport = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _bodyViewport.AddChild(Body);
        column.AddChild(_bodyViewport);

        _resizeGrip = new Control
        {
            Name = "ResizeGrip",
            CustomMinimumSize = new Vector2(20, 12),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.Fdiagsize,
            TooltipText = "Drag to resize",
        };
        _resizeGrip.Draw += () =>
        {
            var corner = _resizeGrip.Size - new Vector2(2, 2);
            for (int length = 3; length <= 11; length += 4)
                _resizeGrip.DrawLine(corner - new Vector2(length, 0), corner - new Vector2(0, length), UiTheme.Muted, 1f, true);
        };
        _resizeGrip.GuiInput += OnResizeInput;
        column.AddChild(_resizeGrip);
    }

    public void SetReturnLink(string label, Action? goBack)
    {
        _return = goBack;
        _returnButton.Text = label;
        _returnButton.Visible = goBack is not null;
    }

    public virtual Action CaptureReturn(int? sourceRow) => () => { };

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

    private void OnResizeInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                Detach();
                EnableBodyScroll();
                _resizing = true;
                Focused?.Invoke();
                _resizeGrip.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                _resizing = false;
                _resizeGrip.AcceptEvent();
                break;
            case InputEventMouseMotion motion when _resizing:
                Vector2 desired = Size + motion.Relative;
                FitResizedPanel(desired);
                _preferredSize = Size;
                _resizeGrip.AcceptEvent();
                break;
        }
    }

    private bool BodyScrollEnabled => _bodyViewport.VerticalScrollMode == ScrollContainer.ScrollMode.Auto;

    private void EnableBodyScroll()
    {
        _bodyViewport.HorizontalScrollMode = ScrollContainer.ScrollMode.Auto;
        _bodyViewport.VerticalScrollMode = ScrollContainer.ScrollMode.Auto;
        CustomMinimumSize = ResizeMinimum;
    }

    private void FitResizedPanel(Vector2 desired)
    {
        var margin = new Vector2(8, 8);
        var bottomRight = GetViewportRect().Size - new Vector2(8, Hud.DockHeight + 8);
        var minimum = GetCombinedMinimumSize();
        Size = desired.Clamp(minimum, (bottomRight - margin).Max(minimum));
        Position = Position.Clamp(margin, (bottomRight - Size).Max(margin));
    }

    internal void FitAfterViewportChange()
    {
        var viewport = GetViewportRect().Size;
        var limit = viewport - new Vector2(16, Hud.DockHeight + 16);
        if (Minimized)
        {
            CustomMinimumSize = new Vector2(Math.Min(_expandedSize.X, limit.X), 0);
            ResetSize();
            Position = Position.Clamp(Vector2.Zero, (limit - Size).Max(Vector2.Zero));
            return;
        }

        var minSize = GetCombinedMinimumSize();
        bool tooBig = Size.X > limit.X || Size.Y > limit.Y || minSize.X > limit.X || minSize.Y > limit.Y;
        if (BodyScrollEnabled || tooBig)
        {
            Detach();
            EnableBodyScroll();
            // A temporary viewport limit must not become the player's preferred window size.
            _unclampedSize = _unclampedSize.Max(Size);
            FitResizedPanel(_preferredSize ?? _unclampedSize);
            return;
        }

        if (Detached)
        {
            Position = Position.Clamp(Vector2.Zero, (limit - Size).Max(Vector2.Zero));
            return;
        }

        if (Position.X < 8 || Position.Y < 8 || Position.X + Size.X > viewport.X - 8 || Position.Y + Size.Y > viewport.Y - Hud.DockHeight - 8)
        {
            Detach();
            FitResizedPanel(Size);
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
        if (minimized) _expandedSize = Size;
        Minimized = minimized;
        _resizing = false;
        _bodyViewport.Visible = !minimized;
        _resizeGrip.Visible = !minimized;
        _separator.Visible = !minimized;
        _minimizeButton.Text = minimized ? "□" : "–";
        CustomMinimumSize = minimized ? new Vector2(Math.Min(Size.X, GetViewportRect().Size.X), 0)
            : BodyScrollEnabled ? ResizeMinimum : _defaultMinimum;
        if (minimized) ResetSize();
        else Size = _expandedSize;
        if (!minimized)
        {
            Refresh();
            FitAfterViewportChange();
        }
    }

    public void Close()
    {
        Visible = false;
        _dragging = false;
        _resizing = false;
        Closed?.Invoke();
    }

    public void Open()
    {
        Visible = true;
        Focused?.Invoke();
        if (Minimized) SetMinimized(false);
        else Refresh();
        float extraWidth = ExtraOpeningWidth;
        if (_preferredSize is null && extraWidth > 0)
        {
            float desiredWidth = Math.Max(Size.X, _defaultMinimum.X + extraWidth);
            Size = Size with { X = Math.Min(desiredWidth, GetViewportRect().Size.X - 20) };
        }
        FitVisibleTableColumns();
    }

    protected void FitVisibleTableColumns() => Callable.From(() =>
    {
        if (!GodotObject.IsInstanceValid(this) || !IsVisibleInTree() || Minimized || _preferredSize is not null) return;

        float shortfall = TableWidthShortfall(Body);
        float maxWidth = GetViewportRect().Size.X - 16;
        float width = Math.Min(Size.X + shortfall, maxWidth);
        if (width <= Size.X + 1) return;
        Size = Size with { X = width };
        FitAfterViewportChange();
    }).CallDeferred();

    private static float TableWidthShortfall(Control control)
    {
        if (!control.IsVisibleInTree()) return 0;
        if (control is HSplitContainer split)
        {
            if (Ui.SplitHasBeenDragged(split)) return 0;
            var panes = split.GetChildren().OfType<Control>().Where(c => c.Visible).ToArray();
            if (panes.Length == 2)
            {
                float left = TableWidthShortfall(panes[0]);
                float right = TableWidthShortfall(panes[1]);
                // Money and Trading history also put tables in the fixed details pane.
                // Growing the window alone only gives the extra space to the left pane.
                if (right > 0 && panes[1] is ScrollContainer && panes[1].SizeFlagsHorizontal == SizeFlags.Fill)
                    split.SplitOffsets = [-Mathf.CeilToInt(panes[1].Size.X + right)];
                return left + right;
            }
        }
        if (control is Tree tree)
            return Math.Max(0, ColumnChooser.PreferredWidthFor(tree) - tree.Size.X);

        float shortfall = 0;
        foreach (var child in control.GetChildren().OfType<Control>())
            shortfall = Math.Max(shortfall, TableWidthShortfall(child));
        return shortfall;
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
