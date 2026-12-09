using DealershipTycoon.Game.UI;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class VinAndHistoryTests
{
    [Fact]
    public void Generated_vins_follow_iso3779_check_digit_and_consistent_wmi()
    {
        string vin1 = VinGenerator.Generate(12, 1985, "m1", "sedan", "maker_a", "usa", "Rwd", "e1");
        string vin2 = VinGenerator.Generate(99, 1985, "m2", "pickup", "maker_a", "usa", "FourWd", "e2");
        string vinJp = VinGenerator.Generate(45, 1992, "m3", "hatchback", "maker_b", "japan", "Fwd", "e3");
        string vinClassic = VinGenerator.Generate(7, 1976, "m0", "coupe", "maker_a", "usa", "Rwd", "e0");

        Assert.Equal(17, vin1.Length);
        Assert.Equal(17, vin2.Length);
        Assert.Equal(17, vinJp.Length);
        Assert.Equal(13, vinClassic.Length);

        Assert.True(VinGenerator.IsValidCheckDigit(vin1));
        Assert.True(VinGenerator.IsValidCheckDigit(vin2));
        Assert.True(VinGenerator.IsValidCheckDigit(vinJp));

        // Consistent WMI for the same manufacturer & standard ISO exclusions (no I, O, Q).
        Assert.Equal(vin1[..3], vin2[..3]);
        Assert.StartsWith("J", vinJp);
        Assert.DoesNotContain('I', vin1);
        Assert.DoesNotContain('O', vin1);
        Assert.DoesNotContain('Q', vin1);
        Assert.Equal('F', vin1[9]); // 1985 NHTSA year code
        Assert.Equal('N', vinJp[9]); // 1992 NHTSA year code
    }

    [Fact]
    public void Used_car_odometers_are_specific_and_match_owner_history_totals()
    {
        var sim = TestContent.NewGame(seed: 77);
        var cars = Enumerable.Range(0, 25)
            .Select(_ => CarFactory.Create(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), sim.Clock.CurrentDate.Year))
            .ToList();

        Assert.All(cars, car =>
        {
            Assert.NotEqual(0, car.ActualMileage % 100);
            Assert.False(string.IsNullOrEmpty(car.Vin));
            Assert.NotEmpty(car.TitleHistory);
            Assert.Equal(car.ActualMileage, car.TitleHistory.Sum(t => t.MilesDriven));
            Assert.Equal(car.ActualMileage, car.TitleHistory[^1].OdometerAtEnd);
            Assert.All(car.TitleHistory, t => Assert.False(string.IsNullOrWhiteSpace(t.IncidentSummary)));
        });

        var newSpec = sim.State.Catalog.SpecsUpTo(sim.Clock.CurrentDate.Year).First();
        var fresh = CarFactory.CreateNew(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), newSpec);
        Assert.Equal(0, fresh.ActualMileage);
        Assert.False(string.IsNullOrEmpty(fresh.Vin));
        Assert.Equal("Clean", fresh.TitleBrand);
    }

    [Fact]
    public void Owner_history_records_miles_incidents_trade_ins_and_repossession_damage()
    {
        var sim = TestContent.NewGame(seed: 88);
        sim.State.Rules.MinSaleCondition = 0;
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));

        // 1. Wiki renders VIN and owner mileage / incident columns instead of raw #id
        var car = StoreLoanTests.AddUsedCar(sim);
        string wiki = new WikiPages(sim).Build("car:" + car.Id);
        Assert.Contains(car.Vin, wiki);
        Assert.DoesNotContain($"Individual car #{car.Id}", wiki);
        Assert.Contains("Miles driven", wiki);

        // 2. Trade-in preserves prior miles driven while attributing the trade-in to the customer
        var trade = CarFactory.Create(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), sim.Clock.CurrentDate.Year);
        int tradeMilesBefore = trade.ActualMileage;
        var seller = CustomerSystem.Spawn(sim, loanBuyer: false)!;
        PeopleDirectory.RecordTradeIn(sim, seller, trade, 3_500);
        Assert.Equal(tradeMilesBefore, trade.TitleHistory.Sum(t => t.MilesDriven));
        Assert.Equal("Traded in", trade.TitleHistory[^1].Event);

        // 3. Repossession logs repo miles driven and neglect / crash history
        var loanCar = StoreLoanTests.AddUsedCar(sim);
        int beforeLoanMiles = loanCar.ActualMileage;
        var borrower = CustomerSystem.Spawn(sim, loanBuyer: true)!;
        var loan = sim.CompleteLoanSale(borrower, loanCar, 0);
        sim.State.Rules.OwnsTowTruck = true;
        loan.Stopped = true;
        StoreLoanTests.RunOut(sim, loan);
        if (loan.Status == LoanStatus.Repossessed)
        {
            Assert.True(loanCar.ActualMileage > beforeLoanMiles);
            var repoEntry = loanCar.TitleHistory.Last();
            Assert.Equal("Repossessed by dealership", repoEntry.Event);
            Assert.True(repoEntry.MilesDriven > 0);
            Assert.Equal(loanCar.ActualMileage, repoEntry.OdometerAtEnd);
            Assert.False(string.IsNullOrWhiteSpace(repoEntry.IncidentSummary));
        }
    }

    [Fact]
    public void Legacy_v36_save_backfills_vins_and_history_and_v37_roundtrips_cleanly()
    {
        var sim = TestContent.NewGame(seed: 91);
        DemoSetup.Build(sim);
        sim.ProcessCommands();

        var v37Save = sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch };
        Assert.Equal(SaveData.CurrentVersion, v37Save.Version);
        Assert.All(v37Save.Extra.Cars, c => Assert.False(string.IsNullOrEmpty(c.Vin)));

        // Simulate loading a v36 save without VINs or per-owner mile breakdowns
        var strippedCars = v37Save.Extra.Cars
            .Select(c => c with
            {
                Vin = string.Empty,
                TitleHistory = c.TitleHistory
                    .Select(t => t with { MilesDriven = 0, OdometerAtEnd = 0, IncidentSummary = string.Empty })
                    .ToList(),
            })
            .ToList();
        var v36Save = v37Save with
        {
            Version = 36,
            Extra = v37Save.Extra with { Cars = strippedCars },
        };

        string v36Json = SaveSerializer.Serialize(v36Save);
        var loadedLegacy = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(v36Json));
        Assert.All(loadedLegacy.Cars.Values, c =>
        {
            Assert.False(string.IsNullOrEmpty(c.Vin));
            if (!c.IsFactoryNew && c.TitleHistory.Count > 0 && c.ActualMileage > 0)
            {
                Assert.Equal(c.ActualMileage, c.TitleHistory.Sum(t => t.MilesDriven));
                Assert.Equal(c.ActualMileage, c.TitleHistory[^1].OdometerAtEnd);
            }
        });

        string v37Json = SaveSerializer.Serialize(v37Save);
        var loadedCurrent = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(v37Json));
        string v37Resave = SaveSerializer.Serialize(loadedCurrent.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        Assert.Equal(v37Json, v37Resave);
    }
}
