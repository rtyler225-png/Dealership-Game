using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim.Tests;

public class ContentTests
{
    [Fact]
    public void Shipped_content_loads_without_errors()
    {
        var content = TestContent.Database;

        Assert.Equal(12, content.CarModels.Count);
        Assert.Equal(3, content.BodyTypes.Count);
        Assert.Equal(22, content.Objects.Count);
        Assert.Equal(17, content.Traits.Count);
        Assert.Equal(3, content.Roles.Count);
        Assert.Equal(6, content.Rooms.Count);
        Assert.Equal(10, content.PartCategories.Count);
        Assert.Equal(4, content.Nations.Count);
        Assert.Equal(7, content.VehicleSystems.Count);
        Assert.Equal(30, content.VehicleParts.Count);
        Assert.True(content.QuirkTemplates.Count >= 12);
        Assert.Equal(17, content.Symptoms.Count);
        Assert.True(content.Scenarios.Contains(TestContent.Scenario));
    }

    [Fact]
    public void Every_object_and_room_explains_itself_in_the_build_menu()
    {
        Assert.All(TestContent.Database.Objects, o => Assert.False(string.IsNullOrWhiteSpace(o.Description), $"{o.Id} has no description"));
        Assert.All(TestContent.Database.Rooms, r => Assert.False(string.IsNullOrWhiteSpace(r.Description), $"{r.Id} has no description"));
    }

    [Fact]
    public void Prototype_scenario_is_set_in_1985()
    {
        var scenario = TestContent.Database.Scenarios.Get(TestContent.Scenario);

        Assert.Equal(1985, scenario.Year);
        Assert.Equal(new DateOnly(1985, 3, 4), scenario.StartDateValue);
        Assert.Equal(DayOfWeek.Monday, scenario.StartDateValue.DayOfWeek);
    }

    [Fact]
    public void Every_car_model_exists_in_the_prototype_year()
    {
        foreach (var model in TestContent.Database.CarModels)
        {
            Assert.InRange(1985, model.FirstYear, model.LastYear);
        }
    }

    [Fact]
    public void Floor_handles_round_trip_and_zero_means_none()
    {
        var content = TestContent.Database;
        var handle = content.FloorHandle("gravel");

        Assert.False(handle.IsNone);
        Assert.Equal("gravel", content.FloorType(handle)!.Id);
        Assert.Null(content.FloorType(Grid.FloorTypeHandle.None));
    }

    [Fact]
    public void Broken_json_reports_file_and_line()
    {
        var source = TestContent.CopyOfShipped();
        source.Files["roles.json"] = "{\n  \"roles\": [\n    { \"id\": \"porter\", \n  ]\n}";

        var ex = Assert.Throws<ContentLoadException>(() => ContentDatabase.Load(source));

        var error = Assert.Single(ex.Errors);
        Assert.Equal("roles.json", error.File);
        Assert.Contains("line", error.Message);
    }

    [Fact]
    public void Unknown_field_is_rejected()
    {
        var source = TestContent.CopyOfShipped();
        source.Replace("traits.json", "\"id\": \"lazy\"", "\"id\": \"lazy\", \"speeed\": 1");

        var ex = Assert.Throws<ContentLoadException>(() => ContentDatabase.Load(source));

        Assert.Contains(ex.Errors, e => e.File == "traits.json" && e.Message.Contains("speeed"));
    }

    [Fact]
    public void Missing_required_field_is_rejected()
    {
        var source = TestContent.CopyOfShipped();
        source.Replace("objects.json", "\"id\": \"toolbox\", \"name\": \"Rolling Toolbox\", ", "\"id\": \"toolbox\", ");

        var ex = Assert.Throws<ContentLoadException>(() => ContentDatabase.Load(source));

        Assert.Contains(ex.Errors, e => e.File == "objects.json" && e.Message.Contains("name"));
    }

    [Fact]
    public void Validation_reports_every_problem_at_once()
    {
        var source = TestContent.CopyOfShipped();
        source.Replace("cars.json", "\"brandId\": \"kaito\", \"name\": \"Sora\"", "\"brandId\": \"nope\", \"name\": \"Sora\"");
        source.Replace("objects.json", "\"id\": \"chair\"", "\"id\": \"desk\"");
        source.Replace("traits.json", "\"workSpeed\"", "\"walkSpeed\"");

        var ex = Assert.Throws<ContentLoadException>(() => ContentDatabase.Load(source));

        Assert.Contains(ex.Errors, e => e.File == "cars.json" && e.Message.Contains("unknown brandId 'nope'"));
        Assert.Contains(ex.Errors, e => e.File == "objects.json" && e.Message.Contains("Duplicate object id 'desk'"));
        Assert.Contains(ex.Errors, e => e.File == "traits.json" && e.Message.Contains("unknown modifier 'walkSpeed'"));
    }

    [Fact]
    public void Room_requiring_a_tag_no_object_has_is_rejected()
    {
        var source = TestContent.CopyOfShipped();
        source.Replace("rooms.json", "{ \"tag\": \"toolbox\" }", "{ \"tag\": \"hammer\" }");

        var ex = Assert.Throws<ContentLoadException>(() => ContentDatabase.Load(source));

        Assert.Contains(ex.Errors, e => e.File == "rooms.json" && e.Message.Contains("'hammer'"));
    }

    [Fact]
    public void Scenario_terrain_outside_the_map_is_rejected()
    {
        var source = TestContent.CopyOfShipped();
        source.Replace(
            "scenarios/used_lot_1985.json",
            "\"rect\": { \"x\": 0, \"y\": 36, \"width\": 96, \"height\": 4 }",
            "\"rect\": { \"x\": 0, \"y\": 36, \"width\": 96, \"height\": 5 }");

        var ex = Assert.Throws<ContentLoadException>(() => ContentDatabase.Load(source));

        Assert.Contains(ex.Errors, e => e.File == "scenarios/used_lot_1985.json" && e.Message.Contains("outside the map"));
    }

    [Fact]
    public void Store_closing_before_opening_is_rejected()
    {
        var source = TestContent.CopyOfShipped();
        source.Replace("scenarios/used_lot_1985.json", "\"closeTime\": \"19:00\"", "\"closeTime\": \"08:00\"");

        var ex = Assert.Throws<ContentLoadException>(() => ContentDatabase.Load(source));

        Assert.Contains(ex.Errors, e => e.Message.Contains("must be after open time"));
    }

    [Fact]
    public void Explicit_null_list_is_reported_not_thrown()
    {
        var source = TestContent.CopyOfShipped();
        source.Replace("objects.json", "\"tags\": [\"toolbox\"]", "\"tags\": null");

        var ex = Assert.Throws<ContentLoadException>(() => ContentDatabase.Load(source));

        Assert.NotEmpty(ex.Errors);
    }
}
