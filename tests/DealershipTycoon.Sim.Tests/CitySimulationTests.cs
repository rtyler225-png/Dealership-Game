using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class CitySimulationTests
{
    [Fact]
    public void New_game_initializes_six_districts_240_citizens_and_day0_snapshot()
    {
        var sim = TestContent.NewGame(seed: 171);
        Assert.Equal(6, sim.City.Districts.Count);
        Assert.Equal(240, sim.City.Citizens.Count);
        Assert.True(sim.City.TotalPopulation >= 25_000);
        Assert.Single(sim.City.DailyHistory);
        Assert.Equal(0, sim.City.DailyHistory[0].DayIndex);
        Assert.All(sim.City.Citizens, c =>
        {
            Assert.NotNull(sim.City.FindDistrict(c.DistrictId));
            Assert.InRange(c.CreditScore, 300, 850);
            Assert.True(c.AnnualIncome > 0);
        });
    }

    [Fact]
    public void Daily_tick_drives_commute_wear_in_market_need_and_city_snapshots()
    {
        var sim = TestContent.NewGame(seed: 272);
        DemoSetup.Build(sim);
        sim.ProcessCommands();

        var driver = sim.City.Citizens.First(c => c.VehicleStatus != CitizenVehicleStatus.NoCar);
        int startMiles = driver.VehicleMileage;

        for (int i = 0; i < SimTime.TicksPerDay * 4; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        Assert.True(driver.VehicleMileage > startMiles, "Daily commuting must add mileage to resident cars.");
        Assert.Equal(5, sim.City.DailyHistory.Count);
        Assert.True(sim.City.CumulativeLocalPayroll >= 0);
    }

    [Fact]
    public void Road_traffic_waves_drive_arrivals_unless_market_is_frozen()
    {
        var sim = TestContent.NewGame(seed: 373);
        DemoSetup.Build(sim);
        sim.ProcessCommands();

        // Advance to early quiet morning vs 5pm rush hour inside open hours or compare clock hours directly.
        while (sim.Clock.Hour != 10)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }
        double midMorningTraffic = CitySystem.CurrentRoadTrafficPerHour(sim);
        double midMorningArrivals = CustomerSystem.ArrivalsPerHour(sim);

        while (sim.Clock.Hour != 17)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }
        double rushTraffic = CitySystem.CurrentRoadTrafficPerHour(sim);
        double rushArrivals = CustomerSystem.ArrivalsPerHour(sim);

        Assert.True(rushTraffic > midMorningTraffic, "5pm rush hour should carry more passing vehicles than 10am.");
        Assert.True(rushArrivals != midMorningArrivals, "Walk-in rate should respond to road traffic.");

        sim.State.Rules.FreezeMarket = true;
        Assert.Equal(1.0, CitySystem.TrafficArrivalMultiplier(sim));
    }

    [Fact]
    public void Customer_spawn_draws_real_citizen_and_sale_updates_fleet_share_and_municipal_tax()
    {
        var sim = TestContent.NewGame(seed: 474);
        sim.State.Rules.MinSaleCondition = 0;
        var car = StoreLoanTests.AddUsedCar(sim);

        var buyer = CustomerSystem.Spawn(sim, loanBuyer: false)!;
        Assert.True(buyer.Customer!.CityCitizenId > 0);
        var citizen = sim.City.FindCitizen(buyer.Customer.CityCitizenId)!;
        var district = sim.City.FindDistrict(citizen.DistrictId)!;

        int salesBefore = sim.City.CumulativeDealerSales;
        long taxBefore = sim.City.CumulativeMunicipalTax;
        int distSalesBefore = district.DealerSalesCount;

        sim.CompleteSale(buyer, car, car.StickerPrice, 0);

        Assert.Equal(CitizenVehicleStatus.DealershipCar, citizen.VehicleStatus);
        Assert.Equal(car.ModelId, citizen.VehicleModelId);
        Assert.Equal(buyer.Customer.PersonProfileId, citizen.PersonProfileId);
        Assert.Equal(salesBefore + 1, sim.City.CumulativeDealerSales);
        Assert.True(sim.City.CumulativeMunicipalTax > taxBefore);
        Assert.Equal(distSalesBefore + 1, district.DealerSalesCount);
        Assert.True(district.DealershipFleetShare > 0);
        Assert.True(CitySystem.OverallDealershipFleetShare(sim) > 0);
    }

    [Fact]
    public void Predatory_loan_default_hurts_borrower_credit_and_home_district_sentiment()
    {
        var sim = TestContent.NewGame(seed: 575);
        var citizen = sim.City.Citizens.First(c => c.DistrictId == "crossroads");
        citizen.PersonProfileId = sim.State.NewId();
        var district = sim.City.FindDistrict("crossroads")!;
        int creditBefore = citizen.CreditScore;
        double distMoodBefore = district.Sentiment;

        CitySystem.RecordPredatoryOrDefaultImpact(sim, citizen.PersonProfileId, apr: 5.0, repossessed: true);

        Assert.True(citizen.CreditScore < creditBefore);
        Assert.Equal(CitizenVehicleStatus.NoCar, citizen.VehicleStatus);
        Assert.True(district.Sentiment < distMoodBefore);
        Assert.Equal(1, district.PredatoryIncidents);
        Assert.Equal(1, sim.City.CumulativePredatoryFallouts);
    }

    [Fact]
    public void City_state_round_trips_and_legacy_v37_save_backfills_cleanly()
    {
        var sim = TestContent.NewGame(seed: 676);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        for (int i = 0; i < SimTime.TicksPerDay * 2; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        // Round-trip v38
        string json = SaveSerializer.Serialize(sim.CreateSave());
        var reloaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
        Assert.Equal(SaveData.CurrentVersion, SaveSerializer.Deserialize(json).Version);
        Assert.Equal(sim.City.TotalPopulation, reloaded.City.TotalPopulation);
        Assert.Equal(sim.City.DailyHistory.Count, reloaded.City.DailyHistory.Count);
        Assert.Equal(sim.City.Citizens[0].VehicleMileage, reloaded.City.Citizens[0].VehicleMileage);
        Assert.NotEmpty(json);

        // Legacy pre-v38 backfill
        var legacy = sim.CreateSave() with
        {
            Version = 37,
            Extra = sim.CreateSave().Extra with { City = null },
        };
        var migrated = Simulation.FromSave(TestContent.Database, legacy);
        Assert.Equal(6, migrated.City.Districts.Count);
        Assert.Equal(240, migrated.City.Citizens.Count);
        Assert.Single(migrated.City.DailyHistory);

        // Analytics & TSV
        var kpis = CityAnalytics.BuildKpis(migrated, null);
        Assert.True(kpis.TotalPopulation > 0);
        var rows = CityAnalytics.BuildDistrictTable(migrated);
        Assert.Equal(6, rows.Count);
        string tsv = CityAnalytics.DistrictsToTsv(rows);
        Assert.Contains("Crossroads\t", tsv);
        var demo = CityAnalytics.BuildDemographics(migrated);
        Assert.Equal(5, demo.AgeBrackets.Count);
        Assert.Equal(4, demo.CreditBands.Count);
    }
}
