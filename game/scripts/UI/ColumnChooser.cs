using System.Runtime.CompilerServices;
using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Lets the player choose which columns a list shows: right-click any column title for a menu of every column the
/// list can show, tick the ones you want. The first column is always there. The choice is remembered between
/// sessions (user://columns.cfg), along with widths and ordering set by dragging the headers.
/// </summary>
public sealed class ColumnChooser
{
    private const string Path = "user://columns.cfg";
    private const int MinWidth = 56, MaxWidth = 1200, DragThreshold = 4, ResizeGrip = 6;
    private static readonly ConditionalWeakTable<Tree, ColumnChooser> Attached = new();

    /// <summary>A column the list can show. <paramref name="ByValue"/> sorts it by the number in the row's metadata.</summary>
    public sealed record Def(string Title, int Width, bool Default = true, string? Tip = null, bool ByValue = false, bool Wrap = false);

    /// <summary>Set once by the HUD: how to open the shared context menu.</summary>
    public static Action<Vector2, IReadOnlyList<ContextOption>>? OpenMenu { get; set; }

    private readonly Tree _tree;
    private string _key;
    private IReadOnlyList<Def> _defs;
    private int _expandColumn;
    private readonly Action _changed;
    private readonly List<Def> _shown = [];
    private readonly HashSet<string> _chosen = [];
    private readonly Dictionary<string, int> _widths = [];
    private readonly Dictionary<string, string> _displayTitles = [];
    private readonly List<string> _order = [];
    private readonly ColorRect _dropMarker;
    private int _dragColumn = -1, _startWidth;
    private float _startX;
    private bool _fromEdge, _dragging;

