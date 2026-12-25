using Godot;
using System.Runtime.CompilerServices;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Picking several rows of a list with the mouse, the way file lists work: a click picks that row alone, Ctrl-click
/// adds or removes a row, Shift-click adds every row from the last one clicked to this one. Picked rows are tinted.
/// Rows carry their id as column 0's metadata. The list keeps its normal single selection for the details panel.
/// </summary>
public sealed class MultiPick(Tree tree, Func<int, bool> pickable)
    : MultiPick<int>(tree, row => row.GetMetadata(0).AsInt32(), pickable)
{
    internal static readonly ConditionalWeakTable<Tree, Action> SelectAll = new();

    internal static bool SelectOnlyTable(Control window)
    {
        Tree? target = null;
        foreach (var list in window.FindChildren("*", "Tree", true, false).OfType<Tree>())
        {
            if (!list.IsVisibleInTree() || !SelectAll.TryGetValue(list, out _)) continue;
            if (target is not null) return false; // Multiple lists need an explicit focus.
            target = list;
        }
        if (target is null || !SelectAll.TryGetValue(target, out var select)) return false;
        target.GrabFocus();
        select();
        return true;
    }
}

public class MultiPick<T> where T : notnull
{
    private static readonly Color Tint = UiTheme.Accent with { A = 0.22f };
    private readonly Tree _tree;
    private readonly Func<TreeItem, T> _id;
    private readonly Func<T, bool> _pickable;
    private readonly Func<IEnumerable<T>>? _all;
    private T _anchor = default!;
    private bool _hasAnchor;

    public MultiPick(Tree tree, Func<TreeItem, T> id, Func<T, bool> pickable, Func<IEnumerable<T>>? all = null)
    {
        _tree = tree;
        _id = id;
        _pickable = pickable;
        _all = all;
        MultiPick.SelectAll.Add(tree, SelectRows);
        tree.GuiInput += OnInput;
    }

    public HashSet<T> Picked { get; } = [];

    /// <summary>The picked rows changed.</summary>
    public event Action? Changed;

    // Only restore rows that still exist after following a link and returning.
    internal Action CaptureVisibleSelection()
    {
        var picked = Picked.ToArray();
        var anchor = _anchor;
        bool anchored = _hasAnchor;
        return () =>
        {
            var visible = RowIds().ToHashSet();
            Picked.Clear();
            Picked.UnionWith(picked.Where(id => visible.Contains(id) && _pickable(id)));
            _hasAnchor = anchored && visible.Contains(anchor);
            _anchor = anchor;
            Paint();
            Changed?.Invoke();
        };
    }

    /// <summary>Picks exactly these rows (the quick-pick buttons).</summary>
    public void Set(IEnumerable<T> ids)
    {
        Picked.Clear();
        Picked.UnionWith(ids.Where(_pickable));
        _hasAnchor = false;
        Paint();
        Changed?.Invoke();
    }

    /// <summary>
    /// <paramref name="items"/> in the order the list shows them now, so a bulk action that can run out partway
    /// (room, money) works down the list as the player sorted it.
    /// </summary>
    public List<TItem> InListOrder<TItem>(IEnumerable<TItem> items, Func<TItem, T> id)
    {
        var rows = RowIds();
        return items.OrderBy(item => rows.IndexOf(id(item)) is var at && at < 0 ? int.MaxValue : at).ToList();
    }

    /// <summary>Handles one left click on a row, given the modifier keys held. Public so the dev self-test can drive it.</summary>
    public void Click(T id, bool shift, bool ctrl)
    {
        if (shift)
        {
            var rows = RowIds();
            int from = _hasAnchor ? rows.IndexOf(_anchor) : -1;
            int to = rows.IndexOf(id);
            if (from < 0 || to < 0)
            {
                // A filtered-out row or a different roster cannot anchor a range.
                if (!ctrl) Picked.Clear();
                _hasAnchor = false;
                AddIfPickable(id);
            }
            else
            {
                if (!ctrl) Picked.Clear();
                foreach (T between in rows.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1))
                {
                    AddIfPickable(between);
                }
            }
        }
        else if (ctrl)
        {
            if (!Picked.Remove(id))
            {
                AddIfPickable(id);
            }
        }
        else
        {
            Picked.Clear();
            AddIfPickable(id);
        }

        if (!shift || !_hasAnchor)
        {
            _anchor = id;
            _hasAnchor = true;
        }
        Paint();
        Changed?.Invoke();
    }

    /// <summary>Tints the picked rows. Call after rebuilding the list.</summary>
    public void Paint()
    {
        if (_tree.GetRoot() is not { } root)
        {
            return;
        }

        for (var row = root.GetFirstChild(); row is not null; row = row.GetNext())
        {
            bool picked = Picked.Contains(_id(row));
            for (int column = 0; column < _tree.Columns; column++)
            {
                if (picked)
                {
                    row.SetCustomBgColor(column, Tint);
                }
                else
                {
                    row.ClearCustomBgColor(column);
                }
            }
        }
    }

    private void SelectRows() => Set(_all?.Invoke() ?? RowIds());

    private void OnInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.A, AltPressed: false } key
            && (key.CtrlPressed || key.MetaPressed))
        {
            SelectRows();
            _tree.AcceptEvent();
            return;
        }
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left, DoubleClick: false } click
            && _tree.GetItemAtPosition(click.Position) is { } item)
        {
            Click(_id(item), click.ShiftPressed, click.CtrlPressed || click.MetaPressed);
        }
    }

    private void AddIfPickable(T id)
    {
        if (_pickable(id))
        {
            Picked.Add(id);
        }
    }

    public void RestoreRows()
    {
        if (_all is null)
        {
            var rows = RowIds();
            Picked.IntersectWith(rows);
            if (_hasAnchor && !rows.Contains(_anchor)) _hasAnchor = false;
        }
        Paint();
    }

    private List<T> RowIds()
    {
        var ids = new List<T>();
        for (var row = _tree.GetRoot()?.GetFirstChild(); row is not null; row = row.GetNext())
        {
            if (row.Visible) ids.Add(_id(row));
        }

        return ids;
    }

}
