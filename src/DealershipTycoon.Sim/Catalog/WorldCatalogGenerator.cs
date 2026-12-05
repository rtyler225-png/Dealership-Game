using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Catalog;

/// <summary>
/// Software Inc–style industry history generator. Simulates 1970 through the scenario start year (and advances
/// year-by-year thereafter) using era-indexed national profiles, Company DNA, shared hardware families,
/// and 3-layer constrained procedural flaws.
/// </summary>
public static class WorldCatalogGenerator
{
    private const int StartHistoryYear = 1970;
    private const ulong CatalogSalt = 0x574F524C44434154UL;

    public static WorldCatalog Generate(ContentDatabase content, ulong careerSeed, int targetYear,
        CareerNaming naming = CareerNaming.Expanded)
    {
        var initRng = new SimRandom(careerSeed ^ CatalogSalt);
        var catalog = new WorldCatalog(careerSeed, StartHistoryYear, naming);

        var usedBrandNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedModelNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 10 active makers (4 USA, 3 Japan, 3 Europe) + 1 bankrupt orphan maker (USA or Europe).
        SpawnNationMakers(content, catalog, initRng, "usa", 4, StartHistoryYear, bankruptInYear: null, usedBrandNames, usedModelNames);
        SpawnNationMakers(content, catalog, initRng, "japan", 3, StartHistoryYear, bankruptInYear: null, usedBrandNames, usedModelNames);
        SpawnNationMakers(content, catalog, initRng, "europe", 3, StartHistoryYear, bankruptInYear: null, usedBrandNames, usedModelNames);

        string orphanNation = initRng.Chance(0.55) ? "usa" : "europe";
        int bankruptYear = initRng.Range(1979, 1985);
        SpawnNationMakers(content, catalog, initRng, orphanNation, 1, StartHistoryYear, bankruptYear, usedBrandNames, usedModelNames);

        for (int year = StartHistoryYear; year <= targetYear; year++)
        {
            AdvanceModelYear(content, catalog, year);
        }

        catalog.CurrentIndustryYear = targetYear;
        return catalog;
    }