    private ColumnChooser(Tree tree, string key, IReadOnlyList<Def> defs, Action changed)
    {
        _tree = tree;
        _key = key;
        _defs = defs;
        _changed = changed;
        _dropMarker = new ColorRect { Color = UiTheme.Accent, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _tree.AddChild(_dropMarker);
    }

    /// <summary>
    /// Takes over <paramref name="tree"/>'s columns (made by <see cref="Ui.List"/> with the first column only is fine).
    /// <paramref name="changed"/> runs when the player shows or hides a column, so the window can refill its rows.
    /// </summary>
    public static ColumnChooser Attach(Tree tree, string key, IReadOnlyList<Def> defs, Action changed)
    {
        var chooser = new ColumnChooser(tree, key, defs, changed);
        Attached.Add(tree, chooser);
        chooser.LoadChoice();
        chooser.Apply();
        tree.GuiInput += chooser.ResizeOnDrag;
        tree.VisibilityChanged += () => { if (!tree.IsVisibleInTree()) chooser.FinishDrag(); };
        tree.ColumnTitleClicked += (column, button) =>
        {
            if (button == (long)MouseButton.Right) chooser.OpenColumnMenu(tree.GetGlobalMousePosition());
        };
        tree.TooltipText = "Ctrl+A selects rows. Drag a header to move it, or drag its edge to resize. Right-click a header to choose columns.";
        return chooser;
    }

    public static ColumnChooser Attach(Tree tree, string key, string[] titles, int[] widths, Action changed, int defaultColumns = int.MaxValue) =>
        Attach(tree, key, Definitions(titles, widths, defaultColumns), changed);

    public void SetLayout(string key, string[] titles, int[] widths, int expandColumn = 0, int defaultColumns = int.MaxValue)
    {
        if (_key == key) return;
        FinishDrag();
        _key = key;
        _defs = Definitions(titles, widths, defaultColumns);
        _expandColumn = expandColumn;
        _chosen.Clear();
        _widths.Clear();
        _order.Clear();
        _displayTitles.Clear();
        LoadChoice();
        Apply();
    }

    private static Def[] Definitions(string[] titles, int[] widths, int defaultColumns = int.MaxValue) =>
        titles.Select((title, index) => new Def(title, widths[index], Default: index < defaultColumns)).ToArray();

    /// <summary>Changes whenever the shown columns change (not when a sort arrow comes and goes).</summary>
    public string Signature => string.Join(',', _shown.Select(d => d.Title));

    public int PreferredWidth => Ui.ListWidth(_shown.Select(d => _widths.GetValueOrDefault(d.Title, d.Width)));

    internal static int PreferredWidthFor(Tree tree) => Attached.TryGetValue(tree, out var chooser) ? chooser.PreferredWidth : 0;

    public bool Shown(string title) => _shown.Any(d => d.Title == title);

    /// <summary>The column's place in the list now, or -1 when it is hidden.</summary>
    public int Slot(string title) => _shown.FindIndex(d => d.Title == title);

    public int Slot(int column) => Slot(_defs[column].Title);

    /// <summary>Updates a changing display title without changing its saved column preference key.</summary>
    public void SetDisplayTitle(int column, string title)
    {
        string key = _defs[column].Title;
        if (DisplayTitle(key) == title) return;
        _displayTitles[key] = title;
        int slot = Slot(key);
        if (slot >= 0) _tree.SetColumnTitle(slot, title);
    }

    private string DisplayTitle(string key) => _displayTitles.GetValueOrDefault(key, key);

    public int LogicalColumn(int slot)
    {
        var def = _shown[slot];
        for (int i = 0; i < _defs.Count; i++)
            if (_defs[i] == def) return i;
        throw new InvalidOperationException("Visible column is missing from the table layout.");
    }

    public void Set(TreeItem item, int column, string text, Color? color = null, string? tip = null, Variant? sortValue = null) =>
        Set(item, _defs[column].Title, text, color, tip, sortValue);

    public void Tooltip(TreeItem item, int column, string text)
    {
        int slot = Slot(column);
        if (slot >= 0) item.SetTooltipText(slot, text);
    }

    public void SortValue(TreeItem item, int column, Variant value)
    {
        int slot = Slot(column);
        if (slot >= 0) item.SetMeta($"sort_value_{slot}", value);
    }

    public void Wrap(TreeItem item, int column)
    {
        int slot = Slot(column);
        if (slot >= 0) item.SetAutowrapMode(slot, TextServer.AutowrapMode.WordSmart);
    }

    /// <summary>Fills one cell. Nothing happens when that column is hidden.</summary>
    public void Set(TreeItem item, string title, string text, Color? color = null, string? tip = null, Variant? sortValue = null)
    {
        int slot = Slot(title);
        if (slot < 0) return;
        item.SetText(slot, text);
        if (_shown[slot].Wrap) item.SetAutowrapMode(slot, TextServer.AutowrapMode.WordSmart);
        if (color is { } c) item.SetCustomColor(slot, c);
        if (tip is not null) item.SetTooltipText(slot, tip);
        string sortKey = $"sort_value_{slot}";
        if (sortValue is { } value) item.SetMeta(sortKey, value);
        else if (item.HasMeta(sortKey)) item.RemoveMeta(sortKey);
    }

    private void Apply()
    {
        _shown.Clear();
        foreach (string title in _order)
        {
            if (title == _defs[0].Title || _chosen.Contains(title)) _shown.Add(_defs.First(d => d.Title == title));
        }

        _tree.Clear();
        _tree.Columns = _shown.Count;
        foreach (var meta in _tree.GetMetaList().Where(m => m.ToString().StartsWith("sort_value_", StringComparison.Ordinal))) _tree.RemoveMeta(meta);
        for (int i = 0; i < _shown.Count; i++)
        {
            var def = _shown[i];
            _tree.SetColumnTitle(i, DisplayTitle(def.Title));
            _tree.SetColumnClipContent(i, true);
            _tree.SetColumnExpand(i, def == _defs[_expandColumn] && !_widths.ContainsKey(def.Title));
            _tree.SetColumnCustomMinimumWidth(i, _widths.GetValueOrDefault(def.Title, def.Width));
            _tree.SetColumnTitleAlignment(i, HorizontalAlignment.Left);
            string gesture = "Drag the title to move this column, or its edge to resize it.";
            _tree.SetColumnTitleTooltipText(i, def.Tip is null ? gesture : $"{def.Tip} {gesture}");
            if (def.ByValue) ListSorter.SortByValue(_tree, i);
        }

        ListSorter.Restore(_tree, ListSorter.Capture(_tree));
    }

    private static float HeaderBottom(Tree tree) =>
        tree.GetRoot() is { } root ? tree.GetItemAreaRect(root).Position.Y : 0f;

    private static float HeaderX(Tree tree, float localX)
    {
        float x = tree.IsLayoutRtl() ? tree.Size.X - localX : localX;
        return x + tree.GetScroll().X - tree.GetThemeStylebox("panel").GetMargin(Side.Left);
    }

    private static int FindHeader(Tree tree, Vector2 position, out bool edge)
    {
        edge = false;
        if (!tree.ColumnTitlesVisible || tree.Columns <= 0 || tree.GetRoot() is null) return -1;
        var panel = tree.GetThemeStylebox("panel");
        if (position.Y < panel.GetMargin(Side.Top) || position.Y >= HeaderBottom(tree)) return -1;

        float x = HeaderX(tree, position.X);
        if (x < 0) return -1;
        float left = 0;
        for (int column = 0; column < tree.Columns; column++)
        {
            float right = left + tree.GetColumnWidth(column);
            if (x < right)
            {
                if (column > 0 && x - left < ResizeGrip)
                {
                    edge = true;
                    return column - 1;
                }
                edge = right - x <= ResizeGrip;
                return column;
            }
            left = right;
        }
        if (x - left <= ResizeGrip)
        {
            edge = true;
            return tree.Columns - 1;
        }
        return -1;
    }

    private float HeaderX(float localX) => HeaderX(_tree, localX);

    private int HeaderAt(Vector2 position, out bool edge) => FindHeader(_tree, position, out edge);

    private (int Slot, float X) InsertionAt(float mouseX)
    {
        float x = HeaderX(mouseX), boundary = 0;
        for (int i = 0; i < _shown.Count; i++)
        {
            int width = _tree.GetColumnWidth(i);
            if (x < boundary + width / 2f) return (i, boundary);
            boundary += width;
        }
        return (_shown.Count, boundary);
    }

    private void ResizeOnDrag(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
        {
            if (click.Pressed)
            {
                _dragColumn = HeaderAt(click.Position, out _fromEdge);
                if (_dragColumn < 0) return;
                _startX = click.Position.X;
                _startWidth = _tree.GetColumnWidth(_dragColumn);
            }
            else
            {
                // A drag changes layout. Only a click is left to Tree's native sorting signal.
                if (_dragging)
                {
                    _tree.AcceptEvent();
                    if (!_fromEdge) MoveColumn(InsertionAt(click.Position.X).Slot);
                }
                FinishDrag();
            }
        }
        else if (input is InputEventMouseMotion motion)
        {
            if (_dragColumn < 0 || (motion.ButtonMask & MouseButtonMask.Left) == 0)
            {
                HeaderAt(motion.Position, out bool edge);
                _tree.MouseDefaultCursorShape = edge ? Control.CursorShape.Hsize : Control.CursorShape.Arrow;
                return;
            }
            float delta = (motion.Position.X - _startX) * (_tree.IsLayoutRtl() ? -1 : 1);
            if (!_dragging && Math.Abs(delta) < DragThreshold) return;
            if (!_dragging && _fromEdge)
            {
                // Pin the stretching name column so it cannot absorb the resize of another column.
                int stretch = Slot(_expandColumn);
                if (stretch >= 0 && _tree.IsColumnExpanding(stretch)) SetWidth(stretch, _tree.GetColumnWidth(stretch));
            }
            _dragging = true;
            if (_fromEdge) SetWidth(_dragColumn, _startWidth + Mathf.RoundToInt(delta));
            else ShowDropMarker(InsertionAt(motion.Position.X).X);
            _tree.AcceptEvent();
        }
    }

    private void ShowDropMarker(float x)
    {
        if (_tree.GetRoot() is null) return;
        var scroll = _tree.GetScroll();
        var panel = _tree.GetThemeStylebox("panel");
        float top = panel.GetMargin(Side.Top);
        float localX = x - scroll.X + panel.GetMargin(Side.Left);
        if (_tree.IsLayoutRtl()) localX = _tree.Size.X - localX;
        _dropMarker.Position = new Vector2(Math.Clamp(localX - 1, 0, Math.Max(0, _tree.Size.X - 2)), top);
        _dropMarker.Size = new Vector2(2, Math.Max(0, HeaderBottom(_tree) - top));
        _dropMarker.Show();
    }

    private void MoveColumn(int before)
    {
        if (before == _dragColumn || before == _dragColumn + 1) return;
        string title = _shown[_dragColumn].Title;
        _order.Remove(title);
        if (before == _shown.Count) _order.Add(title);
        else _order.Insert(_order.IndexOf(_shown[before].Title), title);
        RefreshLayout();
    }

    private void SetWidth(int column, int width)
    {
        width = Math.Clamp(width, MinWidth, MaxWidth);
        _widths[_shown[column].Title] = width;
        _tree.SetColumnExpand(column, false);
        _tree.SetColumnCustomMinimumWidth(column, width);
    }

    private void FinishDrag()
    {
        _dragColumn = -1;
        if (!_dragging) return;
        _dragging = false;
        _dropMarker.Hide();
        _tree.MouseDefaultCursorShape = Control.CursorShape.Arrow;
        if (_fromEdge) SaveChoice();
    }

    private void OpenColumnMenu(Vector2 position)
    {
        if (OpenMenu is null) return;
        var options = new List<ContextOption>();
        for (int i = 1; i < _defs.Count; i++)
        {
            var def = _defs[i];
            bool on = _chosen.Contains(def.Title);
            options.Add(new ContextOption((on ? "✓  " : "      ") + DisplayTitle(def.Title), () =>
            {
                if (!_chosen.Remove(def.Title)) _chosen.Add(def.Title);
                RefreshLayout();
                OpenColumnMenu(position); // stay open, so several columns can be changed in one go
            }));
        }

        options.Add(ContextOption.Separator);
        options.Add(new ContextOption("Back to the usual columns", () =>
        {
            _chosen.Clear();
            _widths.Clear();
            _order.Clear();
            _order.AddRange(_defs.Select(d => d.Title));
            _chosen.UnionWith(_defs.Skip(1).Where(d => d.Default).Select(d => d.Title));
            RefreshLayout();
        }));
        OpenMenu(position, options);
    }

    private void RefreshLayout()
    {
        var position = Ui.CaptureListPosition(_tree);
        SaveChoice();
        Apply();
        _changed();
        Ui.RestoreListPosition(_tree, position);
    }

    private void LoadChoice()
    {
        using var config = new ConfigFile();
        bool loaded = config.Load(Path) == Error.Ok;
        string[]? saved = loaded && config.HasSectionKey("columns", _key)
            ? config.GetValue("columns", _key).AsStringArray()
            : null;
        var known = _defs.Select(d => d.Title).ToArray();
        _chosen.UnionWith(saved is null ? _defs.Skip(1).Where(d => d.Default).Select(d => d.Title) : saved.Where(known.Contains));
        var order = loaded ? config.GetValue("order", _key, Array.Empty<string>()).AsStringArray() : [];
        _order.AddRange(order.Where(known.Contains).Concat(known).Distinct());
        if (!loaded) return;
        foreach (var def in _defs)
        {
            var width = config.GetValue($"widths:{_key}", Uri.EscapeDataString(def.Title), 0);
            if (width.VariantType == Variant.Type.Int && width.AsInt64() is >= MinWidth and <= MaxWidth)
                _widths.Add(def.Title, width.AsInt32());
        }
    }

    private void SaveChoice()
    {
        using var config = new ConfigFile();
        config.Load(Path);
        config.SetValue("columns", _key, _chosen.ToArray());
        config.SetValue("order", _key, _order.ToArray());
        string widthsSection = $"widths:{_key}";
        if (config.HasSection(widthsSection)) config.EraseSection(widthsSection);
        foreach (var (title, width) in _widths) config.SetValue(widthsSection, Uri.EscapeDataString(title), width);
        var error = config.Save(Path);
        if (error != Error.Ok) GD.PushWarning($"Could not save column choices: {error}");
    }
}
