using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Picking several rows of a list with the mouse, the way file lists work: a click picks that row alone, Ctrl-click
/// adds or removes a row, Shift-click adds every row from the last one clicked to this one. Picked rows are tinted.
/// Rows carry their id as column 0's metadata. The list keeps its normal single selection for the details panel.
/// </summary>
public sealed class MultiPick
{
    private static readonly Color Tint = UiTheme.Accent with { A = 0.22f };
    private readonly Tree _tree;
    private readonly Func<int, bool> _pickable;
    private int _anchor;

    public MultiPick(Tree tree, Func<int, bool> pickable)
    {
        _tree = tree;
        _pickable = pickable;
        tree.GuiInput += OnInput;
    }

    public HashSet<int> Picked { get; } = [];

    /// <summary>The picked rows changed.</summary>
    public event Action? Changed;

    /// <summary>Picks exactly these rows (the quick-pick buttons).</summary>
    public void Set(IEnumerable<int> ids)
    {
        Picked.Clear();
        Picked.UnionWith(ids.Where(_pickable));
        _anchor = 0;
        Paint();
        Changed?.Invoke();
    }

    /// <summary>
    /// <paramref name="items"/> in the order the list shows them now, so a bulk action that can run out partway
    /// (room, money) works down the list as the player sorted it.
    /// </summary>
    public List<T> InListOrder<T>(IEnumerable<T> items, Func<T, int> id)
    {
        var rows = RowIds();
        return items.OrderBy(item => rows.IndexOf(id(item)) is var at && at < 0 ? int.MaxValue : at).ToList();
    }

    /// <summary>Handles one left click on a row, given the modifier keys held. Public so the dev self-test can drive it.</summary>
    public void Click(int id, bool shift, bool ctrl)
    {
        if (shift)
        {
            if (_anchor == 0 || RowIds().IndexOf(_anchor) < 0)
            {
                AddIfPickable(id);
            }
            else
            {
                var rows = RowIds();
                int from = rows.IndexOf(_anchor), to = rows.IndexOf(id);
                foreach (int between in rows.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1))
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

        _anchor = id;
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
            bool picked = Picked.Contains(Id(row));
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

    private void OnInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left, DoubleClick: false } click
            && _tree.GetItemAtPosition(click.Position) is { } item)
        {
            Click(Id(item), click.ShiftPressed, click.CtrlPressed || click.MetaPressed);
        }
    }

    private void AddIfPickable(int id)
    {
        if (_pickable(id))
        {
            Picked.Add(id);
        }
    }

    private List<int> RowIds()
    {
        var ids = new List<int>();
        for (var row = _tree.GetRoot()?.GetFirstChild(); row is not null; row = row.GetNext())
        {
            ids.Add(Id(row));
        }

        return ids;
    }

    private static int Id(TreeItem row) => (int)row.GetMetadata(0).AsInt64();
}