    public static void AdvanceModelYear(ContentDatabase content, WorldCatalog catalog, int year)
    {
        var rng = new SimRandom(catalog.CareerSeed ^ CatalogSalt ^ ((ulong)year * 0x9E3779B97F4A7C15UL));
        var usedBrands = catalog.Manufacturers.Select(m => m.CatalogName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var usedModels = catalog.Models.Select(m => m.CatalogName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        AdvanceModelYear(content, catalog, year, rng, usedBrands, usedModels);
        catalog.CurrentIndustryYear = year;
        GenerationLabels.Refresh(catalog);
    }

    private static void AdvanceModelYear(
        ContentDatabase content,
        WorldCatalog catalog,
        int year,
        SimRandom rng,
        HashSet<string> usedBrands,
        HashSet<string> usedModels)
    {
        // Emerging-market entrants arrive on or after their scheduled entry year.
        if (content.Nations.TryGet("emerging", out var emerging)
            && year >= emerging.FirstEntryYear
            && catalog.Manufacturers.All(m => m.NationId != "emerging"))
        {
            SpawnNationMakers(content, catalog, rng, "emerging", 2, year, bankruptInYear: null, usedBrands, usedModels);
        }

        foreach (var maker in catalog.Manufacturers)
        {
            if (maker.DefunctYear is { } defunct && year > defunct)
            {
                continue;
            }

            if (year < maker.FoundedYear)
            {
                continue;
            }

            var nation = content.Nations.Get(maker.NationId);
            var era = EngineeringPhysics.InterpolateEra(nation, year);

            EnsureHardwareFamiliesForYear(content, catalog, maker, nation, era, year, rng);
            EnsureModelsAndSpecsForYear(content, catalog, maker, nation, era, year, rng, usedModels);
        }
    }

    private static void SpawnNationMakers(
        ContentDatabase content,
        WorldCatalog catalog,
        SimRandom rng,
        string nationId,
        int count,
        int foundedYear,
        int? bankruptInYear,
        HashSet<string> usedBrandNames,
        HashSet<string> usedModelNames)
    {
        var nation = content.Nations.Get(nationId);
        var era = EngineeringPhysics.InterpolateEra(nation, foundedYear);
        var names = content.NationNamePools.Get(nationId);
        var namePool = names.BrandNames
            .Where(n => !usedBrandNames.Contains(n))
            .ToList();

        string[] bodies = ["sedan", "pickup", "hatchback"];
        for (int i = 0; i < count; i++)
        {
            string name = namePool.Count > 0
                ? TakeRandom(rng, namePool)
                : $"{nation.Name} Motors {catalog.Manufacturers.Count + 1}";
            usedBrandNames.Add(name);

            string id = $"mfr_{catalog.Manufacturers.Count + 1}_{Sanitize(name)}";
            double engBudget = Math.Clamp(era.PowertrainQuality * 0.6 + 0.25 + (rng.NextDouble() * 0.24 - 0.12), 0.20, 0.96);
            double costCut = Math.Clamp((1.0 - engBudget) * 0.75 + (rng.NextDouble() * 0.24 - 0.12), 0.08, 0.85);
            double innovation = Math.Clamp(era.Complexity * 0.7 + 0.15 + (rng.NextDouble() * 0.24 - 0.12), 0.15, 0.95);
            double reputation = bankruptInYear is not null
                ? Math.Clamp(0.28 + rng.NextDouble() * 0.18, 0.20, 0.50)
                : Math.Clamp(0.40 + era.PowertrainQuality * 0.45 + (rng.NextDouble() * 0.16 - 0.08), 0.30, 0.94);

            // Pick 2-3 body focuses weighted by nation character (USA stronger in pickups, Japan/Europe stronger in hatchbacks/sedans).
            var focus = new List<string> { "sedan" };
            if (nationId == "usa" || rng.Chance(0.70))
            {
                focus.Add("pickup");
            }

            if (nationId != "usa" || rng.Chance(0.75))
            {
                focus.Add("hatchback");
            }

            if (focus.Count == 1)
            {
                focus.Add(bodies[rng.NextInt(bodies.Length)]);
            }

            var maker = new Manufacturer(
                id,
                name,
                nationId,
                nation.Origin,
                foundedYear,
                bankruptInYear,
                engBudget,
                costCut,
                innovation,
                reputation,
                focus.Distinct(),
                catalog.Naming == CareerNaming.Expanded
                    ? CareerNames.Pick(catalog.CareerSeed, id, names.ExpandedBrands,
                        n => catalog.Manufacturers.Any(m => string.Equals(m.Name, n, StringComparison.OrdinalIgnoreCase)))
                    : null);

            catalog.AddManufacturer(maker);
            _ = usedModelNames;
        }
    }

    private static void EnsureHardwareFamiliesForYear(
        ContentDatabase content,
        WorldCatalog catalog,
        Manufacturer maker,
        NationDef nation,
        NationEraProfileDef era,
        int year,
        SimRandom rng)
    {
        var activeEngines = catalog.Engines.Values
            .Where(e => e.ManufacturerId == maker.Id && year >= e.FirstYear && year <= e.LastYear)
            .ToList();
        int targetEngines = maker.IsOrphan ? 2 : 3;
        for (int slot = 0; slot < targetEngines; slot++)
        {
            if (activeEngines.Any(e => e.SlotIndex == slot))
            {
                continue;
            }

            var engine = CreateEngineFamily(content, catalog, maker, nation, era, year, slot, rng);
            catalog.AddEngine(engine);
            activeEngines.Add(engine);
            MaybeAssignEngineQuirk(content, catalog, maker, nation, era, engine, year, rng);
        }

        var activeTrans = catalog.Transmissions.Values
            .Where(t => t.ManufacturerId == maker.Id && year >= t.FirstYear && year <= t.LastYear)
            .ToList();
        for (int slot = 0; slot < 2; slot++)
        {
            if (activeTrans.Any(t => t.SlotIndex == slot))
            {
                continue;
            }

            bool preferAuto = slot == 1 || (maker.NationId == "usa" && rng.Chance(0.65));
            var trans = CreateTransmissionFamily(catalog, maker, era, year, preferAuto, slot, rng);
            catalog.AddTransmission(trans);
            activeTrans.Add(trans);
            MaybeAssignTransmissionQuirk(content, catalog, maker, era, trans, year, rng);
        }
    }

    private static EngineFamily CreateEngineFamily(
        ContentDatabase content,
        WorldCatalog catalog,
        Manufacturer maker,
        NationDef nation,
        NationEraProfileDef era,
        int year,
        int slotIndex,
        SimRandom rng)
    {
        int seq = catalog.Engines.Values.Count(e => e.ManufacturerId == maker.Id) + 1;
        var names = content.NationNamePools.Get(nation.Id);

        // Slot 0 = compact/economy, Slot 1 = midsize, Slot 2 = large/performance or diesel option.
        double dispScale = slotIndex switch
        {
            0 => 0.62,
            1 => 0.96,
            _ => 1.32,
        };
        double disp = Math.Round(Math.Clamp(era.AvgDisplacementL * dispScale + (rng.NextDouble() * 0.4 - 0.2), 1.2, 5.8), 1);

        var layout = disp switch
        {
            < 2.3 => CylinderLayout.I4,
            < 3.5 => rng.Chance(0.25) ? CylinderLayout.I6 : CylinderLayout.V6,
            < 4.2 => CylinderLayout.V6,
            _ => CylinderLayout.V8,
        };

        var block = maker.NationId == "japan" && disp < 2.2 && year >= 1982 && rng.Chance(0.35)
            ? EngineMaterial.Aluminum
            : maker.NationId == "europe" && year >= 1984 && rng.Chance(0.30)
                ? EngineMaterial.Aluminum
                : EngineMaterial.CastIron;

        var head = block == EngineMaterial.Aluminum || year >= 1978 && (maker.NationId != "usa" || rng.Chance(0.55))
            ? EngineMaterial.Aluminum
            : EngineMaterial.CastIron;

        var valvetrain = maker.NationId == "usa" && layout != CylinderLayout.I4
            ? ValvetrainKind.Ohv
            : era.Complexity > 0.68 && slotIndex > 0 && rng.Chance(0.55)
                ? ValvetrainKind.Dohc
                : layout == CylinderLayout.I4 || maker.NationId != "usa"
                    ? ValvetrainKind.Sohc
                    : ValvetrainKind.Ohv;

        var timing = valvetrain == ValvetrainKind.Ohv
            ? TimingDriveKind.Chain
            : (maker.NationId == "europe" || (maker.NationId == "japan" && year >= 1980)) && rng.Chance(0.60)
                ? TimingDriveKind.Belt
                : TimingDriveKind.Chain;

        bool isInterference = valvetrain != ValvetrainKind.Ohv && (valvetrain == ValvetrainKind.Dohc || rng.Chance(0.55));
        bool isDiesel = slotIndex == 2 && year is >= 1978 and <= 1986 && maker.NationId != "japan" && rng.Chance(0.22);
        var fuel = isDiesel
            ? FuelDeliveryKind.Diesel
            : rng.Chance(era.EfiShare * (0.7 + 0.5 * maker.Innovation))
                ? (year < 1986 && maker.NationId == "usa" ? FuelDeliveryKind.Tbi : FuelDeliveryKind.Mpfi)
                : FuelDeliveryKind.Carb;

        var asp = !isDiesel && slotIndex >= 1 && rng.Chance(era.TurboShare * (0.6 + 0.8 * maker.Innovation))
            ? AspirationKind.Turbo
            : AspirationKind.Na;

        double comp = isDiesel ? 21.0 : Math.Round(8.2 + era.Complexity * 1.4 + (asp == AspirationKind.Turbo ? -0.6 : 0.0), 1);
        int redline = isDiesel ? 4400 : valvetrain == ValvetrainKind.Dohc ? 6800 : valvetrain == ValvetrainKind.Sohc ? 6000 : 5200;

        var (hp, torque) = EngineeringPhysics.ComputeEngineOutput(
            content.EngineeringRules, year, disp, valvetrain, fuel, asp, comp);

        // Company DNA perturbs national quality while keeping national averages clear.
        double rel = Math.Clamp(
            era.PowertrainQuality * 0.72 + maker.EngineeringBudget * 0.30 - maker.CostCuttingBias * 0.14 + (rng.NextDouble() * 0.10 - 0.05),
            0.35,
            0.96);

        int span = rng.Range(7, 12);
        int lastYear = maker.DefunctYear is { } d ? Math.Min(d, year + span) : year + span;

        string id = $"{maker.Id}_eng_{seq}";
        string baseName = catalog.Naming == CareerNaming.Expanded
            ? CareerNames.Pick(catalog.CareerSeed, id, names.ExpandedEngines,
                n => catalog.Engines.Values.Any(e => e.Name.AsSpan(e.Name.IndexOf(' ') + 1).Equals(n, StringComparison.OrdinalIgnoreCase)))
            : names.EngineNames[(seq - 1) % names.EngineNames.Count];
        string name = $"{disp:0.0}L {baseName}";
        return new EngineFamily(
            id, maker.Id, name, year, lastYear, disp, layout, block, head, valvetrain,
            isInterference, timing, asp, fuel, comp, redline, hp, torque, rel, slotIndex);
    }

    private static TransmissionFamily CreateTransmissionFamily(
        WorldCatalog catalog,
        Manufacturer maker,
        NationEraProfileDef era,
        int year,
        bool automatic,
        int slotIndex,
        SimRandom rng)
    {
        int seq = catalog.Transmissions.Values.Count(t => t.ManufacturerId == maker.Id) + 1;
        TransmissionKind kind;
        int gears;
        if (!automatic)
        {
            kind = TransmissionKind.Manual;
            gears = year >= 1981 || maker.NationId != "usa" ? 5 : 4;
        }
        else
        {
            bool overdrive = rng.Chance(era.OverdriveShare * (0.7 + 0.5 * maker.Innovation));
            kind = overdrive ? TransmissionKind.OverdriveAuto : TransmissionKind.Auto;
            gears = overdrive ? 4 : 3;
        }

        // Occasionally cut costs on torque capacity or omit external cooler on early overdrives.
        int torqueCap = maker.NationId == "usa"
            ? rng.Range(235, 345)
            : rng.Range(155, 255);
        if (maker.CostCuttingBias > 0.45 && rng.Chance(0.40))
        {
            torqueCap = (int)(torqueCap * 0.84);
        }

        bool hasCooler = kind != TransmissionKind.OverdriveAuto
            ? maker.EngineeringBudget > 0.65
            : maker.EngineeringBudget > 0.62 && maker.CostCuttingBias < 0.40;

        double rel = Math.Clamp(
            era.PowertrainQuality * 0.70 + maker.EngineeringBudget * 0.25 - maker.CostCuttingBias * 0.16 + (rng.NextDouble() * 0.10 - 0.05),
            0.35,
            0.95);

        int span = rng.Range(7, 12);
        int lastYear = maker.DefunctYear is { } d ? Math.Min(d, year + span) : year + span;

        string id = $"{maker.Id}_trn_{seq}";
        string name = kind switch
        {
            TransmissionKind.Manual => $"{gears}-Speed Manual",
            TransmissionKind.OverdriveAuto => $"{gears}-Speed Overdrive Auto",
            _ => $"{gears}-Speed Automatic",
        };
        if (catalog.Naming == CareerNaming.Expanded)
        {
            ulong code = IndustryNotices.Hash(catalog.CareerSeed, id);
            char series = (char)('A' + code % 26);
            name = $"{maker.Name[0]}{series}{catalog.Transmissions.Count + 1:D3} {name}";
        }
        return new TransmissionFamily(id, maker.Id, name, year, lastYear, kind, gears, torqueCap, hasCooler, rel, slotIndex);
    }

    private static void EnsureModelsAndSpecsForYear(
        ContentDatabase content,
        WorldCatalog catalog,
        Manufacturer maker,
        NationDef nation,
        NationEraProfileDef era,
        int year,
        SimRandom rng,
        HashSet<string> usedModels)
    {
        var activeModels = catalog.Models
            .Where(m => m.ManufacturerId == maker.Id && year >= m.FirstYear && year <= m.LastYear)
            .ToList();

        int targetModels = maker.IsOrphan ? 2 : 3;
        while (activeModels.Count < targetModels)
        {
            string bodyType = activeModels.Count < maker.SegmentFocus.Count
                ? maker.SegmentFocus[activeModels.Count]
                : maker.SegmentFocus[rng.NextInt(maker.SegmentFocus.Count)];

            var arch = content.BodyArchetypes.Get(bodyType);
            string modelName = PickModelName(content, catalog, maker, bodyType, rng, usedModels);
            usedModels.Add(modelName);

            double sizeFrac = rng.NextDouble();
            double lengthM = Math.Round(arch.LengthMinM + (arch.LengthMaxM - arch.LengthMinM) * sizeFrac, 2);
            double widthM = Math.Round(arch.WidthMinM + (arch.WidthMaxM - arch.WidthMinM) * sizeFrac, 2);
            int baseWeight = (int)Math.Round(arch.CurbWeightMinLbs + (arch.CurbWeightMaxLbs - arch.CurbWeightMinLbs) * sizeFrac);
            int brakeCap = (int)Math.Round(baseWeight * (0.94 + maker.EngineeringBudget * 0.25 - maker.CostCuttingBias * 0.14));

            var drivetrain = arch.AllowedDrivetrains[rng.NextInt(arch.AllowedDrivetrains.Count)];
            if (bodyType == "hatchback" && year >= 1978)
            {
                drivetrain = DrivetrainKind.Fwd;
            }
            else if (bodyType == "pickup" && maker.NationId == "usa" && rng.Chance(0.55))
            {
                drivetrain = DrivetrainKind.Rwd;
            }

            double rustproofing = Math.Clamp(era.Rustproofing + (maker.EngineeringBudget - maker.CostCuttingBias) * 0.16 + (rng.NextDouble() * 0.10 - 0.05), 0.20, 0.95);
            double complexity = Math.Clamp(era.Complexity + (maker.Innovation - 0.5) * 0.16, 0.15, 0.95);

            int genSpan = rng.Range(4, 7);
            int lastYear = maker.DefunctYear is { } d ? Math.Min(d, year + genSpan) : year + genSpan;

            string chassisId = $"{maker.Id}_chs_{catalog.Chassis.Count + 1}";
            var chassis = new ChassisPlatform(
                chassisId,
                maker.Id,
                $"{modelName} Platform",
                bodyType,
                year,
                lastYear,
                drivetrain,
                lengthM,
                widthM,
                baseWeight,
                brakeCap,
                coolingCapacityKw: 45 + sizeFrac * 35,
                rustproofing,
                complexity);
            catalog.AddChassis(chassis);
            MaybeAssignChassisQuirk(content, catalog, maker, chassis, year, rng);

            double popularity = Math.Clamp(
                arch.Popularity * (0.75 + maker.Reputation * 0.45) + (rng.NextDouble() * 0.16 - 0.08),
                0.22,
                0.95);
            string modelId = $"{maker.Id}_mod_{Sanitize(modelName)}";
            string? displayName = null;
            if (catalog.Naming == CareerNaming.Expanded)
            {
                string nameplate = StripGenerationSuffix(modelName);
                var predecessor = catalog.Models.FirstOrDefault(m => m.ManufacturerId == maker.Id && m.BodyType == bodyType
                    && string.Equals(m.BaseCatalogName, nameplate, StringComparison.OrdinalIgnoreCase));
                displayName = predecessor?.Name ?? CareerNames.Pick(catalog.CareerSeed, modelId,
                    content.ModelNamePools.Get(bodyType).Expanded,
                    n => catalog.Models.Any(m => string.Equals(m.Name, n, StringComparison.OrdinalIgnoreCase)));
            }
            var model = new VehicleModel(modelId, maker.Id, chassisId, modelName, bodyType, year, lastYear, lengthM, widthM, popularity, displayName);
            catalog.AddModel(model);
            activeModels.Add(model);
        }

        // Emit ModelYearSpec entries for each active model this year.
        var makerEngines = catalog.Engines.Values
            .Where(e => e.ManufacturerId == maker.Id && year >= e.FirstYear && year <= e.LastYear)
            .OrderBy(e => e.SlotIndex)
            .ThenBy(e => e.DisplacementL)
            .ToList();
        var makerTrans = catalog.Transmissions.Values
            .Where(t => t.ManufacturerId == maker.Id && year >= t.FirstYear && t.LastYear >= year)
            .OrderBy(t => t.SlotIndex)
            .ToList();

        foreach (var model in activeModels)
        {
            var chassis = catalog.FindChassis(model.ChassisId)!;
            var arch = content.BodyArchetypes.Get(model.BodyType);

            var engine = PickEngineForBody(makerEngines, model.BodyType);
            var trans = model.BodyType == "hatchback" && makerTrans.Any(t => t.Kind == TransmissionKind.Manual)
                ? makerTrans.First(t => t.Kind == TransmissionKind.Manual)
                : makerTrans[rng.NextInt(makerTrans.Count)];

            double sizeFrac = (chassis.BaseCurbWeightLbs - arch.CurbWeightMinLbs)
                              / (double)Math.Max(1, arch.CurbWeightMaxLbs - arch.CurbWeightMinLbs);
            var (zeroToSixty, mpg, msrp, curbWeight) = EngineeringPhysics.ComputeVehicleMetrics(
                arch, maker, engine, trans, chassis, year, sizeFrac);

            int volume = (int)Math.Round(12_000 * (0.35 + model.Popularity) * (maker.IsOrphan ? 0.55 : 1.0));
            string segmentId = Market.Demographics.Classify(model.BodyType, chassis.Drivetrain, msrp, engine.Horsepower, curbWeight, mpg);
            string specId = $"{model.Id}_{year}_base";
            if (catalog.FindSpec(specId) is not null)
            {
                continue;
            }

            // Trims use their own random stream so adding them leaves the rest of the catalog as it was.
            var plan = TrimPlan(content, catalog, maker, model);
            double shareTotal = plan.Sum(t => t.Level.SalesShare);
            int Share(TrimLevelDef level) => (int)Math.Round(volume * level.SalesShare / shareTotal);
            var trims = content.Trims;
            catalog.AddSpec(new ModelYearSpec(
                specId, model.Id, maker.Id, engine.Id, trans.Id, chassis.Id, plan[0].Badge, year, curbWeight,
                engine.Horsepower, engine.PeakTorqueLbFt, zeroToSixty, mpg, msrp, Share(plan[0].Level), segmentId,
                equipment: EquipmentFor(content, trims.Levels[0].Equipment, model.BodyType, year)));

            for (int level = 1; level < plan.Count; level++)
            {
                var (badge, def, sport) = plan[level];
                int step = sport ? 1 : def.EngineStep;
                int baseIndex = makerEngines.IndexOf(engine);
                var trimEngine = makerEngines[Math.Min(makerEngines.Count - 1, baseIndex + step)];
                var trimTrans = sport && makerTrans.FirstOrDefault(t => t.Kind == TransmissionKind.Manual) is { } manual ? manual
                    : !sport && level >= 2 && makerTrans.FirstOrDefault(t => t.Kind != TransmissionKind.Manual) is { } auto ? auto
                    : trans;
                var (trimZeroToSixty, trimMpg, trimBaseMsrp, trimWeight) = (trimEngine == engine && trimTrans == trans)
                    ? (zeroToSixty, mpg, msrp, curbWeight)
                    : EngineeringPhysics.ComputeVehicleMetrics(arch, maker, trimEngine, trimTrans, chassis, year, sizeFrac);
                double factor = sport ? trims.Sport.PriceFactor : def.PriceFactor;
                int trimMsrp = (int)Math.Round(Math.Max(trimBaseMsrp * factor, msrp * 1.03) / 10.0) * 10;
                var equipment = EquipmentFor(content, sport ? trims.Sport.Equipment : def.Equipment, model.BodyType, year);
                catalog.AddSpec(new ModelYearSpec(
                    $"{model.Id}_{year}_t{level}", model.Id, maker.Id, trimEngine.Id, trimTrans.Id, chassis.Id, badge, year,
                    trimWeight + equipment.Count * 6, trimEngine.Horsepower, trimEngine.PeakTorqueLbFt, trimZeroToSixty, trimMpg,
                    trimMsrp, Math.Max(1, Share(def)),
                    Market.Demographics.Classify(model.BodyType, chassis.Drivetrain, trimMsrp, trimEngine.Horsepower,
                        trimWeight + equipment.Count * 6, trimMpg),
                    level, sport, equipment));
            }
        }
    }

    /// <summary>
    /// A model's trims, base first: how many, their badges, and whether the top one is sporty. Fixed for the model's
    /// whole run (seeded from the career and the model), so the same badges come back every year.
    /// </summary>
    internal static List<(string Badge, TrimLevelDef Level, bool Sport)> TrimPlan(
        ContentDatabase content, WorldCatalog catalog, Manufacturer maker, VehicleModel model)
    {
        var trims = content.Trims;
        var rng = new SimRandom(catalog.CareerSeed ^ StableHash(model.Id) ^ 0x7A1D5EEDUL);
        var counts = trims.TrimCounts.FirstOrDefault(c => c.BodyType == model.BodyType);
        int min = counts?.Min ?? 1, max = counts?.Max ?? 1;
        if (maker.IsOrphan || maker.NationId == "emerging")
        {
            max = Math.Max(min, max - 1);
        }

        int count = rng.Range(min, max + 1);
        var ladder = trims.Ladders.FirstOrDefault(l => l.Nation == maker.NationId && l.BodyType == model.BodyType)
                     ?? trims.Ladders.FirstOrDefault(l => l.Nation == maker.NationId && l.BodyType is null);
        bool sport = count >= 2 && ladder?.SportName is { Length: > 0 } && rng.Chance(trims.Sport.Chance);
        var plan = new List<(string, TrimLevelDef, bool)>(count);
        for (int i = 0; i < count; i++)
        {
            bool isSport = sport && i == count - 1;
            string badge = isSport ? ladder!.SportName! : ladder?.Names[i] ?? (i == 0 ? string.Empty : $"Level {i + 1}");
            plan.Add((badge, trims.Levels[i], isSport));
        }

        return plan;
    }

    private static IReadOnlyList<string> EquipmentFor(ContentDatabase content, IReadOnlyList<string> ids, string bodyType, int year) =>
        ids.Where(id => content.Equipment.TryGet(id, out var e) && e.FromYear <= year && (e.BodyTypes.Count == 0 || e.BodyTypes.Contains(bodyType)))
            .ToList();

    /// <summary>FNV-1a: a string hash that is the same on every machine and run (unlike string.GetHashCode).</summary>
    internal static ulong StableHash(string text)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in text)
        {
            hash = (hash ^ c) * 1099511628211UL;
        }

        return hash;
    }

