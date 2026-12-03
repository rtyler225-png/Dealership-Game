using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Tests;

public class TrimTests
{
    private static WorldCatalog Catalog(ulong seed = 7) => WorldCatalogGenerator.Generate(TestContent.Database, seed, 1985);

    private static List<IGrouping<(string ModelId, int Year), ModelYearSpec>> ModelYears(WorldCatalog catalog) =>
        catalog.ModelYearSpecs.GroupBy(s => (s.ModelId, s.Year)).ToList();

    [Fact]
    public void Model_years_come_in_one_to_four_trims_and_many_have_several()
    {
        var years = ModelYears(Catalog());
        Assert.All(years, y => Assert.InRange(y.Count(), 1, 4));
        Assert.True(years.Count(y => y.Count() >= 2) > years.Count / 2, "most model years should offer more than one trim");
        Assert.Contains(years, y => y.Any(s => s.SportTrim));
    }

    [Fact]
    public void The_base_trim_is_first_cheapest_and_found_by_model_and_year()
    {
        var catalog = Catalog();
        foreach (var year in ModelYears(catalog))
        {
            var trims = catalog.TrimsOf(year.Key.ModelId, year.Key.Year).ToList();
            var base0 = trims[0];
            Assert.Equal(0, base0.TrimLevel);
            Assert.EndsWith("_base", base0.Id);
            Assert.Same(base0, catalog.FindSpec(year.Key.ModelId, year.Key.Year));
            Assert.All(trims.Skip(1), t => Assert.True(t.Msrp > base0.Msrp, $"{t.Id} should cost more than {base0.Id}"));
            Assert.All(trims.Skip(1), t => Assert.True(t.Equipment.Count >= base0.Equipment.Count));
            Assert.Equal(trims.Count, trims.Select(t => t.TrimName).Distinct().Count());
        }
    }

    [Fact]
    public void A_model_keeps_its_badges_every_year()
    {
        var catalog = Catalog();
        foreach (var model in catalog.Models.Where(m => m.LastYear > m.FirstYear))
        {
            var badgeSets = catalog.ModelYearSpecs.Where(s => s.ModelId == model.Id)
                .GroupBy(s => s.Year)
                .Select(g => string.Join("/", g.OrderBy(s => s.TrimLevel).Select(s => s.TrimName)))
                .Distinct()
                .ToList();
            Assert.Single(badgeSets);
        }
    }

    [Fact]
    public void Equipment_appears_only_from_its_first_year_and_on_bodies_it_fits()
    {
        var content = TestContent.Database;
        var catalog = Catalog();
        foreach (var spec in catalog.ModelYearSpecs)
        {
            string body = catalog.FindModel(spec.ModelId)!.BodyType;
            foreach (string id in spec.Equipment)
            {
                var item = content.Equipment.Get(id);
                Assert.True(item.FromYear <= spec.Year, $"{item.Name} on a {spec.Year}");
                Assert.True(item.BodyTypes.Count == 0 || item.BodyTypes.Contains(body), $"{item.Name} on a {body}");
            }
        }
    }

    [Fact]
    public void Trims_are_the_same_every_time_for_a_career()
    {
        var a = Catalog(11).ModelYearSpecs.Select(s => (s.Id, s.TrimName, s.Msrp, s.EngineId, s.TransmissionId)).ToList();
        var b = Catalog(11).ModelYearSpecs.Select(s => (s.Id, s.TrimName, s.Msrp, s.EngineId, s.TransmissionId)).ToList();
        Assert.Equal(a, b);
    }

    [Fact]
    public void A_car_is_named_with_its_trim_badge()
    {
        var sim = TestContent.NewGame(3);
        var car = sim.State.AuctionCars.Values.First(c => sim.State.Catalog.TrimsOf(c.ModelId, c.Year).Any(s => s.TrimName.Length > 0));
        var spec = sim.State.Catalog.TrimsOf(car.ModelId, car.Year).First(s => s.TrimName.Length > 0);
        car.ModelYearSpecId = spec.Id;
        Assert.EndsWith(" " + spec.TrimName, sim.Describe(car));
    }

    [Fact]
    public void A_higher_trim_is_worth_more_used()
    {
        var sim = TestContent.NewGame(3);
        var car = sim.State.AuctionCars.Values.First(c => sim.State.Catalog.TrimsOf(c.ModelId, c.Year).Count() > 1);
        var trims = sim.State.Catalog.TrimsOf(car.ModelId, car.Year).ToList();
        car.ModelYearSpecId = trims[0].Id;
        long baseValue = sim.Guide.Retail(car);
        car.ModelYearSpecId = trims[^1].Id;
        Assert.True(sim.Guide.Retail(car) > baseValue);
    }
}
