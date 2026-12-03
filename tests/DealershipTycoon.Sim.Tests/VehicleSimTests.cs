using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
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

    [Fact]
    public void WorldCatalog_Generate_matches_incremental_AdvanceModelYear()
    {
        var incremental = WorldCatalogGenerator.Generate(TestContent.Database, careerSeed: 31415, targetYear: 1985);
        WorldCatalogGenerator.AdvanceModelYear(TestContent.Database, incremental, 1986);

        var direct = WorldCatalogGenerator.Generate(TestContent.Database, careerSeed: 31415, targetYear: 1986);

        Assert.Equal(direct.Manufacturers.Select(m => m.Id), incremental.Manufacturers.Select(m => m.Id));
        Assert.Equal(direct.Models.Select(m => m.Id), incremental.Models.Select(m => m.Id));
        Assert.Equal(direct.ModelYearSpecs.Select(s => s.Id), incremental.ModelYearSpecs.Select(s => s.Id));
        Assert.Equal(direct.Quirks.Select(q => (q.Id, q.TemplateId, q.TargetFamilyId)),
                     incremental.Quirks.Select(q => (q.Id, q.TemplateId, q.TargetFamilyId)));
    }

    [Fact]
    public void Symptoms_flag_overlapping_candidates_as_suspected_without_verifying_root_part()
    {
        var car = new Car(1, "sedan_a", 1984, 52_000, 72, "red", []);
        car.Part(PartId.CylinderHeadGasket).Health = 22;
        car.Part(PartId.CylinderHeadGasket).FaultState = PartFaultState.Failing;

        var rng = new SimRandom(42);
        var observed = SymptomEngine.ObserveOnAuctionPreview(TestContent.Database, car, rng, inspectorSkill: 0.95);
        if (observed.Count == 0)
        {
            observed = SymptomEngine.ObserveOnTestDrive(TestContent.Database, car, rng);
        }

        Assert.NotEmpty(car.ObservedSymptoms);
        Assert.Contains(car.Parts, p => p.Knowledge == PartKnowledge.Suspected);
        Assert.DoesNotContain(car.Parts, p => p.Knowledge == PartKnowledge.Verified);

        // Once the gasket is replaced, pruning clears the gasket-only symptoms.
        car.Part(PartId.CylinderHeadGasket).ReplaceWith(PartQualityTier.Upgraded, 100, car.ActualMileage, curesQuirk: true);
        SymptomEngine.PruneResolvedSymptoms(TestContent.Database, car);
        Assert.DoesNotContain("milky_oil", car.ObservedSymptoms);
    }

    [Fact]
    public void Lot_degradation_drains_weak_battery_creates_puddles_and_indoor_stall_protects_paint()
    {
        var sim = TestContent.NewGame(seed: 101);
        sim.State.Rules.Sandbox = true;
        var setupEvents = new List<SimEvent>();
        setupEvents.AddRange(InventoryTests.Run(sim, new PaintFloorCommand(0, new TileRect(10, 18, 12, 10), "asphalt")));
        setupEvents.AddRange(InventoryTests.Run(sim, new PlaceStallCommand(0, new TileCoord(12, 22), GridRotation.R180)));

        // Build an enclosed showroom around stall #2 so it is protected indoors.
        setupEvents.AddRange(InventoryTests.Run(sim, new BuildRoomCommand(0, new TileRect(24, 18, 10, 10), "showroom_tile", Direction.South)));
        setupEvents.AddRange(InventoryTests.Run(sim, new PlaceObjectCommand(0, "reception_desk", new TileCoord(26, 20), GridRotation.R0)));
        setupEvents.AddRange(InventoryTests.Run(sim, new PlaceStallCommand(0, new TileCoord(28, 22), GridRotation.R180)));
        Assert.DoesNotContain(setupEvents, e => e is CommandRejected);

        var outdoorCar = CarFactory.Create(sim.Content, sim.State.Catalog, new SimRandom(11), sim.State.NewId(), 1985);
        outdoorCar.Part(PartId.Battery).ExactHealth = 35;
        outdoorCar.Part(PartId.Battery).FaultState = PartFaultState.Failing;
        outdoorCar.Part(PartId.OilPumpSeals).ExactHealth = 28;
        outdoorCar.Part(PartId.OilPumpSeals).FaultState = PartFaultState.Failing;
        double startOutdoorPaint = outdoorCar.Part(PartId.BodyPanelsPaint).ExactHealth;

        var indoorCar = CarFactory.Create(sim.Content, sim.State.Catalog, new SimRandom(12), sim.State.NewId(), 1985);
        double startIndoorPaint = indoorCar.Part(PartId.BodyPanelsPaint).ExactHealth;

        var stalls = sim.World.Ground.Stalls.OrderBy(s => s.Id).ToList();
        sim.AcquireCar(outdoorCar, 1500, "test");
        sim.ParkCar(outdoorCar, stalls[0]);
        sim.AcquireCar(indoorCar, 1500, "test");
        sim.ParkCar(indoorCar, stalls[1]);

        for (int day = 0; day < 22; day++)
        {
            DailySystem.RunDay(sim);
        }

        Assert.True(outdoorCar.BatteryFlat);
        Assert.Equal("oil", outdoorCar.LotPuddleType);
        Assert.Contains("oil_puddle", outdoorCar.ObservedSymptoms);
        Assert.Contains("hard_cold_start", outdoorCar.ObservedSymptoms);
        Assert.True(outdoorCar.Part(PartId.BodyPanelsPaint).ExactHealth < startOutdoorPaint - 0.5);
        Assert.Equal(startIndoorPaint, indoorCar.Part(PartId.BodyPanelsPaint).ExactHealth, precision: 6);

        InventoryTests.Run(sim, new JumpStartCarCommand(outdoorCar.Id));
        Assert.False(outdoorCar.BatteryFlat);
        Assert.Equal(0, outdoorCar.DaysSinceStarted);
    }

    [Fact]
    public void MarketGuide_prices_bulletproof_premium_rollover_suspicion_and_salvage_floor()
    {
        var sim = TestContent.NewGame(seed: 77);
        var spec = sim.State.Catalog.ModelYearSpecs.First();

        var clean = new Car(1, spec.ModelId, 1985, 35_000, 82, "blue", []) { ModelYearSpecId = spec.Id };
        var bulletproof = new Car(2, spec.ModelId, 1985, 35_000, 82, "blue", []) { ModelYearSpecId = spec.Id };
        bulletproof.Part(PartId.CylinderHeadGasket).ReplaceWith(PartQualityTier.Upgraded, 100, 35_000, curesQuirk: true);
        bulletproof.Part(PartId.TimingSystem).ReplaceWith(PartQualityTier.Upgraded, 100, 35_000, curesQuirk: true);

        Assert.True(sim.Guide.Retail(bulletproof) > sim.Guide.Retail(clean));

        // High actual mileage on a 5-digit odometer shows as 15k displayed, but Wholesale sees true mileage and rough condition creates TMU suspicion.
        var freshRollover = new Car(3, spec.ModelId, 1982, 115_000, 72, "blue", []) { ModelYearSpecId = spec.Id };
        var roughRollover = new Car(4, spec.ModelId, 1982, 115_000, 44, "blue", []) { ModelYearSpecId = spec.Id };
        Assert.True(sim.Guide.Retail(freshRollover) > sim.Guide.Retail(roughRollover));
        Assert.True(sim.Guide.Wholesale(roughRollover) >= 250);
    }
}
