using System.Globalization;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.State;

namespace DealershipTycoon.Sim.Save;

/// <summary>Converts between live <see cref="SimState"/> and the <see cref="SaveData"/> file format.</summary>
internal static class SaveMapper
{
    public static SaveData FromState(SimState state, ContentDatabase content)
    {
        var world = state.World;
        return new SaveData
        {
            Format = SaveData.FormatId,
            Version = SaveData.CurrentVersion,
            SavedAtUtc = DateTime.UtcNow,
            ScenarioId = state.ScenarioId,
            Clock = new ClockSave
            {
                StartDate = state.Clock.StartDate.ToString(ScenarioDef.DateFormat, CultureInfo.InvariantCulture),
                Tick = state.Clock.Tick,
            },
            Random = state.Random.GetState(),
            StoreHours = new StoreHoursSave
            {
                OpenTime = state.StoreHours.OpenTime.ToString(ScenarioDef.TimeFormat, CultureInfo.InvariantCulture),
                CloseTime = state.StoreHours.CloseTime.ToString(ScenarioDef.TimeFormat, CultureInfo.InvariantCulture),
                OpenDays = state.StoreHours.OpenDays.Order().ToList(),
            },
            World = new WorldSave
            {
                Width = world.Width,
                Height = world.Height,
                MaxFloors = world.MaxFloors,
                LotBounds = new RectSave(world.LotBounds.X, world.LotBounds.Y, world.LotBounds.Width, world.LotBounds.Height),
                Floors = world.Floors.Select(f => EncodeFloor(f, content)).ToList(),
            },
        };
    }

    public static SimState ToState(ContentDatabase content, SaveData save)
    {
        try
        {
            if (!content.Scenarios.Contains(save.ScenarioId))
            {
                throw new SaveLoadException($"The save uses scenario '{save.ScenarioId}', which this game doesn't have.");
            }

            if (!ScenarioDef.TryParseDate(save.Clock.StartDate, out var startDate))
            {
                throw new SaveLoadException($"The save has an invalid start date '{save.Clock.StartDate}'.");
            }

            var clock = new GameClock(startDate, save.Clock.Tick);
            var random = SimRandom.FromState(save.Random);

            if (!ScenarioDef.TryParseTime(save.StoreHours.OpenTime, out var open)
                || !ScenarioDef.TryParseTime(save.StoreHours.CloseTime, out var close))
            {
                throw new SaveLoadException("The save has invalid store hours.");
            }

            var hours = new StoreHours(open, close, save.StoreHours.OpenDays);

            var ws = save.World;
            var lot = new TileRect(ws.LotBounds.X, ws.LotBounds.Y, ws.LotBounds.Width, ws.LotBounds.Height);
            var world = new World(ws.Width, ws.Height, ws.MaxFloors, lot);
            if (ws.Floors.Count == 0 || ws.Floors.Count > ws.MaxFloors)
            {
                throw new SaveLoadException($"The save has {ws.Floors.Count} floors; expected 1 to {ws.MaxFloors}.");
            }

            for (int i = 0; i < ws.Floors.Count; i++)
            {
                var floorSave = ws.Floors[i];
                if (floorSave.Level != i)
                {
                    throw new SaveLoadException($"Floor {i} in the save is labelled level {floorSave.Level}.");
                }

                var grid = i == 0 ? world.Ground : world.AddFloor();
                DecodeFloor(floorSave, grid, content);
            }

            return new SimState(save.ScenarioId, clock, random, hours, world);
        }
        catch (ArgumentException ex)
        {
            throw new SaveLoadException($"The save contains an invalid value: {ex.Message}", ex);
        }
    }

    internal static FloorSave EncodeFloor(FloorGrid grid, ContentDatabase content)
    {
        var palette = new List<string>();
        var paletteIndex = new Dictionary<ushort, int>();
        var runs = new List<int>();

        int currentIndex = -1;
        int runLength = 0;
        foreach (var handle in grid.Tiles)
        {
            if (!paletteIndex.TryGetValue(handle.Value, out int index))
            {
                index = palette.Count;
                paletteIndex[handle.Value] = index;
                palette.Add(content.FloorType(handle)?.Id ?? string.Empty);
            }

            if (index == currentIndex)
            {
                runLength++;
                continue;
            }

            if (runLength > 0)
            {
                runs.Add(currentIndex);
                runs.Add(runLength);
            }

            currentIndex = index;
            runLength = 1;
        }

        if (runLength > 0)
        {
            runs.Add(currentIndex);
            runs.Add(runLength);
        }

        return new FloorSave { Level = grid.Level, Palette = palette, Runs = runs };
    }

    internal static void DecodeFloor(FloorSave save, FloorGrid grid, ContentDatabase content)
    {
        var handles = new FloorTypeHandle[save.Palette.Count];
        for (int i = 0; i < save.Palette.Count; i++)
        {
            string id = save.Palette[i];
            if (id.Length == 0)
            {
                handles[i] = FloorTypeHandle.None;
            }
            else if (content.FloorTypes.Contains(id))
            {
                handles[i] = content.FloorHandle(id);
            }
            else
            {
                throw new SaveLoadException($"The save uses floor type '{id}', which this game doesn't have.");
            }
        }

        if (save.Runs.Count % 2 != 0)
        {
            throw new SaveLoadException($"Floor {save.Level} tile data is damaged (odd run list).");
        }

        long total = 0;
        for (int i = 0; i < save.Runs.Count; i += 2)
        {
            total += save.Runs[i + 1];
        }

        long expected = (long)grid.Width * grid.Height;
        if (total != expected)
        {
            throw new SaveLoadException($"Floor {save.Level} has {total} tiles in the save; expected {expected}.");
        }

        int tile = 0;
        for (int i = 0; i < save.Runs.Count; i += 2)
        {
            int paletteIndex = save.Runs[i];
            int length = save.Runs[i + 1];
            if (paletteIndex < 0 || paletteIndex >= handles.Length || length <= 0)
            {
                throw new SaveLoadException($"Floor {save.Level} tile data is damaged (bad run at {i / 2}).");
            }

            for (int n = 0; n < length; n++, tile++)
            {
                grid.SetFloor(new TileCoord(tile % grid.Width, tile / grid.Width), handles[paletteIndex]);
            }
        }
    }
}
