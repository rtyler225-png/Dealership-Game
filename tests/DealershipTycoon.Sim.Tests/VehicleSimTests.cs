using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class VehicleSimTests
{
    [Fact]
    public void Pre_game_catalog_generates_deterministic_industry_with_shared_hardware_and_capped_quirks()
    {
        var a = WorldCatalogGenerator.Generate(TestContent.Database, careerSeed: 4242, targetYear: 1985);
        var b = WorldCatalogGenerator.Generate(TestContent.Database, careerSeed: 4242, targetYear: 1985);

        Assert.InRange(a.Manufacturers.Count(m => !m.IsOrphan), 8, 12);
        Assert.InRange(a.Manufacturers.Count(m => m.IsOrphan), 0, 2);
        Assert.Equal(a.Manufacturers.Select(m => m.Name), b.Manufacturers.Select(m => m.Name));
        Assert.Equal(a.ModelYearSpecs.Count, b.ModelYearSpecs.Count);
        Assert.Equal(a.Quirks.Select(q => (q.TemplateId, q.TargetFamilyId)), b.Quirks.Select(q => (q.TemplateId, q.TargetFamilyId)));

        // Shared engine families across models.
        var enginesUsed = a.ModelYearSpecs.Select(s => s.EngineId).ToHashSet();
        Assert.True(a.Models.Count > enginesUsed.Count, "Models should reuse shared engine families.");

        // Zero stacked major powertrain flaws on any single spec.
        foreach (var spec in a.ModelYearSpecs)
        {
            int majorPowertrain = a.QuirksForSpec(spec).Count(q =>
                q.Severity == QuirkSeverity.Major && q.Scope is QuirkScope.Engine or QuirkScope.Transmission);
            Assert.True(majorPowertrain <= 1, $"Spec {spec.Id} stacked {majorPowertrain} major powertrain quirks.");
            Assert.InRange(spec.Horsepower, 50, 420);
            Assert.InRange(spec.CombinedMpg, 10, 46);
            Assert.InRange(spec.Msrp, 4800, 26000);
        }
    }

    [Fact]
    public void Engineering_stress_physics_penalizes_mismatched_hardware()
    {
        var catalog = WorldCatalogGenerator.Generate(TestContent.Database, careerSeed: 99, targetYear: 1985);
        var maker = catalog.Manufacturers[0];
        var chassis = catalog.Chassis.Values.First();

        var ironAlu = new EngineFamily("e1", maker.Id, "Iron/Alu", 1982, 1988, 2.8, CylinderLayout.V6,
            EngineMaterial.CastIron, EngineMaterial.Aluminum, ValvetrainKind.Ohv, false, TimingDriveKind.Chain,
            AspirationKind.Na, FuelDeliveryKind.Carb, 8.8, 5200, 140, 250, 0.70);
        var allIron = new EngineFamily("e2", maker.Id, "All Iron", 1982, 1988, 2.8, CylinderLayout.V6,
            EngineMaterial.CastIron, EngineMaterial.CastIron, ValvetrainKind.Ohv, false, TimingDriveKind.Chain,
            AspirationKind.Na, FuelDeliveryKind.Carb, 8.8, 5200, 140, 170, 0.70);

        var weakAuto = new TransmissionFamily("t1", maker.Id, "Light Auto", 1982, 1988,
            TransmissionKind.OverdriveAuto, 4, torqueCapacityLbFt: 220, hasExternalCooler: false, reliabilityBase: 0.70);

        var specHeavy = new ModelYearSpec("s1", "m1", maker.Id, ironAlu.Id, weakAuto.Id, chassis.Id, "Base", 1984, 3400, 140, 250, 11.5, 20.0, 9500, 5000);
        var specMild = new ModelYearSpec("s2", "m1", maker.Id, allIron.Id, weakAuto.Id, chassis.Id, "Base", 1984, 3400, 140, 170, 11.5, 20.0, 9500, 5000);

        var stressHigh = EngineeringPhysics.ComputeStressMultipliers(TestContent.Database, specHeavy, ironAlu, weakAuto, chassis);
        var stressLow = EngineeringPhysics.ComputeStressMultipliers(TestContent.Database, specMild, allIron, weakAuto, chassis);

        Assert.True(stressHigh[(int)PartId.CylinderHeadGasket] > stressLow[(int)PartId.CylinderHeadGasket]);
        Assert.True(stressHigh[(int)PartId.TransCoolerFluid] > stressLow[(int)PartId.TransCoolerFluid]);
        Assert.True(stressHigh[(int)PartId.TransmissionCore] > stressLow[(int)PartId.TransmissionCore]);
    }

    [Fact]
    public void Prior_life_cars_have_thirty_parts_and_survive_save_v4_roundtrip()
    {
        var sim = TestContent.NewGame(seed: 555);
        var rng = new SimRandom(555);
        var car = CarFactory.Create(sim.Content, sim.State.Catalog, rng, sim.State.NewId(), 1985);

        Assert.Equal(VehicleComponentCatalog.PartCount, car.Parts.Count);
        Assert.NotEmpty(car.ModelYearSpecId);
        Assert.NotEmpty(car.OwnerHistory);
        Assert.InRange(car.Condition, 8, 99);
        Assert.InRange(car.ActualMileage, 1500, 250_000);

        sim.State.Catalog.RecordKnownIssue("qrk_1", IssueDiscoverySource.ShopExperience, 3);
        sim.AcquireCar(car, sim.Guide.AuctionWholesale(car), "test");

        string json = SaveSerializer.Serialize(sim.CreateSave());
        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
        var restored = loaded.FindCar(car.Id)!;

        Assert.Equal(car.ModelYearSpecId, restored.ModelYearSpecId);
        Assert.Equal(car.ActualMileage, restored.ActualMileage);
        Assert.Equal(car.OwnerHistory, restored.OwnerHistory);
        Assert.Equal(car.Parts.Select(p => (p.PartId, p.Health, p.FaultState, p.QualityTier)),
                     restored.Parts.Select(p => (p.PartId, p.Health, p.FaultState, p.QualityTier)));
        Assert.True(loaded.State.Catalog.IsKnownIssue("qrk_1"));
    }

    [Fact]
    public void Advancing_model_year_past_1986_brings_in_emerging_manufacturers()
    {
        var catalog = WorldCatalogGenerator.Generate(TestContent.Database, careerSeed: 12, targetYear: 1985);
        Assert.DoesNotContain(catalog.Manufacturers, m => m.NationId == "emerging");

        WorldCatalogGenerator.AdvanceModelYear(TestContent.Database, catalog, 1986);
        Assert.Contains(catalog.Manufacturers, m => m.NationId == "emerging");
    }
}
