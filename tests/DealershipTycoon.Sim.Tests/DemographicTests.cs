using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class DemographicTests
{
    [Theory]
    [InlineData("pickup", DrivetrainKind.FourWd, 12_000, 150, 3800, 15.0, Demographics.Offroad)]
    [InlineData("pickup", DrivetrainKind.Rwd, 19_000, 280, 4000, 12.0, Demographics.Utility)]
    [InlineData("hatchback", DrivetrainKind.Fwd, 6_500, 60, 2000, 40.0, Demographics.Commuter)]
    [InlineData("hatchback", DrivetrainKind.Fwd, 9_000, 110, 2200, 28.0, Demographics.Sport)]
    [InlineData("sedan", DrivetrainKind.Rwd, 22_000, 140, 3900, 15.0, Demographics.Premium)]
    [InlineData("sedan", DrivetrainKind.Fwd, 12_500, 100, 2900, 22.0, Demographics.Family)]
    [InlineData("sedan", DrivetrainKind.Fwd, 9_000, 70, 2500, 31.0, Demographics.Commuter)]
    [InlineData("sedan", DrivetrainKind.Rwd, 18_000, 200, 3500, 16.0, Demographics.Sport)]
    public void A_cars_demographic_comes_from_how_it_left_the_factory(
        string body, DrivetrainKind drive, int msrp, int horsepower, int pounds, double mpg, string expected) =>
        Assert.Equal(expected, Demographics.Classify(body, drive, msrp, horsepower, pounds, mpg));

    /// <summary>The old segments left six of eighteen empty in every world; no demographic may be.</summary>
    [Fact]
    public void Every_demographic_has_cars_that_can_be_bought_used()
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var sim = TestContent.NewGame(seed: seed);
            var drawn = Enumerable.Range(0, 600)
                .Select(i => CarFactory.Create(sim.Content, sim.State.Catalog, new Core.SimRandom(seed * 10_000 + (ulong)i), i + 1, 1985))
                .GroupBy(sim.Guide.SegmentIdFor)
                .ToDictionary(group => group.Key, group => group.Count() / 600.0);

            foreach (var demographic in sim.Content.Segments)
            {
                Assert.True(drawn.GetValueOrDefault(demographic.Id) >= 0.02,
                    $"Seed {seed}: {demographic.Id} is {drawn.GetValueOrDefault(demographic.Id):P1} of used cars.");
            }
        }
    }

    [Fact]
    public void A_save_from_the_eighteen_segments_loads_with_six_demographics_at_normal()
    {
        var sim = TestContent.NewGame(seed: 5);
        sim.Market.MutableSegments.Clear();
        var old = new SegmentMarketState("sedan_upscale_import") { WholesaleIndex = 1.2 };
        sim.Market.MutableSegments.Add(old.SegmentId, old);

        string json = SaveSerializer.Serialize(sim.CreateSave())
            .Replace($"\"version\":{SaveData.CurrentVersion}", "\"version\":23", StringComparison.Ordinal);
        var restored = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));

        Assert.Equal(Demographics.All.Order(), restored.Market.Segments.Keys.Order());
        Assert.All(restored.Market.Segments.Values, segment => Assert.Equal(1.0, segment.WholesaleIndex));
    }

    [Fact]
    public void Demand_changes_who_walks_in()
    {
        var sim = TestContent.NewGame(seed: 5);
        double Share(string id) => Demographics.ShareOfShoppers(sim.Content, sim.Market, id);
        Assert.Equal(Demographics.ShoppersWithAWant, Demographics.All.Sum(Share), 6);

        double family = Share(Demographics.Family), offroad = Share(Demographics.Offroad);
        sim.Market.MutableSegments[Demographics.Family].RetailIndex = 1.2;
        Assert.True(Share(Demographics.Family) > family * 1.3);
        Assert.True(Share(Demographics.Offroad) < offroad);
    }
}
