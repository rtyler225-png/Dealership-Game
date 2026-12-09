using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class MarketingCampaignTests
{
    [Fact]
    public void Starting_and_cancelling_campaigns_validates_duplicates_and_boosts_arrivals()
    {
        var sim = TestContent.NewGame(seed: 181);
        DemoSetup.Build(sim);
        sim.ProcessCommands();

        double baseMultiplier = CitySystem.TrafficArrivalMultiplier(sim);

        Assert.True(new StartCampaignCommand(MarketingCampaignKind.HighwayBillboard).Execute(sim).Succeeded);
        Assert.False(new StartCampaignCommand(MarketingCampaignKind.HighwayBillboard).Execute(sim).Succeeded);
        Assert.True(new StartCampaignCommand(MarketingCampaignKind.DistrictFlyers, "oakridge").Execute(sim).Succeeded);
        Assert.False(new StartCampaignCommand(MarketingCampaignKind.DistrictFlyers, "nonexistent").Execute(sim).Succeeded);

        Assert.Equal(2, sim.City.Campaigns.Count);
        Assert.Equal(85 + 95, CitySystem.DailyAdvertisingCost(sim));
        Assert.True(CitySystem.TrafficArrivalMultiplier(sim) > baseMultiplier);

        int id = sim.City.Campaigns[0].Id;
        Assert.True(new CancelCampaignCommand(id).Execute(sim).Succeeded);
        Assert.Single(sim.City.Campaigns);
        Assert.Equal(95, CitySystem.DailyAdvertisingCost(sim));
    }

    [Fact]
    public void District_flyers_bias_picked_shoppers_and_expire_after_duration()
    {
        var sim = TestContent.NewGame(seed: 182);
        Assert.True(new StartCampaignCommand(MarketingCampaignKind.WeekendBlowout).Execute(sim).Succeeded);
        Assert.True(new StartCampaignCommand(MarketingCampaignKind.DistrictFlyers, "pinehurst").Execute(sim).Succeeded);

        var pineBefore = sim.City.FindDistrict("pinehurst")!.Sentiment;
        int pineCount = 0;
        for (int i = 0; i < 60; i++)
        {
            var picked = CitySystem.PickShopperCitizen(sim, loanBuyer: false);
            if (picked?.DistrictId == "pinehurst") pineCount++;
        }
        Assert.True(pineCount >= 8, $"Expected boosted flyer pickups from Pinehurst, saw {pineCount}.");

        // Advance 3 days: WeekendBlowout expires after day 3, daily spend billed to Advertising
        for (int i = 0; i < SimTime.TicksPerDay * 3; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        Assert.DoesNotContain(sim.City.Campaigns, c => c.Kind == MarketingCampaignKind.WeekendBlowout);
        Assert.Contains(sim.City.Campaigns, c => c.Kind == MarketingCampaignKind.DistrictFlyers);
        Assert.Contains(sim.Ledger.Entries, e => e.Category == LedgerCategory.Advertising && e.Amount < 0);
        Assert.True(sim.City.FindDistrict("pinehurst")!.Sentiment > pineBefore);

        var sheet = DealershipAnalytics.BuildMonthlySpreadsheet(sim, 6, cashLedgerMode: false);
        Assert.Contains(sheet.Rows, r => r.Label == "Advertising & marketing" && r.Total < 0);
        var expSlices = DealershipAnalytics.BuildExpenseBreakdown(sim);
        Assert.Contains(expSlices, s => s.ColorKey == "advertising" && s.Amount > 0);
    }

    [Fact]
    public void Save_v40_round_trips_active_campaigns_and_v39_loads_cleanly()
    {
        var sim = TestContent.NewGame(seed: 183);
        Assert.True(new StartCampaignCommand(MarketingCampaignKind.RadioNewspaper).Execute(sim).Succeeded);

        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        var reloaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(save)));
        var ad = Assert.Single(reloaded.City.Campaigns);
        Assert.Equal(MarketingCampaignKind.RadioNewspaper, ad.Kind);
        Assert.Equal(160, CitySystem.DailyAdvertisingCost(reloaded));

        // Legacy v39 save (null Campaigns list)
        var v39 = save with
        {
            Version = 39,
            Extra = save.Extra with { City = save.Extra.City! with { Campaigns = null } },
        };
        var migrated = Simulation.FromSave(TestContent.Database, v39);
        Assert.Empty(migrated.City.Campaigns);
    }
}