    private static EngineFamily PickEngineForBody(List<EngineFamily> engines, string bodyType)
    {
        if (engines.Count == 1)
        {
            return engines[0];
        }

        return bodyType switch
        {
            "hatchback" => engines[0],
            "pickup" => engines[^1],
            _ => engines[engines.Count / 2],
        };
    }

    private static void MaybeAssignEngineQuirk(
        ContentDatabase content,
        WorldCatalog catalog,
        Manufacturer maker,
        NationDef nation,
        NationEraProfileDef era,
        EngineFamily engine,
        int startYear,
        SimRandom rng)
    {
        var eligible = content.QuirkTemplates.Where(q =>
            q.Scope == QuirkScope.Engine
            && (q.HeadMaterial is null || q.HeadMaterial == engine.HeadMaterial)
            && (q.BlockMaterial is null || q.BlockMaterial == engine.BlockMaterial)
            && (q.TimingDrive is null || q.TimingDrive == engine.TimingDrive)
            && (q.IsInterference is null || q.IsInterference == engine.IsInterference)
            && (q.FuelDelivery is null || q.FuelDelivery == engine.FuelDelivery)
            && (q.Aspiration is null || q.Aspiration == engine.Aspiration)
            && (q.MinYear is null || startYear >= q.MinYear)
            && (q.MaxYear is null || startYear <= q.MaxYear)
            && (q.MinComplexity is null || era.Complexity >= q.MinComplexity)).ToList();

        if (eligible.Count == 0)
        {
            return;
        }

        // Layer 2 Budget: Japan gets fewer powertrain flaws; higher costCuttingBias raises probability.
        double quirkChance = Math.Clamp((1.0 - engine.ReliabilityBase) * 0.72 + maker.CostCuttingBias * 0.25, 0.12, 0.58);
        if (nation.Id == "japan")
        {
            quirkChance *= 0.60;
        }

        if (!rng.Chance(quirkChance))
        {
            return;
        }

        // Respect major-flaw cap: at most one major flaw on this engine family, and don't exceed ~18% major runs.
        int existingMajorCount = catalog.Quirks.Count(q => q.Severity == QuirkSeverity.Major);
        int totalFamilies = Math.Max(1, catalog.Engines.Count + catalog.Transmissions.Count);
        bool allowMajor = existingMajorCount / (double)totalFamilies < 0.20;
        var pool = allowMajor ? eligible : eligible.Where(q => q.Severity != QuirkSeverity.Major).ToList();
        if (pool.Count == 0)
        {
            return;
        }

        var chosen = pool[rng.NextInt(pool.Count)];
        if (!VehicleComponentCatalog.TryFromContentId(chosen.TargetPartId, out var partId))
        {
            return;
        }

        int revisionWindow = chosen.Severity == QuirkSeverity.Major ? rng.Range(2, 5) : rng.Range(3, 6);
        int endYear = Math.Min(engine.LastYear, startYear + revisionWindow - 1);
        catalog.AddQuirk(new CatalogQuirk(
            $"qrk_{catalog.Quirks.Count + 1}",
            chosen.Id,
            chosen.Name,
            chosen.Severity,
            chosen.Scope,
            engine.Id,
            partId,
            startYear,
            endYear,
            chosen.WearMultiplier,
            chosen.TriggerMileageStart,
            chosen.TriggerMileageEnd,
            chosen.IncidenceRate));
    }

