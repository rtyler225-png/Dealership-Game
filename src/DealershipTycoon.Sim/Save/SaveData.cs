namespace DealershipTycoon.Sim.Save;

// The on-disk save format. These records are plain data, separate from the live sim classes, so the
// sim can change shape without breaking old saves: bump SaveData.CurrentVersion and add a migration
// in SaveSerializer when the format changes. Content is referenced by id, never by index.

public sealed record SaveData
{
    public const string FormatId = "dealership-tycoon-save";
    public const int CurrentVersion = 1;

    public required string Format { get; init; }
    public required int Version { get; init; }

    /// <summary>When the save was written, in UTC. Informational.</summary>
    public required DateTime SavedAtUtc { get; init; }

    public required string ScenarioId { get; init; }
    public required ClockSave Clock { get; init; }

    /// <summary>xoshiro256** state, 4 values.</summary>
    public required IReadOnlyList<ulong> Random { get; init; }

    public required StoreHoursSave StoreHours { get; init; }
    public required WorldSave World { get; init; }
}

public sealed record ClockSave
{
    /// <summary>"yyyy-MM-dd".</summary>
    public required string StartDate { get; init; }

    public required long Tick { get; init; }
}

public sealed record StoreHoursSave
{
    /// <summary>"HH:mm".</summary>
    public required string OpenTime { get; init; }

    public required string CloseTime { get; init; }
    public required IReadOnlyList<DayOfWeek> OpenDays { get; init; }
}

public sealed record RectSave(int X, int Y, int Width, int Height);

public sealed record WorldSave
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required int MaxFloors { get; init; }
    public required RectSave LotBounds { get; init; }
    public required IReadOnlyList<FloorSave> Floors { get; init; }
}

public sealed record FloorSave
{
    public required int Level { get; init; }

    /// <summary>Floor type ids used on this level. "" means no floor.</summary>
    public required IReadOnlyList<string> Palette { get; init; }

    /// <summary>Run-length encoded tiles in row-major order: pairs of [palette index, run length].</summary>
    public required IReadOnlyList<int> Runs { get; init; }
}
