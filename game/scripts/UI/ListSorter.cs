using System.Text.RegularExpressions;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Click a column title to sort a list by it, again to reverse it, a third time to go back to the list's own order.
/// Hold Shift and click more titles to sort by several columns at once: the first one you click comes first, and a
/// tie in it is broken by the next ("Condition", then "Asking"). The titles carry a small number saying which comes
/// first. Windows rebuild and update their rows as they like; this puts them back in the chosen order each frame.
/// </summary>
public partial class ListSorter : Node
{
    private const string Up = " ▲", Down = " ▼";

    private static readonly Regex Number = new(@"^[+-]?(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?(?:\s*(?:%|x|mi))?$", RegexOptions.Compiled);
    private static readonly Regex Marker = new(@"( ▲| ▼)\d*$", RegexOptions.Compiled);

    /// <summary>Each row's place in the list's own order.</summary>
    private readonly Dictionary<ulong, int> _own = [];

    private readonly List<SortKey> _keys = [];
    private Tree _tree = null!;

    /// <summary>One column in the sort, by its title so it survives columns being shown or hidden.</summary>
    public sealed record SortKey(string Title, bool Descending);

    public static void Attach(Tree tree)
    {
        var sorter = new ListSorter { _tree = tree };
        tree.ColumnTitleClicked += sorter.Click;
        tree.AddChild(sorter, false, InternalMode.Back);
    }

    /// <summary>The sort a list is in now, so a window can put it back after a trip to another screen.</summary>
    public static IReadOnlyList<SortKey> Capture(Tree tree) => For(tree)?._keys.ToList() ?? [];

    public static void Restore(Tree tree, IEnumerable<SortKey> keys)
    {
        if (For(tree) is not { } sorter) return;
        sorter._keys.Clear();
        sorter._keys.AddRange(keys);
        sorter.Apply();
    }

    private static ListSorter? For(Tree tree) => tree.GetChildren(true).OfType<ListSorter>().FirstOrDefault();

    /// <summary>
    /// For a column whose text doesn't sort the way it reads (dates, "Same day"): sort it by the number each row
    /// carries as that column's metadata.
    /// </summary>
    public static void SortByValue(Tree tree, int column) => tree.SetMeta($"sort_value_{column}", true);

    public override void _Process(double delta)
    {
        if (_keys.Count > 0 && _tree.IsVisibleInTree())
        {
            Apply();
        }
    }

    private void Click(long column, long button)
    {
        if (button != (long)MouseButton.Left || column < 0 || column >= _tree.Columns)
        {
            return;
        }

        // Note the list's own order before the first sort moves anything.
        Remember();
        string title = Plain((int)column);
        int at = _keys.FindIndex(k => k.Title == title);
        if (Input.IsKeyPressed(Godot.Key.Shift))
        {
            // Add this column to the sort; clicking one already in it reverses it, and then takes it out.
            if (at < 0) _keys.Add(new SortKey(title, false));
            else if (!_keys[at].Descending) _keys[at] = _keys[at] with { Descending = true };
            else _keys.RemoveAt(at);
        }
        else if (_keys.Count == 1 && at == 0)
        {
            if (!_keys[0].Descending) _keys[0] = _keys[0] with { Descending = true };
            else _keys.Clear();
        }
        else
        {
            _keys.Clear();
            _keys.Add(new SortKey(title, false));
        }

        Apply();
    }

    private string Plain(int column) => Marker.Replace(_tree.GetColumnTitle(column), string.Empty);

    private void Remember()
    {
        if (_tree.GetRoot() is not { } root)
        {
            return;
        }

        var rows = root.GetChildren();
        if (rows.All(row => _own.ContainsKey(row.GetInstanceId())))
        {
            return;
        }

        _own.Clear();
        for (int i = 0; i < rows.Count; i++)
        {
            _own[rows[i].GetInstanceId()] = i;
        }
    }

