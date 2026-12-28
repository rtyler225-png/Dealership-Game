using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.State;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

/// <summary>
/// Automated multi-AI architecture guardrails so rules stay enforced by CI instead of docs alone:
/// 1. Deterministic RNG only (no System.Random in sim code).
/// 2. Read-only sim boundary for presentation code (no public mutators or mutable public collections on domain types).
/// 3. IDs instead of direct cross-entity object references.
/// 4. Complete, deterministic save/load round-trip.
/// 5. Driving pathfinding respects occupied stalls when an aisle exists.
/// </summary>
public partial class ArchitectureTests
{
    [GeneratedRegex(@"\bSystem\.Random\b|\bnew\s+Random\s*\(|\bRandom\.Shared\b")]
    private static partial Regex ForbiddenRandomPattern();

    [Fact]
    public void Sim_code_never_uses_system_random()
    {
        string simRoot = Path.Combine(TestContent.RepoRoot, "src", "DealershipTycoon.Sim");
        var files = Directory.GetFiles(simRoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

        var violations = new List<string>();
        foreach (string file in files)
        {
            string codeOnly = string.Join('\n', File.ReadAllLines(file).Select(line =>
            {
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                return comment >= 0 ? line[..comment] : line;
            }));
            if (ForbiddenRandomPattern().IsMatch(codeOnly))
            {
                violations.Add(Path.GetRelativePath(TestContent.RepoRoot, file));
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Sim_domain_types_have_no_public_mutators()
    {
        string[] domainNamespaces =
        [
            "DealershipTycoon.Sim.Catalog",
            "DealershipTycoon.Sim.Vehicles",
            "DealershipTycoon.Sim.Inventory",
            "DealershipTycoon.Sim.Market",
            "DealershipTycoon.Sim.Parts",
            "DealershipTycoon.Sim.State",
            "DealershipTycoon.Sim.Economy",
            "DealershipTycoon.Sim.People",
            "DealershipTycoon.Sim.Deals",
            "DealershipTycoon.Sim.Grid",
            "DealershipTycoon.Sim.City",
        ];

        var domainTypes = typeof(SimState).Assembly
            .GetTypes()
            .Where(t => t.IsPublic
                        && !t.IsEnum
                        && !(t.IsAbstract && t.IsSealed)
                        && !typeof(Delegate).IsAssignableFrom(t)
                        && !typeof(Exception).IsAssignableFrom(t)
                        && t.Namespace is { } ns
                        && domainNamespaces.Any(prefix => ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal))
                        && t != typeof(MarketGuide))
            .OrderBy(t => t.FullName)
            .ToList();

        Assert.True(domainTypes.Count >= 25, $"Expected >=25 discovered domain types, found {domainTypes.Count}.");

        Type[] mutableCollectionDefs =
        [
            typeof(List<>),
            typeof(Dictionary<,>),
            typeof(SortedDictionary<,>),
            typeof(HashSet<>),
            typeof(Queue<>),
            typeof(Stack<>),
            typeof(IList<>),
            typeof(ICollection<>),
            typeof(ISet<>),
        ];

        var violations = new List<string>();
        foreach (var type in domainTypes)
        {
            foreach (var prop in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (prop.SetMethod is { IsPublic: true } setMethod)
                {
                    bool isInitOnly = setMethod.ReturnParameter
                        .GetRequiredCustomModifiers()
                        .Contains(typeof(IsExternalInit));
                    if (!isInitOnly)
                    {
                        violations.Add($"{type.Name}.{prop.Name} has a public setter");
                    }
                }

                var propType = prop.PropertyType;
                if (propType.IsArray || (propType.IsGenericType && mutableCollectionDefs.Contains(propType.GetGenericTypeDefinition())))
                {
                    violations.Add($"{type.Name}.{prop.Name} exposes mutable collection {propType.Name}");
                }
            }

            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (!field.IsInitOnly && !type.IsValueType)
                {
                    violations.Add($"{type.Name}.{field.Name} is a mutable public field");
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Entity_types_use_ids_not_direct_cross_entity_references()
    {
        string[] entityNamespaces =
        [
            "DealershipTycoon.Sim.Catalog",
            "DealershipTycoon.Sim.Vehicles",
            "DealershipTycoon.Sim.Inventory",
            "DealershipTycoon.Sim.Market",
            "DealershipTycoon.Sim.Parts",
            "DealershipTycoon.Sim.Economy",
            "DealershipTycoon.Sim.People",
            "DealershipTycoon.Sim.Deals",
            "DealershipTycoon.Sim.City",
        ];

        Type[] excludedAggregateRoots =
        [
            typeof(WorldCatalog),
            typeof(Ledger),
            typeof(ReconPolicies),
            typeof(MarketGuide),
            typeof(MarketState),
            typeof(PartsMarketState),
            typeof(AuctionHouse),
            typeof(CityState),
        ];

        var entityTypes = typeof(SimState).Assembly
            .GetTypes()
            .Where(t => !t.IsEnum
                        && !(t.IsAbstract && t.IsSealed)
                        && !t.IsNestedPrivate
                        && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null
                        && !typeof(Delegate).IsAssignableFrom(t)
                        && !typeof(Exception).IsAssignableFrom(t)
                        && !excludedAggregateRoots.Contains(t)
                        && t.Namespace is { } ns
                        && entityNamespaces.Any(prefix => ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal)))
            .ToArray();

        Assert.True(entityTypes.Length >= 18, $"Expected >=18 auto-discovered entity types, found {entityTypes.Length}.");

        HashSet<Type> forbiddenTargetEntities =
        [
            typeof(Car),
            typeof(ParkingStall),
            typeof(PlacedObject),
            typeof(StaffMember),
            typeof(Person),
            typeof(AuctionLot),
            typeof(Deal),
            typeof(Manufacturer),
            typeof(EngineFamily),
            typeof(TransmissionFamily),
            typeof(ChassisPlatform),
            typeof(VehicleModel),
            typeof(ModelYearSpec),
            typeof(CatalogQuirk),
        ];

        var violations = new List<string>();
        foreach (var type in entityTypes)
        {
            foreach (var prop in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (ReferencesForbidden(prop.PropertyType, forbiddenTargetEntities))
                {
                    violations.Add($"Property {type.Name}.{prop.Name} references {prop.PropertyType.Name}");
                }
            }

            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (ReferencesForbidden(field.FieldType, forbiddenTargetEntities))
                {
                    violations.Add($"Field {type.Name}.{field.Name} references {field.FieldType.Name}");
                }
            }
        }

        Assert.Empty(violations);
    }

    private static bool ReferencesForbidden(Type type, HashSet<Type> forbidden)
    {
        if (forbidden.Contains(type))
        {
            return true;
        }

        if (type.IsArray && type.GetElementType() is { } elem && forbidden.Contains(elem))
        {
            return true;
        }

        if (type.IsGenericType)
        {
            return type.GetGenericArguments().Any(arg => ReferencesForbidden(arg, forbidden));
        }

        return false;
    }

    [Fact]
    public void Populated_save_load_roundtrip_is_exact_and_deterministic()
    {
        var sim = TestContent.NewGame(seed: 777);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        for (int i = 0; i < 300; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        var firstCar = sim.Cars.Values.First();
        firstCar.ActiveReconPlan = new DealershipTycoon.Sim.Vehicles.ReconPlan
        {
            DeepTeardown = true,
            AwaitingApproval = true,
            EstimatedTotalCost = 650,
            ProjectedRetailGain = 820,
            DiagnosedCount = 1,
        };
        firstCar.ActiveReconPlan.MutableItems.Add(new DealershipTycoon.Sim.Vehicles.ReconPlanItem(
            DealershipTycoon.Sim.Vehicles.PartId.Brakes,
            DealershipTycoon.Sim.Vehicles.RepairTier.Oem,
            155,
            2.0,
            240));
        firstCar.Part(DealershipTycoon.Sim.Vehicles.PartId.OilPumpSeals).ApplyHackPatch(sim.Today);
        sim.State.ReconPolicies.ForBand(DealershipTycoon.Sim.Vehicles.ReconPolicyBand.Budget).EnableAutoCutoff = true;

        string originalJson = SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        var loadedA = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(originalJson));
        var loadedB = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(originalJson));
        string immediateResaveJson = SaveSerializer.Serialize(loadedA.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });

        Assert.Equal(originalJson, immediateResaveJson);
        Assert.Equal(sim.State.CareerSeed, loadedA.State.CareerSeed);
        Assert.Equal(sim.Clock.DaysPerMonth, loadedA.Clock.DaysPerMonth);
        Assert.Equal(sim.Market.PrimeRate, loadedA.Market.PrimeRate);
        Assert.Equal(sim.Market.Segments.Count, loadedA.Market.Segments.Count);
        Assert.Equal(sim.PartsMarket.Categories.Count, loadedA.PartsMarket.Categories.Count);
        Assert.Equal(sim.PartsMarket.TotalStockUnits, loadedA.PartsMarket.TotalStockUnits);
        Assert.Equal(sim.Staff.Select(s => s.Specialty), loadedA.Staff.Select(s => s.Specialty));
        Assert.Equal(sim.State.Catalog.Manufacturers.Count, loadedA.State.Catalog.Manufacturers.Count);
        Assert.Equal(sim.State.Catalog.ModelYearSpecs.Count, loadedA.State.Catalog.ModelYearSpecs.Count);
        Assert.Equal(sim.State.Catalog.Quirks.Count, loadedA.State.Catalog.Quirks.Count);
        Assert.Equal(sim.State.ReconPolicies.Rules.Select(r => (r.Band, r.Preset, r.EnableAutoCutoff, r.AutoCutoffMaxPctOfRetail)),
                     loadedA.State.ReconPolicies.Rules.Select(r => (r.Band, r.Preset, r.EnableAutoCutoff, r.AutoCutoffMaxPctOfRetail)));
        Assert.Equal(sim.Clock.Tick, loadedA.Clock.Tick);
        Assert.Equal(sim.Ledger.Cash, loadedA.Ledger.Cash);
        Assert.Equal(sim.Ledger.FloorplanBalance, loadedA.Ledger.FloorplanBalance);
        Assert.Equal(sim.State.Reputation, loadedA.State.Reputation);
        Assert.Equal(sim.World.VehicleEntry, loadedA.World.VehicleEntry);
        Assert.Equal(sim.World.VehicleExit, loadedA.World.VehicleExit);
        Assert.Equal(sim.Cars.Keys.Order(), loadedA.Cars.Keys.Order());
        foreach (var car in sim.Cars.Values)
        {
            var restored = loadedA.FindCar(car.Id)!;
            Assert.Equal(car.ModelYearSpecId, restored.ModelYearSpecId);
            Assert.Equal(car.ActualMileage, restored.ActualMileage);
            Assert.Equal(car.OwnerHistory, restored.OwnerHistory);
            Assert.Equal(car.ActiveQuirkIds, restored.ActiveQuirkIds);
            Assert.Equal(car.ObservedSymptoms, restored.ObservedSymptoms);
            Assert.Equal(car.BatteryFlat, restored.BatteryFlat);
            Assert.Equal(car.LotPuddleType, restored.LotPuddleType);
            Assert.Equal(car.DaysSinceStarted, restored.DaysSinceStarted);
            Assert.Equal(car.DeepTeardownRequested, restored.DeepTeardownRequested);
            Assert.Equal(car.ActiveReconPlan?.Items.Select(i => (i.PartId, i.Tier, i.EstimatedCost, i.Completed)),
                         restored.ActiveReconPlan?.Items.Select(i => (i.PartId, i.Tier, i.EstimatedCost, i.Completed)));
            Assert.Equal(car.Defects.Select(d => (d.DefectId, d.Known)),
                         restored.Defects.Select(d => (d.DefectId, d.Known)));
            Assert.Equal(car.Parts.Select(p => (p.PartId, p.Health, p.ExactHealth, p.FaultState, p.QualityTier, p.InstalledMileage, p.LastServicedMileage, p.Knowledge, p.QuirkCured, p.PatchedDay)),
                         restored.Parts.Select(p => (p.PartId, p.Health, p.ExactHealth, p.FaultState, p.QualityTier, p.InstalledMileage, p.LastServicedMileage, p.Knowledge, p.QuirkCured, p.PatchedDay)));
        }
        Assert.Equal(sim.State.AuctionCars.Keys.Order(), loadedA.State.AuctionCars.Keys.Order());
        Assert.Equal(sim.State.Auction.Lots.Select(l => (l.Id, l.CarId, l.House, l.Status)), loadedA.State.Auction.Lots.Select(l => (l.Id, l.CarId, l.House, l.Status)));
        Assert.Equal(sim.Staff.Select(s => s.Id), loadedA.Staff.Select(s => s.Id));
        Assert.Equal(sim.World.Ground.Stalls.OrderBy(s => s.Id).Select(s => (s.Id, s.Role, s.CarId)),
                     loadedA.World.Ground.Stalls.OrderBy(s => s.Id).Select(s => (s.Id, s.Role, s.CarId)));

        // Both restored simulations must advance identically across future ticks.
        for (int i = 0; i < 400; i++)
        {
            loadedA.Tick();
            loadedB.Tick();
        }

        string jsonA = SaveSerializer.Serialize(loadedA.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        string jsonB = SaveSerializer.Serialize(loadedB.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        Assert.Equal(loadedA.State.Random.GetState(), loadedB.State.Random.GetState());
        Assert.Equal(loadedA.Ledger.Cash, loadedB.Ledger.Cash);
        Assert.Equal(loadedA.Cars.Keys.Order(), loadedB.Cars.Keys.Order());
        Assert.Equal(jsonA, jsonB);
    }

    [Fact]
    public void Save_load_preserves_full_simulation_trajectory_against_unsaved_original()
    {
        var original = TestContent.NewGame(seed: 808);
        DemoSetup.Build(original);
        original.ProcessCommands();

        // Advance cleanly through day 1 into quiet overnight closed hours (next day 08:00 before opening).
        for (int i = 0; i < SimTime.TicksPerDay; i++)
        {
            original.Tick();
            original.DrainEvents([]);
        }

        Assert.Empty(original.People);
        Assert.Empty(original.Vehicles);
        string saveJson = SaveSerializer.Serialize(original.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(saveJson));

        for (int i = 0; i < SimTime.TicksPerDay * 3; i++)
        {
            original.Tick();
            original.DrainEvents([]);
            loaded.Tick();
            loaded.DrainEvents([]);
        }

        string finalOriginalJson = SaveSerializer.Serialize(original.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        string finalLoadedJson = SaveSerializer.Serialize(loaded.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        Assert.Equal(original.State.Random.GetState(), loaded.State.Random.GetState());
        Assert.Equal(original.Ledger.Cash, loaded.Ledger.Cash);
        Assert.Equal(finalOriginalJson, finalLoadedJson);
    }

    [Fact]
    public void Driving_path_avoids_occupied_stalls_when_aisle_exists()
    {
        var sim = TestContent.NewGame(seed: 1);
        sim.State.Rules.Sandbox = true;
        InventoryTests.Run(sim, new PaintFloorCommand(0, new TileRect(8, 18, 25, 16), "asphalt"));

        // Three stalls in a row along X: start (10,22), middle occupied blocker (14,22), goal (18,22).
        InventoryTests.Run(sim,
            new PlaceStallCommand(0, new TileCoord(10, 22), GridRotation.R180),
            new PlaceStallCommand(0, new TileCoord(14, 22), GridRotation.R180),
            new PlaceStallCommand(0, new TileCoord(18, 22), GridRotation.R180));

        var stalls = sim.World.Ground.Stalls.OrderBy(s => s.Rect.X).ToList();
        var startStall = stalls[0];
        var blockerStall = stalls[1];
        var goalStall = stalls[2];

        startStall.CarId = 101;
        blockerStall.CarId = 102;

        var path = sim.NavOn(0).FindPath(
            TileCoord.FromWorld(startStall.Center),
            TileCoord.FromWorld(goalStall.Center),
            NavMode.Drive);

        Assert.NotNull(path);
        var blockerTiles = blockerStall.Rect.Tiles().ToHashSet();
        Assert.DoesNotContain(path, tile => blockerTiles.Contains(tile));
    }

    [Fact]
    public void Game_version_matches_builds_doc_and_project_settings()
    {
        string buildsPath = Path.Combine(TestContent.RepoRoot, "docs", "builds.md");
        string buildsText = File.ReadAllText(buildsPath);
        var matches = Regex.Matches(buildsText, @"^## Build (\d+)\b", RegexOptions.Multiline);
        Assert.NotEmpty(matches);
        int latestDocBuild = matches.Max(m => int.Parse(m.Groups[1].Value));
        Assert.Equal(GameVersion.Build, latestDocBuild);

        string projectGodotPath = Path.Combine(TestContent.RepoRoot, "game", "project.godot");
        string projectGodotText = File.ReadAllText(projectGodotPath);
        Assert.Contains($"config/version=\"{GameVersion.ProjectVersion}\"", projectGodotText);
    }
}
