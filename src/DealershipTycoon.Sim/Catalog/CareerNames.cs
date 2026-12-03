using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim.Catalog;

public enum CareerNaming
{
    Legacy,
    Expanded,
}

internal static class CareerNames
{
    public static string Pick(ulong seed, string key, NamePartsDef parts, Func<string, bool>? isUsed = null)
    {
        // A separate stream keeps names from changing generated hardware, prices or auction behavior.
        int count = parts.Starts.Count * parts.Ends.Count;
        int start = (int)(IndustryNotices.Hash(seed, "name:" + key) % (ulong)count);
        string NameAt(int index) => parts.Starts[index / parts.Ends.Count] + parts.Separator + parts.Ends[index % parts.Ends.Count];

        for (int offset = 0; offset < count; offset++)
        {
            string name = NameAt((start + offset) % count);
            if (isUsed?.Invoke(name) != true) return name;
        }

        // A long career can outgrow a pool. Keep issuing distinct names without looping over the same choices.
        string root = NameAt(start);
        for (int suffix = 2; ; suffix++)
        {
            string name = $"{root} {suffix}";
            if (isUsed?.Invoke(name) != true) return name;
        }
    }
}
