using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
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

    [Fact]
    public void DiagnosticEngine_misdiagnosis_parts_cannon_replaces_wrong_part_leaving_root_broken()
    {
        var sim = TestContent.NewGame(seed: 88);
        var spec = sim.State.Catalog.ModelYearSpecs.First();
        var rookTech = new StaffMember(99, "Rookie", "recon_tech", skill: 0.12, [], 60);
        var emptyTools = new HashSet<string>(StringComparer.Ordinal);
        var policy = new ReconPolicyRule(ReconPolicyBand.Retail, ReconPreset.StandardRetail);

        ReconPlan? misdiagPlan = null;
        Car? victimCar = null;
        for (int attempt = 1; attempt <= 60; attempt++)
        {
            var car = new Car(attempt, spec.ModelId, spec.Year, 68_000, 62, "red", []) { ModelYearSpecId = spec.Id };
            car.Part(PartId.CylinderHeadGasket).ExactHealth = 22;
            car.Part(PartId.CylinderHeadGasket).FaultState = PartFaultState.Failing;

            var plan = DiagnosticEngine.BuildReconPlan(
                sim.Content,
                sim.State.Catalog,
                car,
                rookTech,
                emptyTools,
                policy,
                deepTeardown: false,
                sim.Guide.Retail(car),
                new SimRandom((ulong)attempt * 97UL));

            if (plan.MisdiagnosedCount > 0)
            {
                misdiagPlan = plan;
                victimCar = car;
                break;
            }
        }

        Assert.NotNull(misdiagPlan);
        Assert.NotNull(victimCar);
        var wrongItem = misdiagPlan!.Items.First(i => i.IsMisdiagnosis);
        Assert.NotEqual(PartId.CylinderHeadGasket, wrongItem.PartId);
        Assert.Equal(PartId.CylinderHeadGasket, wrongItem.ActualRootPartId);

        DiagnosticEngine.ApplyPartRepair(sim.Content, sim.State.Catalog, victimCar!, wrongItem, new SimRandom(5), today: 1);
        // Parts cannon replaced the innocent part, while the real blown head gasket stays failing.
        Assert.Equal(PartFaultState.Failing, victimCar!.Part(PartId.CylinderHeadGasket).FaultState);
        Assert.Equal(PartFaultState.Healthy, victimCar.Part(wrongItem.PartId).FaultState);

        // Deep Teardown + full bay diagnostic equipment pinpoints the gasket directly.
        var fullTools = new HashSet<string>(["diag_engine", "diag_exhaust", "diag_ignition", "diag_electrical"], StringComparer.Ordinal);
        var teardownCar = new Car(200, spec.ModelId, spec.Year, 68_000, 62, "red", []) { ModelYearSpecId = spec.Id };
        teardownCar.Part(PartId.CylinderHeadGasket).ExactHealth = 22;
        teardownCar.Part(PartId.CylinderHeadGasket).FaultState = PartFaultState.Failing;
        var accurateTech = new StaffMember(100, "Ace", "recon_tech", skill: 0.85, ["careful"], 120);

        var accuratePlan = DiagnosticEngine.BuildReconPlan(
            sim.Content, sim.State.Catalog, teardownCar, accurateTech, fullTools, policy, deepTeardown: true, sim.Guide.Retail(teardownCar), new SimRandom(7));
        Assert.Contains(accuratePlan.Items, i => i.PartId == PartId.CylinderHeadGasket && !i.IsMisdiagnosis);
        Assert.Equal(PartKnowledge.Verified, teardownCar.Part(PartId.CylinderHeadGasket).Knowledge);
    }

    [Fact]
    public void Repair_tiers_apply_correct_health_bulletproof_clears_quirk_and_hack_patch_decays_and_unmasks()
    {
        var sim = TestContent.NewGame(seed: 55);
        var spec = sim.State.Catalog.ModelYearSpecs.First();

        var car = new Car(10, spec.ModelId, spec.Year, 75_000, 58, "silver", []) { ModelYearSpecId = spec.Id };
        car.Part(PartId.CylinderHeadGasket).ExactHealth = 20;
        car.Part(PartId.CylinderHeadGasket).FaultState = PartFaultState.Failing;
        car.Part(PartId.OilPumpSeals).ExactHealth = 24;
        car.Part(PartId.OilPumpSeals).FaultState = PartFaultState.Failing;

        DiagnosticEngine.ApplyPartRepair(
            sim.Content, sim.State.Catalog, car,
            new ReconPlanItem(PartId.CylinderHeadGasket, RepairTier.Upgraded, 400, 7.5, 500),
            new SimRandom(1), today: 3);
        Assert.Equal(100, car.Part(PartId.CylinderHeadGasket).Health);
        Assert.Equal(PartQualityTier.Upgraded, car.Part(PartId.CylinderHeadGasket).QualityTier);
        Assert.True(car.Part(PartId.CylinderHeadGasket).QuirkCured);

        // Hack/Patch temporarily hides OilPumpSeals from active symptoms while accelerating decay until unmasked.
        DiagnosticEngine.ApplyPartRepair(
            sim.Content, sim.State.Catalog, car,
            new ReconPlanItem(PartId.OilPumpSeals, RepairTier.HackPatch, 40, 1.4, 60),
            new SimRandom(2), today: 3);
        Assert.Equal(PartFaultState.Patched, car.Part(PartId.OilPumpSeals).FaultState);
        Assert.DoesNotContain(SymptomEngine.EvaluateActiveSymptoms(sim.Content, car), s => s.Id == "oil_puddle");

        bool unmasked = false;
        for (int day = 4; day <= 60; day++)
        {
            if (CascadeEngine.TickPatchedParts(sim.Content, car, day))
            {
                unmasked = true;
                break;
            }
        }

        Assert.True(unmasked);
        Assert.True(car.Part(PartId.OilPumpSeals).FaultState is PartFaultState.Failing or PartFaultState.Failed);
    }

    [Fact]
    public void New_stores_review_expensive_repairs_and_older_saves_keep_their_policies()
    {
        var sim = TestContent.NewGame();
        Assert.All(sim.State.ReconPolicies.Rules, rule =>
        {
            Assert.True(rule.EnableAutoCutoff);
            Assert.Equal(0.25, rule.AutoCutoffMaxPctOfRetail);
        });
        InventoryTests.Run(sim, new SetReconPolicyCommand(ReconPolicyBand.Budget, ReconPreset.QuickFlip, false, 0.4));

        var old = sim.CreateSave() with { Version = 17 };
        var restored = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(old)));
        var budget = restored.State.ReconPolicies.ForBand(ReconPolicyBand.Budget);
        Assert.False(budget.EnableAutoCutoff);
        Assert.Equal(0.4, budget.AutoCutoffMaxPctOfRetail);
        Assert.Equal(ReconPreset.QuickFlip, budget.Preset);
    }

    [Fact]
    public void Recon_policies_auto_wholesale_cutoff_pauses_expensive_car_until_approved_or_overridden()
    {
        var sim = CustomerTests.StockedLot(cars: 4, markup: 0.05, seed: 21);
        StaffTests.BuildStore(sim);
        StaffTests.Hire(sim, "recon_tech");

        // Enable aggressive auto-cutoff across all bands (any recon > 10% of retail pauses for sign-off).
        InventoryTests.Run(sim,
            new SetReconPolicyCommand(ReconPolicyBand.Budget, ReconPreset.QualityBulletproof, EnableAutoCutoff: true, AutoCutoffMaxPctOfRetail: 0.10),
            new SetReconPolicyCommand(ReconPolicyBand.Retail, ReconPreset.QualityBulletproof, EnableAutoCutoff: true, AutoCutoffMaxPctOfRetail: 0.10),
            new SetReconPolicyCommand(ReconPolicyBand.Premium, ReconPreset.QualityBulletproof, EnableAutoCutoff: true, AutoCutoffMaxPctOfRetail: 0.10));

        var car = sim.Cars.Values.First();
        car.Part(PartId.TransmissionCore).ExactHealth = 12;
        car.Part(PartId.TransmissionCore).FaultState = PartFaultState.Failed;
        car.Part(PartId.CylinderHeadGasket).ExactHealth = 18;
        car.Part(PartId.CylinderHeadGasket).FaultState = PartFaultState.Failing;

        InventoryTests.Run(sim, new SendToReconCommand(car.Id, DeepTeardown: true));
        var events = new List<SimEvent>();
        for (int i = 0; i < SimTime.TicksPerHour * 10; i++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }

        Assert.Contains(events, e => e is ReconApprovalNeeded app && app.CarId == car.Id);
        Assert.NotNull(car.ActiveReconPlan);
        Assert.True(car.ActiveReconPlan!.AwaitingApproval);
        Assert.NotEqual(CarStatus.InRecon, car.Status);

        // Player overrides TransmissionCore to Salvage and approves the plan -> finishes recon cleanly!
        InventoryTests.Run(sim,
            new SetReconPartTierCommand(car.Id, PartId.TransmissionCore, RepairTier.Salvage),
            new ApproveReconPlanCommand(car.Id));
        Assert.Contains(car.Id, sim.State.ReconQueue);
        Assert.False(car.ActiveReconPlan!.AwaitingApproval);
    }

    [Fact]
    public void Shop_repairs_discover_known_issues_and_boost_future_diagnosis_accuracy()
    {
        var sim = TestContent.NewGame(seed: 33);
        var (spec, quirk) = sim.State.Catalog.ModelYearSpecs
            .SelectMany(s => sim.State.Catalog.QuirksForSpec(s).Select(q => (Spec: s, Quirk: q)))
            .First(x => x.Quirk.Scope == QuirkScope.Engine && !sim.State.Catalog.IsKnownIssue(x.Quirk.Id));

        var car = new Car(50, spec.ModelId, spec.Year, 70_000, 65, "green", []) { ModelYearSpecId = spec.Id };
        car.MutableActiveQuirkIds.Add(quirk.Id);
        car.Part(quirk.TargetPartId).ExactHealth = 20;
        car.Part(quirk.TargetPartId).FaultState = PartFaultState.Failing;

        Assert.False(sim.State.Catalog.IsKnownIssue(quirk.Id));
        string? discovered = DiagnosticEngine.ApplyPartRepair(
            sim.Content,
            sim.State.Catalog,
            car,
            new ReconPlanItem(quirk.TargetPartId, RepairTier.Oem, 200, 3.0, 260, isMisdiagnosis: false),
            new SimRandom(9),
            today: 4);

        Assert.Equal(quirk.Id, discovered);
        Assert.True(sim.State.Catalog.IsKnownIssue(quirk.Id));
    }

    [Fact]
    public void CascadeEngine_triggers_live_cascades_and_syncs_legacy_defects_without_multi_part_exploit()
    {
        var sim = TestContent.NewGame(seed: 66);
        var spec = sim.State.Catalog.ModelYearSpecs.First();

        var car = new Car(90, spec.ModelId, spec.Year, 80_000, 60, "white", [new CarDefect("rough_engine", true)])
        {
            ModelYearSpecId = spec.Id,
        };
        car.Part(PartId.CylinderHeadGasket).ExactHealth = 18;
        car.Part(PartId.CylinderHeadGasket).FaultState = PartFaultState.Failing;
        car.Part(PartId.CarbEfi).ExactHealth = 22;
        car.Part(PartId.CarbEfi).FaultState = PartFaultState.Failing;
        car.Part(PartId.Radiator).ExactHealth = 10;
        car.Part(PartId.Radiator).FaultState = PartFaultState.Failed;

        // Fixing only CarbEfi must NOT wipe out the shared rough_engine bridge defect while the head gasket is still failing!
        DiagnosticEngine.ApplyPartRepair(
            sim.Content, sim.State.Catalog, car,
            new ReconPlanItem(PartId.CarbEfi, RepairTier.Oem, 200, 3.0, 250),
            new SimRandom(1), today: 2);
        Assert.Contains(car.Defects, d => d.DefectId == "rough_engine");

        DiagnosticEngine.ApplyPartRepair(
            sim.Content, sim.State.Catalog, car,
            new ReconPlanItem(PartId.CylinderHeadGasket, RepairTier.Oem, 350, 6.5, 450),
            new SimRandom(2), today: 2);
        Assert.DoesNotContain(car.Defects, d => d.DefectId == "rough_engine");

        // Driving on a failed radiator causes live overheat cascades eventually.
        int totalCascades = 0;
        for (int i = 0; i < 40; i++)
        {
            car.Part(PartId.Radiator).ExactHealth = 8;
            car.Part(PartId.Radiator).FaultState = PartFaultState.Failed;
            totalCascades += CascadeEngine.RollTestDriveCascade(sim.Content, sim.State.Catalog, car, new SimRandom((ulong)(i + 1)));
        }

        Assert.True(totalCascades > 0);
    }

    [Fact]
    public void Perceived_health_and_book_value_hide_unknown_internal_state_and_sim_validates_repair_tiers()
    {
        var sim = TestContent.NewGame(seed: 91);
        var spec = sim.State.Catalog.ModelYearSpecs.First();

        var healthyCar = new Car(101, spec.ModelId, 1981, 65_000, 72, "blue", []) { ModelYearSpecId = spec.Id };
        var hiddenHurtCar = new Car(102, spec.ModelId, 1981, 65_000, 72, "blue", []) { ModelYearSpecId = spec.Id };
        hiddenHurtCar.Part(PartId.CylinderHeadGasket).ExactHealth = 18;
        hiddenHurtCar.Part(PartId.CylinderHeadGasket).FaultState = PartFaultState.Failing;
        hiddenHurtCar.Part(PartId.TransmissionCore).ExactHealth = 20;
        hiddenHurtCar.Part(PartId.TransmissionCore).FaultState = PartFaultState.Failed;

        // Public book and uninspected bars never leak unknown internal mechanical health.
        Assert.Equal(sim.Guide.Retail(healthyCar), sim.Guide.Retail(hiddenHurtCar));
        Assert.True(sim.Guide.TrueRetail(hiddenHurtCar) < sim.Guide.TrueRetail(healthyCar));
        Assert.Null(hiddenHurtCar.PerceivedSystemHealth(VehicleSystem.EngineCore, sim.Content));
        Assert.NotNull(hiddenHurtCar.PerceivedSystemHealth(VehicleSystem.BodyFrameInterior, sim.Content));

        // A misdiagnosed (healthy but "Diagnosed") part shows the tech's belief, exactly like a correctly diagnosed one.
        var misdiagnosed = new Car(105, spec.ModelId, 1981, 65_000, 72, "blue", []) { ModelYearSpecId = spec.Id };
        misdiagnosed.Part(PartId.TransmissionCore).Knowledge = PartKnowledge.Diagnosed;
        var correctlyDiagnosed = new Car(106, spec.ModelId, 1981, 65_000, 72, "blue", []) { ModelYearSpecId = spec.Id };
        correctlyDiagnosed.Part(PartId.TransmissionCore).ExactHealth = 20;
        correctlyDiagnosed.Part(PartId.TransmissionCore).FaultState = PartFaultState.Failed;
        correctlyDiagnosed.Part(PartId.TransmissionCore).Knowledge = PartKnowledge.Diagnosed;
        var transSystem = VehicleComponentCatalog.SystemOf(PartId.TransmissionCore);
        Assert.Equal(
            correctlyDiagnosed.PerceivedSystemHealth(transSystem, sim.Content),
            misdiagnosed.PerceivedSystemHealth(transSystem, sim.Content));

        // Rollover cue depends strictly on visible mileage/condition/age cues, not hidden ActualMileage.
        var wornLowCluster = new Car(103, spec.ModelId, 1978, 125_000, 48, "tan", []) { ModelYearSpecId = spec.Id };
        var wornLowUncapped = new Car(104, spec.ModelId, 1978, 25_000, 48, "tan", []) { ModelYearSpecId = spec.Id };
        Assert.Equal(wornLowUncapped.ShowsRolloverCue(1985), wornLowCluster.ShowsRolloverCue(1985));
        Assert.True(wornLowCluster.ShowsRolloverCue(1985));

        // Sim validates repair tiers independently of the UI.
        hiddenHurtCar.ActiveReconPlan = new ReconPlan();
        sim.State.MutableCars.Add(hiddenHurtCar.Id, hiddenHurtCar);
        Assert.False(sim.SetReconPartTier(hiddenHurtCar.Id, PartId.Tires, RepairTier.Rebuild).Succeeded);
        Assert.False(sim.SetReconPartTier(hiddenHurtCar.Id, PartId.Brakes, RepairTier.HackPatch).Succeeded);
        Assert.True(sim.SetReconPartTier(hiddenHurtCar.Id, PartId.CylinderHeadGasket, RepairTier.HackPatch).Succeeded);

        // Multi-word model names preserve words before generation suffixes.
        Assert.Equal("Grand Marquis", WorldCatalogGenerator.StripGenerationSuffix("Grand Marquis II"));
        Assert.Equal("Town Country", WorldCatalogGenerator.StripGenerationSuffix("Town Country Mk2"));
        Assert.Equal("Grand Marquis", WorldCatalogGenerator.StripGenerationSuffix("Grand Marquis"));
    }
}
