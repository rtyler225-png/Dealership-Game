using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Lets the player choose which columns a list shows: right-click any column title for a menu of every column the
/// list can show, tick the ones you want. The first column is always there. The choice is remembered between
/// sessions (user://columns.cfg). A window fills its rows through <see cref="Set"/>, which skips hidden columns.
/// </summary>
public sealed class ColumnChooser
{
    private const string Path = "user://columns.cfg";

    /// <summary>A column the list can show. <paramref name="ByValue"/> sorts it by the number in the row's metadata.</summary>
    public sealed record Def(string Title, int Width, bool Default = true, string? Tip = null, bool ByValue = false);

    /// <summary>Set once by the HUD: how to open the shared context menu.</summary>
    public static Action<Vector2, IReadOnlyList<ContextOption>>? OpenMenu { get; set; }

    private readonly Tree _tree;
    private readonly string _key;
    private readonly IReadOnlyList<Def> _defs;
    private readonly Action _changed;
    private readonly List<Def> _shown = [];
    private readonly HashSet<string> _chosen = [];

    private ColumnChooser(Tree tree, string key, IReadOnlyList<Def> defs, Action changed)
    {
        _tree = tree;
        _key = key;
        _defs = defs;
        _changed = changed;
    }

    /// <summary>
    /// Takes over <paramref name="tree"/>'s columns (made by <see cref="Ui.List"/> with the first column only is fine).
    /// <paramref name="changed"/> runs when the player shows or hides a column, so the window can refill its rows.
    /// </summary>
    public static ColumnChooser Attach(Tree tree, string key, IReadOnlyList<Def> defs, Action changed)
    {
        var chooser = new ColumnChooser(tree, key, defs, changed);
        chooser.LoadChoice();
        chooser.Apply();
        tree.ColumnTitleClicked += (column, button) =>
        {
            if (button == (long)MouseButton.Right) chooser.OpenColumnMenu(tree.GetGlobalMousePosition());
        };
        tree.TooltipText = "Right-click a column title to show or hide columns. Shift-click titles to sort by several.";
        return chooser;
    }

    /// <summary>Changes whenever the shown columns change (not when a sort arrow comes and goes).</summary>
    public string Signature => string.Join(',', _shown.Select(d => d.Title));

    public bool Shown(string title) => _shown.Any(d => d.Title == title);

    /// <summary>The column's place in the list now, or -1 when it is hidden.</summary>
    public int Slot(string title) => _shown.FindIndex(d => d.Title == title);

    /// <summary>Fills one cell. Nothing happens when that column is hidden.</summary>
    public void Set(TreeItem item, string title, string text, Color? color = null, string? tip = null, Variant? sortValue = null)
    {
        int slot = Slot(title);
        if (slot < 0) return;
        item.SetText(slot, text);
        if (color is { } c) item.SetCustomColor(slot, c);
        if (tip is not null) item.SetTooltipText(slot, tip);
        if (sortValue is { } value) item.SetMetadata(slot, value);
    }

    private void Apply()
    {
        _shown.Clear();
        for (int i = 0; i < _defs.Count; i++)
        {
            if (i == 0 || _chosen.Contains(_defs[i].Title)) _shown.Add(_defs[i]);
        }

        _tree.Clear();
        _tree.Columns = _shown.Count;
        foreach (var meta in _tree.GetMetaList().Where(m => m.ToString().StartsWith("sort_value_", StringComparison.Ordinal))) _tree.RemoveMeta(meta);
        for (int i = 0; i < _shown.Count; i++)
        {
            var def = _shown[i];
            _tree.SetColumnTitle(i, def.Title);
            _tree.SetColumnClipContent(i, true);
            _tree.SetColumnExpand(i, i == 0);
            _tree.SetColumnCustomMinimumWidth(i, def.Width);
            _tree.SetColumnTitleAlignment(i, HorizontalAlignment.Left);
            if (def.Tip is not null) _tree.SetColumnTitleTooltipText(i, def.Tip);
            if (def.ByValue) ListSorter.SortByValue(_tree, i);
        }

        // More columns than the list is wide: scroll sideways rather than squeeze the first column to nothing.
        _tree.ScrollHorizontalEnabled = _shown.Count > 4;
        ListSorter.Restore(_tree, ListSorter.Capture(_tree));
    }

    private void OpenColumnMenu(Vector2 position)
    {
        if (OpenMenu is null) return;
        var options = new List<ContextOption>();
        for (int i = 1; i < _defs.Count; i++)
        {
            var def = _defs[i];
            bool on = _chosen.Contains(def.Title);
            options.Add(new ContextOption((on ? "✓  " : "      ") + def.Title, () =>
            {
                if (!_chosen.Remove(def.Title)) _chosen.Add(def.Title);
                SaveChoice();
                Apply();
                _changed();
                OpenColumnMenu(position); // stay open, so several columns can be changed in one go
            }));
        }

        options.Add(ContextOption.Separator);
        options.Add(new ContextOption("Back to the usual columns", () =>
        {
            _chosen.Clear();
            _chosen.UnionWith(_defs.Skip(1).Where(d => d.Default).Select(d => d.Title));
            SaveChoice();
            Apply();
            _changed();
        }));
        OpenMenu(position, options);
    }

    private void LoadChoice()
    {
        using var config = new ConfigFile();
        string[]? saved = config.Load(Path) == Error.Ok && config.HasSectionKey("columns", _key)
            ? config.GetValue("columns", _key).AsStringArray()
            : null;
        var known = _defs.Skip(1).Select(d => d.Title).ToHashSet();
        _chosen.UnionWith(saved is null ? _defs.Skip(1).Where(d => d.Default).Select(d => d.Title) : saved.Where(known.Contains));
    }

    private void SaveChoice()
    {
        using var config = new ConfigFile();
        config.Load(Path);
        config.SetValue("columns", _key, _chosen.ToArray());
        var error = config.Save(Path);
        if (error != Error.Ok) GD.PushWarning($"Could not save column choices: {error}");
    }
}