    private static void MaybeAssignTransmissionQuirk(
        ContentDatabase content,
        WorldCatalog catalog,
        Manufacturer maker,
        NationEraProfileDef era,
        TransmissionFamily trans,
        int startYear,
        SimRandom rng)
    {
        bool makerHasMajorEngineQuirk = catalog.Quirks.Any(q =>
            q.Severity == QuirkSeverity.Major
            && q.Scope == QuirkScope.Engine
            && catalog.FindEngine(q.TargetFamilyId)?.ManufacturerId == maker.Id);

        var eligible = content.QuirkTemplates.Where(q =>
            q.Scope == QuirkScope.Transmission
            && (!makerHasMajorEngineQuirk || q.Severity != QuirkSeverity.Major)
            && (q.TransmissionKind is null || q.TransmissionKind == trans.Kind)
            && (q.RequiresNoExternalCooler != true || !trans.HasExternalCooler)
            && (q.MinYear is null || startYear >= q.MinYear)
            && (q.MaxYear is null || startYear <= q.MaxYear)).ToList();

        if (eligible.Count == 0)
        {
            return;
        }

        double chance = Math.Clamp((1.0 - trans.ReliabilityBase) * 0.65 + maker.CostCuttingBias * 0.25, 0.10, 0.50);
        if (!rng.Chance(chance))
        {
            return;
        }

        var chosen = eligible[rng.NextInt(eligible.Count)];
        if (!VehicleComponentCatalog.TryFromContentId(chosen.TargetPartId, out var partId))
        {
            return;
        }

        int endYear = Math.Min(trans.LastYear, startYear + rng.Range(2, 5) - 1);
        catalog.AddQuirk(new CatalogQuirk(
            $"qrk_{catalog.Quirks.Count + 1}",
            chosen.Id,
            chosen.Name,
            chosen.Severity,
            chosen.Scope,
            trans.Id,
            partId,
            startYear,
            endYear,
            chosen.WearMultiplier,
            chosen.TriggerMileageStart,
            chosen.TriggerMileageEnd,
            chosen.IncidenceRate));
    }

