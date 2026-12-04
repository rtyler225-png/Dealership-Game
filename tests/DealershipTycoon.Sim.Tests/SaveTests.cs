using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class SaveTests
{
    [Fact]
    public void Save_header_rejects_wrong_json_types()
    {
        Assert.Throws<SaveLoadException>(() => SaveSerializer.Deserialize("""{"format": 17, "version": 17}"""));
        Assert.Throws<SaveLoadException>(() => SaveSerializer.Deserialize("""{"format": "dealership-tycoon-save", "version": "17"}"""));
    }

    [Fact]
    public void Save_round_trip_restores_time_world_and_random_sequence()
    {
        var sim = TestContent.NewGame(seed: 99);
        for (int i = 0; i < 1234; i++)
        {
            sim.Tick();
        }

        sim.World.Ground.SetFloor(new TileCoord(20, 20), sim.Content.FloorHandle("asphalt"));
        string json = SaveSerializer.Serialize(sim.CreateSave());

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));

        Assert.Equal(sim.Clock.Tick, loaded.Clock.Tick);
        Assert.Equal(sim.Clock.CurrentDate, loaded.Clock.CurrentDate);
        Assert.Equal(sim.Clock.DaysPerMonth, loaded.Clock.DaysPerMonth);
        Assert.Equal("asphalt", loaded.Content.FloorType(loaded.World.Ground.GetFloor(new TileCoord(20, 20)))!.Id);
        Assert.Equal(sim.World.Ground.Tiles.ToArray(), loaded.World.Ground.Tiles.ToArray());
        Assert.Equal(sim.World.LotBounds, loaded.World.LotBounds);
        Assert.Equal(sim.State.StoreHours.OpenDays.Order(), loaded.State.StoreHours.OpenDays.Order());
        Assert.Equal(sim.State.Random.NextULong(), loaded.State.Random.NextULong());
    }

    [Fact]
    public void Save_from_newer_game_is_refused_clearly()
    {
        string json = SaveSerializer.Serialize(TestContent.NewGame().CreateSave())
            .Replace($"\"version\":{SaveData.CurrentVersion}", "\"version\":999", StringComparison.Ordinal);

        var ex = Assert.Throws<SaveLoadException>(() => SaveSerializer.Deserialize(json));

        Assert.Contains("newer version", ex.Message);
    }

    [Fact]
    public void Non_save_file_is_refused()
    {
        Assert.Throws<SaveLoadException>(() => SaveSerializer.Deserialize("{\"hello\":1}"));
        Assert.Throws<SaveLoadException>(() => SaveSerializer.Deserialize("not json"));
    }

    [Fact]
    public void Save_with_unknown_floor_type_is_refused()
    {
        string json = SaveSerializer.Serialize(TestContent.NewGame().CreateSave())
            .Replace("\"gravel\"", "\"lava\"", StringComparison.Ordinal);

        var ex = Assert.Throws<SaveLoadException>(() => Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json)));

        Assert.Contains("lava", ex.Message);
    }

    [Fact]
    public void Floor_encoding_is_compact_run_length()
    {
        var sim = TestContent.NewGame();
        var floor = SaveMapper.EncodeFloor(sim.World.Ground, sim.Content);

        // 64x40 map with a handful of rectangles: far fewer runs than tiles.
        Assert.True(floor.Runs.Count / 2 < 200, $"{floor.Runs.Count / 2} runs");
        Assert.Equal(64 * 40, floor.Runs.Where((_, i) => i % 2 == 1).Sum());
    }
}
