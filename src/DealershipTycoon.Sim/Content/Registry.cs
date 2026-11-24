using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace DealershipTycoon.Sim.Content;

/// <summary>An ordered, read-only set of definitions looked up by id. Order matches the data file.</summary>
public sealed class Registry<T> : IReadOnlyList<T>
    where T : IContentDef
{
    private readonly List<T> _items;
    private readonly Dictionary<string, int> _indexById;

    internal Registry(IEnumerable<T> items)
    {
        _items = items.ToList();
        _indexById = new Dictionary<string, int>(_items.Count, StringComparer.Ordinal);
        for (int i = 0; i < _items.Count; i++)
        {
            // Duplicates are reported by the validator before a registry is built; keep the first.
            _indexById.TryAdd(_items[i].Id, i);
        }
    }

    public int Count => _items.Count;

    public T this[int index] => _items[index];

    public T Get(string id) =>
        TryGet(id, out var def) ? def : throw new KeyNotFoundException($"Unknown {typeof(T).Name} '{id}'.");

    public bool TryGet(string id, [MaybeNullWhen(false)] out T def)
    {
        if (_indexById.TryGetValue(id, out int index))
        {
            def = _items[index];
            return true;
        }

        def = default;
        return false;
    }

    public bool Contains(string id) => _indexById.ContainsKey(id);

    /// <summary>The definition's position in the file, or -1 if unknown.</summary>
    public int IndexOf(string id) => _indexById.TryGetValue(id, out int index) ? index : -1;

    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