    private static void MaybeAssignChassisQuirk(
        ContentDatabase content,
        WorldCatalog catalog,
        Manufacturer maker,
        ChassisPlatform chassis,
        int startYear,
        SimRandom rng)
    {
        var eligible = content.QuirkTemplates.Where(q =>
            q.Scope == QuirkScope.Chassis
            && (q.MaxRustproofing is null || chassis.RustproofingRating <= q.MaxRustproofing)
            && (q.MinComplexity is null || chassis.ComplexityRating >= q.MinComplexity)
            && (q.MinYear is null || startYear >= q.MinYear)
            && (q.MaxYear is null || startYear <= q.MaxYear)).ToList();

        if (eligible.Count == 0 || !rng.Chance(0.32 + maker.CostCuttingBias * 0.22))
        {
            return;
        }

        var chosen = eligible[rng.NextInt(eligible.Count)];
        if (!VehicleComponentCatalog.TryFromContentId(chosen.TargetPartId, out var partId))
        {
            return;
        }

        int endYear = Math.Min(chassis.LastYear, startYear + rng.Range(2, 5) - 1);
        catalog.AddQuirk(new CatalogQuirk(
            $"qrk_{catalog.Quirks.Count + 1}",
            chosen.Id,
            chosen.Name,
            chosen.Severity,
            chosen.Scope,
            chassis.Id,
            partId,
            startYear,
            endYear,
            chosen.WearMultiplier,
            chosen.TriggerMileageStart,
            chosen.TriggerMileageEnd,
            chosen.IncidenceRate));
    }

