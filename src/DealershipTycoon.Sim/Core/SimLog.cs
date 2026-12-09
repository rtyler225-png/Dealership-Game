namespace DealershipTycoon.Sim.Core;

/// <summary>One line of the game log.</summary>
public sealed record SimLogEntry(long Tick, string Category, string Text)
{
    public override string ToString() => $"{SimLog.FormatTick(Tick)} [{Category}] {Text}";
}

/// <summary>
/// A running diagnostic log of everything the simulation does: every event, every command and its result,
/// staff tasks and needs, and a daily summary. Live only (not saved) and never reads randomness, so logging
/// can't change how a game plays. Keeps the most recent lines in memory; the game also streams them to a file.
/// </summary>
public sealed class SimLog
{
    /// <summary>Lines kept in memory.</summary>
    public const int Capacity = 20_000;

    public static class Categories
    {
        public const string Event = "event";
        public const string Command = "command";
        public const string Staff = "staff";
        public const string Needs = "needs";
        public const string Day = "day";
        public const string Economy = "economy";
        public const string Funnel = "funnel";
        public const string Loans = "loans";
        public const string City = "city";
        public const string Policy = "policy";
        public const string Diag = "diag";
    }

    private readonly SimLogEntry[] _ring = new SimLogEntry[Capacity];
    private long _written;

    /// <summary>Every line as it is written.</summary>
    public event Action<SimLogEntry>? Written;

    /// <summary>Lines written since the game started (including ones no longer kept).</summary>
    public long TotalWritten => _written;

    /// <summary>Turns logging off (headless balance runs that don't need it).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The most recent <paramref name="count"/> lines, oldest first, optionally only one category.</summary>
    public IReadOnlyList<SimLogEntry> Recent(int count = Capacity, string? category = null)
    {
        var lines = new List<SimLogEntry>();
        long start = Math.Max(0, _written - Capacity);
        for (long i = _written - 1; i >= start && lines.Count < count; i--)
        {
            var entry = _ring[i % Capacity];
            if (category is null || entry.Category == category)
            {
                lines.Add(entry);
            }
        }

        lines.Reverse();
        return lines;
    }

    internal void Write(long tick, string category, string text)
    {
        if (!Enabled)
        {
            return;
        }

        var entry = new SimLogEntry(tick, category, text);
        _ring[_written % Capacity] = entry;
        _written++;
        Written?.Invoke(entry);
    }

    /// <summary>"Day 3 14:05" for a tick.</summary>
    public static string FormatTick(long tick)
    {
        long day = tick / SimTime.TicksPerDay;
        long minute = tick % SimTime.TicksPerDay / SimTime.TicksPerMinute;
        return $"Day {day} {minute / 60:00}:{minute % 60:00}";
    }
}
