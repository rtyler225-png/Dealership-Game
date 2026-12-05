using System.Security.Cryptography;
using System.Text;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Game.UI;

namespace DealershipTycoon.Sim.Tests;

public class GenerationLabelTests
{
    [Theory]
    [InlineData(4242UL, 1985, "F4F98234F465F2B0FDD75204BFB77F718707111AC7AA92622117ECED5D642C4C")]
    [InlineData(31415UL, 1986, "EFEE545BE27D921E0E8C60E06C15028D32F5B418A345B37639405713FCDB2BBC")]
    [InlineData(12UL, 2005, "AD54C99E33921E95B4D83508FD2F8BA78CCA494619FDA402EBFB39FD6551635D")]
    public void Catalog_ids_and_specs_match_build_60(ulong seed, int year, string expected)
    {
        var c = WorldCatalogGenerator.Generate(TestContent.Database, seed, year, CareerNaming.Legacy);
        // Include generated specs to catch a shifted RNG stream, not just renamed IDs.
        // The values moved once at Build 124, when each spec's market segment became its buyer demographic.
        string snapshot = string.Join("\n", c.Models.Select(m => m.Id)) + "\n" +
            string.Join("\n", c.ModelYearSpecs.Select(s => System.Text.Json.JsonSerializer.Serialize(s)));
        string actual = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshot)));
        Assert.True(expected == actual, $"Seed {seed}, year {year}: {actual}");
    }

    [Theory]
    [InlineData(4242UL)]
    [InlineData(31415UL)]
    [InlineData(12UL)]
    public void Plain_names_generations_and_chassis_follow_nameplates_in_year_order(ulong seed)
    {
        var c = WorldCatalogGenerator.Generate(TestContent.Database, seed, 2005);
        Assert.Contains(c.Models, m => m.Generation > 1);
        Assert.All(c.Models, m =>
        {
            Assert.Equal(WorldCatalogGenerator.StripGenerationSuffix(m.CatalogName), m.BaseCatalogName);
            Assert.DoesNotMatch(@" (II|III|DL|GL|SE|LX|GT|Mk\d+)$", m.Name);
            Assert.Equal(m.ChassisCode + " platform", c.FindChassis(m.ChassisId)!.Name);
            Assert.EndsWith((m.Generation * 10).ToString(), m.ChassisCode);
            var siblings = c.GenerationsOf(m).ToList();
            Assert.Equal(Enumerable.Range(1, siblings.Count), siblings.Select(s => s.Generation));
        });
        foreach (var maker in c.Manufacturers)
        {
            var models = c.Models.Where(m => m.ManufacturerId == maker.Id).ToList();
            Assert.Equal(models.Count, models.Select(m => m.ChassisCode).Distinct().Count());
        }
        var incremental = WorldCatalogGenerator.Generate(TestContent.Database, seed, 1985);
        for (int year = 1986; year <= 2005; year++)
            WorldCatalogGenerator.AdvanceModelYear(TestContent.Database, incremental, year);
        Assert.Equal(c.Models.Select(m => (m.Id, m.Generation, m.ChassisCode)),
            incremental.Models.Select(m => (m.Id, m.Generation, m.ChassisCode)));
    }

    [Theory]
    [InlineData(1, "First", "1st")]
    [InlineData(2, "Second", "2nd")]
    [InlineData(3, "Third", "3rd")]
    [InlineData(11, "Eleventh", "11th")]
    [InlineData(12, "Twelfth", "12th")]
    [InlineData(13, "Thirteenth", "13th")]
    [InlineData(20, "Twentieth", "20th")]
    [InlineData(21, "Twenty-first", "21st")]
    public void Ordinals_use_words_and_correct_numeric_suffixes(int number, string words, string numeric)
    {
        Assert.Equal(words, GenerationLabels.OrdinalWords(number));
        Assert.Equal(numeric, GenerationLabels.OrdinalNumber(number));
    }

    [Fact]
    public void Labels_show_production_range_current_and_closed_makers()
    {
        var model = new VehicleModel("id", "maker", "chassis", "Halcyon II", "sedan", 1981, 1987, 4, 2, .5)
            { Generation = 2, ChassisCode = "TH20" };
        Assert.Equal("Second generation (TH20; 1981–1987)", GenerationLabels.Label(model, 1988));
        Assert.Equal("Second generation (TH20; 1981–present)", GenerationLabels.Label(model, 1985));
        Assert.Equal("Second generation (TH20; 1981–1987)", GenerationLabels.Label(model, 1987, 1987));
    }

    [Fact]
    public void Wiki_links_generations_and_disambiguates_database_rows()
    {
        var sim = TestContent.NewGame(4242);
        var c = sim.State.Catalog;
        var m = c.Models.First(m => m.Generation > 1);
        string page = new WikiPages(sim).Build("model:" + m.Id);
        Assert.Contains(GenerationLabels.Label(m, 1985, c.FindManufacturer(m.ManufacturerId)?.DefunctYear), page);
        Assert.Contains("[b]Generations[/b]", page);
        foreach (var sibling in c.GenerationsOf(m))
            Assert.Contains("[url=model:" + sibling.Id + "]", page);
        var db = new WikiDatabase(sim);
        foreach (var category in new[] { WikiCategory.Models, WikiCategory.ModelYears })
        {
            var rows = db.Query(new(category));
            Assert.Contains(rows, r => r.Cells[0].Contains(m.Name + " (" + GenerationLabels.OrdinalNumber(m.Generation) + " gen.)"));
            var single = c.Models.First(v => c.GenerationsOf(v).Count() == 1);
            Assert.Contains(rows, r => r.Cells[0].StartsWith(single.Name) && !r.Cells[0].Contains("gen.)"));
        }
    }
}