    private static string PickModelName(
        ContentDatabase content,
        WorldCatalog catalog,
        Manufacturer maker,
        string bodyType,
        SimRandom rng,
        HashSet<string> usedModels)
    {
        var pool = content.ModelNamePools.Get(bodyType).Names
            .Where(n => !usedModels.Contains(n))
            .ToList();
        if (pool.Count > 0)
        {
            return TakeRandom(rng, pool);
        }

        // Reuse the manufacturer's own retired nameplates for successor generations first.
        var retiredBaseNames = catalog.Models
            .Where(m => m.ManufacturerId == maker.Id && m.BodyType == bodyType)
            .Select(m => m.BaseCatalogName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var fallbackBases = retiredBaseNames.Count > 0 ? retiredBaseNames : content.ModelNamePools.Get(bodyType).Names.ToList();
        string[] suffixes = ["II", "III", "DL", "GL", "SE", "LX", "GT"];
        foreach (string suffix in suffixes)
        {
            var candidates = fallbackBases.Select(b => $"{b} {suffix}").Where(n => !usedModels.Contains(n)).ToList();
            if (candidates.Count > 0)
            {
                return candidates[rng.NextInt(candidates.Count)];
            }
        }

        string root = fallbackBases[rng.NextInt(fallbackBases.Count)];
        return $"{root} Mk{catalog.Models.Count + 1}";
    }

    internal static string StripGenerationSuffix(string name)
    {
        string[] suffixes = [" II", " III", " DL", " GL", " SE", " LX", " GT"];
        foreach (string suffix in suffixes)
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return name[..^suffix.Length];
            }
        }

        int mkIdx = name.LastIndexOf(" Mk", StringComparison.OrdinalIgnoreCase);
        if (mkIdx > 0 && int.TryParse(name[(mkIdx + 3)..], out _))
        {
            return name[..mkIdx];
        }

        return name;
    }

    private static string TakeRandom(SimRandom rng, List<string> items)
    {
        int idx = rng.NextInt(items.Count);
        string val = items[idx];
        items.RemoveAt(idx);
        return val;
    }

    private static string Sanitize(string text)
    {
        var chars = text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray();
        return chars.Length == 0 ? "item" : new string(chars);
    }
}
