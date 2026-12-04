using System.Text.RegularExpressions;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Click a column title to sort a list by it, again to reverse it, a third time to go back to the list's own order.
/// Windows rebuild and update their rows as they like; this puts them back in the chosen order each frame.
/// </summary>
public partial class ListSorter : Node
{
    private const string Up = " ▲", Down = " ▼";

    private static readonly Regex Number = new(@"^[+-]?\d+(\.\d+)?\s*(%|x)?$", RegexOptions.Compiled);

    /// <summary>Each row's place in the list's own order.</summary>
    private readonly Dictionary<ulong, int> _own = [];

    private Tree _tree = null!;
    private int _column = -1;
    private bool _descending;
    private string _title = string.Empty;

    public static void Attach(Tree tree)
    {
        var sorter = new ListSorter { _tree = tree };
        tree.ColumnTitleClicked += sorter.Click;
        tree.AddChild(sorter, false, InternalMode.Back);
    }

    /// <summary>
    /// For a column whose text doesn't sort the way it reads (dates, "Same day"): sort it by the number each row
    /// carries as that column's metadata.
    /// </summary>
    public static void SortByValue(Tree tree, int column) => tree.SetMeta($"sort_value_{column}", true);

    public override void _Process(double delta)
    {
        if (_column >= 0 && _tree.IsVisibleInTree())
        {
            Apply();
        }
    }

    private void Click(long column, long button)
    {
        if (button != (long)MouseButton.Left)
        {
            return;
        }

        // Note the list's own order before the first sort moves anything.
        Remember();
        if (column != _column)
        {
            _column = (int)column;
            _descending = false;
            _title = Plain((int)column);
        }
        else if (!_descending)
        {
            _descending = true;
        }
        else
        {
            _column = -1;
        }

        Apply();
    }

    private string Plain(int column)
    {
        string title = _tree.GetColumnTitle(column);
        return title.EndsWith(Up, StringComparison.Ordinal) || title.EndsWith(Down, StringComparison.Ordinal) ? title[..^Up.Length] : title;
    }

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
        // A window that gave the column a new meaning starts unsorted again.
        if (_column >= _tree.Columns || _column >= 0 && Plain(_column) != _title)
        {
            _column = -1;
        }

        for (int i = 0; i < _tree.Columns; i++)
        {
            string title = Plain(i) + (i != _column ? string.Empty : _descending ? Down : Up);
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
        sorted.Sort(Compare);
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

    private int Compare(TreeItem a, TreeItem b)
    {
        int result = 0;
        if (_column >= 0)
        {
            var (kindA, valueA, textA) = Key(a);
            var (kindB, valueB, textB) = Key(b);
            // Empty cells stay at the bottom either way up.
            if ((kindA == 2) != (kindB == 2))
            {
                return kindA == 2 ? 1 : -1;
            }

            result = kindA != kindB ? kindA.CompareTo(kindB)
                : kindA == 0 ? valueA.CompareTo(valueB)
                : Natural(textA, textB);
            if (_descending)
            {
                result = -result;
            }
        }

        return result != 0 ? result : _own[a.GetInstanceId()].CompareTo(_own[b.GetInstanceId()]);
    }

    /// <summary>Kind 0 is a number, 1 is words, 2 is empty.</summary>
    private (int Kind, double Value, string Text) Key(TreeItem row)
    {
        if (_tree.HasMeta($"sort_value_{_column}") && row.GetMetadata(_column) is var data && data.VariantType is Variant.Type.Int or Variant.Type.Float)
        {
            return (0, data.AsDouble(), string.Empty);
        }

        string text = row.GetText(_column).Replace("$", string.Empty).Replace(",", string.Empty).Trim();
        if (text is "" or "-" or "—")
        {
            return (2, 0, string.Empty);
        }

        return Number.IsMatch(text)
            ? (0, double.Parse(text.TrimEnd('%', 'x', ' '), System.Globalization.CultureInfo.InvariantCulture), text)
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
                long x = 0, y = 0;
                while (i < a.Length && char.IsAsciiDigit(a[i])) x = x * 10 + (a[i++] - '0');
                while (j < b.Length && char.IsAsciiDigit(b[j])) y = y * 10 + (b[j++] - '0');
                if (x != y) return x.CompareTo(y);
                continue;
            }

            int c = char.ToUpperInvariant(a[i++]).CompareTo(char.ToUpperInvariant(b[j++]));
            if (c != 0) return c;
        }

        return (a.Length - i).CompareTo(b.Length - j);
    }
}
