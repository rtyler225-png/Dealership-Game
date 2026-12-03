using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

public class CareerNameTests(ITestOutputHelper output)
{
    [Fact]
    public void Independent_careers_rarely_share_names()
    {
        var content = TestContent.Database;
        var samples = Enumerable.Range(1, 24).Select(seed =>
        {
            var catalog = WorldCatalogGenerator.Generate(content, (ulong)seed, 1985);
            var dealers = RivalDealers.Generate(content, catalog);
            string[] engineBadges = catalog.Engines.Values.Select(e => e.Name[(e.Name.IndexOf(' ') + 1)..]).ToArray();
            Assert.Equal(engineBadges.Length, engineBadges.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(dealers.Count, dealers.Select(d => d.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            return new
            {
                Brands = catalog.Manufacturers.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase),
                Models = catalog.Models.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase),
                Engines = engineBadges.ToHashSet(StringComparer.OrdinalIgnoreCase),
                Dealers = dealers.Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase),
                Owners = dealers.Select(d => d.Owner).ToHashSet(StringComparer.OrdinalIgnoreCase),
            };
        }).ToList();

        CheckOverlap("Manufacturer names", samples.Select(s => s.Brands));
        CheckOverlap("Model nameplates", samples.Select(s => s.Models));
        CheckOverlap("Engine badges (without displacement)", samples.Select(s => s.Engines));
        CheckOverlap("Rival dealership names", samples.Select(s => s.Dealers));
        CheckOverlap("Rival owner names", samples.Select(s => s.Owners));
    }

    private void CheckOverlap(string label, IEnumerable<HashSet<string>> samples)
    {
        var careers = samples.ToList();
        double overlap = careers.SelectMany((career, i) => careers.Skip(i + 1)
            .Select(other => career.Count(other.Contains) / (double)career.Count)).Average();
        output.WriteLine($"{label}: {overlap:P2} average overlap across {careers.Count} careers");
        Assert.True(overlap < .02, $"{label} averaged {overlap:P2} overlap.");
    }

    [Fact]
    public void Expanded_names_keep_seeded_ids_specs_and_generation_lineages()
    {
        const ulong seed = 4242;
        var content = TestContent.Database;
        var legacy = WorldCatalogGenerator.Generate(content, seed, 2005, CareerNaming.Legacy);
        var expanded = WorldCatalogGenerator.Generate(content, seed, 1985);
        var existingNames = expanded.Models.Select(m => (m.Id, m.Name)).ToArray();
        for (int year = 1986; year <= 2005; year++) WorldCatalogGenerator.AdvanceModelYear(content, expanded, year);
        var rebuilt = WorldCatalogGenerator.Generate(content, seed, 2005);

        Assert.Equal(legacy.Manufacturers.Select(m => m.Id), expanded.Manufacturers.Select(m => m.Id));
        Assert.Equal(legacy.Engines.Keys, expanded.Engines.Keys);
        Assert.Equal(legacy.Transmissions.Keys, expanded.Transmissions.Keys);
        Assert.Equal(legacy.Quirks.Select(q => q.Id), expanded.Quirks.Select(q => q.Id));
        Assert.Equal(legacy.ModelYearSpecs.Select(s => System.Text.Json.JsonSerializer.Serialize(s)),
            expanded.ModelYearSpecs.Select(s => System.Text.Json.JsonSerializer.Serialize(s)));
        Assert.Equal(existingNames, expanded.Models.Take(existingNames.Length).Select(m => (m.Id, m.Name)));
        Assert.Equal(rebuilt.Models.Select(m => (m.Id, m.Name, m.Generation)), expanded.Models.Select(m => (m.Id, m.Name, m.Generation)));
        Assert.Equal(rebuilt.Engines.Values.Select(e => e.Name), expanded.Engines.Values.Select(e => e.Name));
        foreach (var legacyModel in legacy.Models)
        {
            var renamed = expanded.FindModel(legacyModel.Id)!;
            Assert.Equal(legacy.GenerationsOf(legacyModel).Select(m => m.Id), expanded.GenerationsOf(renamed).Select(m => m.Id));
        }
    }

    [Fact]
    public void New_career_auction_bidders_match_save_and_rival_history()
    {
        var sim = TestContent.NewGame();
        var lot = sim.State.Auction.Lots[0];
        var bidder = lot.Rivals[0];
        var dealer = Assert.Single(sim.State.RivalDealers, d => d.Name == bidder.Name);
        sim.RecordRivalBuy(bidder.Name, sim.State.AuctionCars[lot.CarId], 500);
        var save = SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave()));
        var loaded = Simulation.FromSave(TestContent.Database, save);

        Assert.Equal(CareerNaming.Expanded, save.Naming);
        Assert.Equal(sim.State.RivalDealers, loaded.State.RivalDealers);
        Assert.Equal(bidder.Name, loaded.State.Auction.Lots[0].Rivals[0].Name);
        Assert.Equal(1, loaded.State.RivalRecords[dealer.Id].CarsBought);
        Assert.Equal(sim.State.Catalog.Models.Select(m => m.Name), loaded.State.Catalog.Models.Select(m => m.Name));
    }

    [Fact]
    public void Save_without_naming_version_keeps_legacy_catalog_and_auction_names()
    {
        var sim = TestContent.NewGame();
        var json = JsonNode.Parse(SaveSerializer.Serialize(sim.CreateSave()))!.AsObject();
        json["version"] = 16;
        json.Remove("naming");
        json["extra"]!["auctionLots"]![0]!["rivals"]![0]!["name"] = "Big Earl's Motors";

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json.ToJsonString()));
        var lot = loaded.State.Auction.Lots[0];
        Assert.Equal(CareerNaming.Legacy, loaded.CreateSave().Naming);
        Assert.All(loaded.State.Catalog.Models, m => Assert.Equal(m.BaseCatalogName, m.Name));
        Assert.Contains(loaded.State.Catalog.Engines.Values, e => e.Name.EndsWith("CastFour", StringComparison.Ordinal));
        Assert.Equal(loaded.State.RivalDealers[0].Name, lot.Rivals[0].Name);
        loaded.RecordRivalBuy(lot.Rivals[0].Name, loaded.State.AuctionCars[lot.CarId], 500);
        Assert.Equal(1, loaded.State.RivalRecords["dealer_0"].CarsBought);
    }
}