    private void Apply()
    {
        // The columns in the sort, in the order they were picked. One a window has renamed or hidden drops out.
        var titles = Enumerable.Range(0, _tree.Columns).ToDictionary(Plain);
        _keys.RemoveAll(k => !titles.ContainsKey(k.Title));
        var columns = _keys.Select(k => (Column: titles[k.Title], k.Descending)).ToList();

        for (int i = 0; i < _tree.Columns; i++)
        {
            int rank = columns.FindIndex(c => c.Column == i);
            string mark = rank < 0 ? string.Empty : (columns[rank].Descending ? Down : Up) + (columns.Count > 1 ? (rank + 1).ToString() : string.Empty);
            string title = Plain(i) + mark;
            if (_tree.GetColumnTitle(i) != title)
            {
                _tree.SetColumnTitle(i, title);
            }
        }

        if (_tree.GetRoot() is not { } root)
        {
            return;
        }

        Remember();
        var rows = root.GetChildren().ToList();
        var sorted = rows.ToList();
        sorted.Sort((a, b) => Compare(a, b, columns));
        if (rows.Select(r => r.GetInstanceId()).SequenceEqual(sorted.Select(r => r.GetInstanceId())))
        {
            return;
        }

        if (sorted[0].GetInstanceId() != rows[0].GetInstanceId())
        {
            sorted[0].MoveBefore(rows[0]);
        }

        for (int i = 1; i < sorted.Count; i++)
        {
            sorted[i].MoveAfter(sorted[i - 1]);
        }
    }

    private int Compare(TreeItem a, TreeItem b, List<(int Column, bool Descending)> columns)
    {
        foreach (var (column, descending) in columns)
        {
            var (kindA, valueA, textA) = Key(a, column);
            var (kindB, valueB, textB) = Key(b, column);
            // Empty cells stay at the bottom either way up.
            if ((kindA == 2) != (kindB == 2))
            {
                return kindA == 2 ? 1 : -1;
            }

            int result = kindA != kindB ? kindA.CompareTo(kindB)
                : kindA == 0 ? valueA.CompareTo(valueB)
                : Natural(textA, textB);
            if (result != 0)
            {
                return descending ? -result : result;
            }
        }

        return _own[a.GetInstanceId()].CompareTo(_own[b.GetInstanceId()]);
    }

    /// <summary>Kind 0 is a number, 1 is words, 2 is empty.</summary>
    private (int Kind, double Value, string Text) Key(TreeItem row, int column)
    {
        string text = row.GetText(column).Trim();
        if (text is "" or "-" or "—")
            return (2, 0, string.Empty);

        string key = $"sort_value_{column}";
        if (row.HasMeta(key) || _tree.HasMeta(key))
        {
            var data = row.HasMeta(key) ? row.GetMeta(key) : row.GetMetadata(column);
            if (data.VariantType is Variant.Type.Int or Variant.Type.Float) return (0, data.AsDouble(), string.Empty);
        }

        string number = text.Replace("$", string.Empty).Replace('−', '-');
        return Number.IsMatch(number)
            ? (0, double.Parse(number.Replace(",", string.Empty).TrimEnd('%', 'x', 'm', 'i', ' '), System.Globalization.CultureInfo.InvariantCulture), string.Empty)
            : (1, 0, text);
    }

    /// <summary>Alphabetical, except that runs of digits compare as numbers ("5 days" before "12 days").</summary>
    private static int Natural(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                while (i < a.Length && a[i] == '0') i++;
                while (j < b.Length && b[j] == '0') j++;
                int fromA = i, fromB = j;
                while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                int length = (i - fromA).CompareTo(j - fromB);
                if (length != 0) return length;
                int digits = a.AsSpan(fromA, i - fromA).SequenceCompareTo(b.AsSpan(fromB, j - fromB));
                if (digits != 0) return digits;
                continue;
            }

            int c = char.ToUpperInvariant(a[i++]).CompareTo(char.ToUpperInvariant(b[j++]));
            if (c != 0) return c;
        }

        return (a.Length - i).CompareTo(b.Length - j);
    }
}
