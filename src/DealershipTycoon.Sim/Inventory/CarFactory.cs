using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Inventory;

/// <summary>
/// Creates plausible used cars for the scenario year. When given a procedural <see cref="WorldCatalog"/>,
/// simulates 1–3 prior owners across 10k-mile chunks using engineering stress physics, constrained manufacturer
/// quirks, preventive maintenance, and failure cascades.
/// </summary>
public static class CarFactory
{
    public static Car Create(ContentDatabase content, SimRandom rng, int id, int currentYear)
    {
        var models = content.CarModels.Where(m => m.FirstYear <= currentYear).ToList();
        var model = PickWeighted(rng, models, m => 0.3 + m.Popularity);

        int oldest = Math.Max(model.FirstYear, currentYear - 10);
        // Used stock is rarely this year's model, unless the model is brand new.
        int newest = Math.Min(model.LastYear, model.FirstYear <= currentYear - 1 ? currentYear - 1 : currentYear);

        // Most used stock is 2 to 6 years old.
        int age = Math.Clamp((int)Math.Round(Normal(rng, 4, 2)), currentYear - newest, currentYear - oldest);
        int year = currentYear - age;

        double milesPerYear = Math.Max(4000, Normal(rng, content.Balance.Market.MilesPerYear, 3500));
        int mileage = (int)Math.Round(Math.Max(1500, milesPerYear * Math.Max(0.4, age + rng.NextDouble() * 0.8 - 0.4)));
        if (mileage % 100 == 0)
        {
            mileage += 1 + (int)(VinGenerator.StableHash($"{id}|{year}|{model.Id}") % 97);
        }

        int condition = (int)Math.Round(Math.Clamp(90 - age * 3.5 - mileage / 10_000.0 * 2 + Normal(rng, 0, 9), 12, 98));

        var paint = PickWeighted(rng, content.PaintColors.ToList(), p => p.Popularity);

        // Older, higher-mileage, less reliable cars hide more problems.
        double expected = (1 - model.Reliability) * (0.4 + age / 3.0 + mileage / 50_000.0);
        int defectCount = Math.Min(4, Poisson(rng, expected));
        var defectIds = content.Defects.Select(d => d.Id).ToList();
        var defects = new List<CarDefect>();
        for (int i = 0; i < defectCount && defectIds.Count > 0; i++)
        {
            int pick = rng.NextInt(defectIds.Count);
            defects.Add(new CarDefect(defectIds[pick], known: false));
            defectIds.RemoveAt(pick);
        }

        var legacyCar = new Car(id, model.Id, year, mileage, condition, paint.Id, defects);
        legacyCar.Vin = VinGenerator.Generate(id, year, model.Id, model.BodyType, model.BrandId, "usa");
        return legacyCar;
    }

    /// <param name="demographic">Draw only a car for this kind of buyer, if the world has ever built one.</param>
    /// <param name="preferredModelId">When set (e.g. returning customer trade-in), draw this model when available.</param>
    public static Car Create(ContentDatabase content, WorldCatalog catalog, SimRandom rng, int id, int currentYear,
        string? demographic = null, string? preferredModelId = null) =>
        CreateCore(content, catalog, rng, id, currentYear, demographic, preferredModelId, targetAgeOverride: null, maxAgeOverride: 10, minAgeOverride: 1);

    /// <summary>Creates a car tailored to a specific auction house's stock profile. Local delegates directly to <see cref="Create"/> for RNG parity.</summary>
    public static Car CreateForAuctionHouse(
        ContentDatabase content,
        WorldCatalog catalog,
        SimRandom rng,
        int id,
        int currentYear,
        AuctionHouseKind house)
    {
        if (house == AuctionHouseKind.Local)
        {
            return Create(content, catalog, rng, id, currentYear);
        }

        if (house == AuctionHouseKind.ScrapYard)
        {
            var car = CreateCore(content, catalog, rng, id, currentYear, null, null,
                targetAgeOverride: rng.Range(7, 16), maxAgeOverride: 16, minAgeOverride: 4);
            ApplyScrapYardProfile(content, car, rng, currentYear);
            return car;
        }

        if (house == AuctionHouseKind.Repo)
        {
            var car = CreateCore(content, catalog, rng, id, currentYear, null, null,
                targetAgeOverride: rng.Range(2, 8), maxAgeOverride: 8, minAgeOverride: 1);
            ApplyRepoProfile(content, car, rng, currentYear);
            return car;
        }

        if (house == AuctionHouseKind.Salvage)
        {
            var car = CreateCore(content, catalog, rng, id, currentYear, null, null,
                targetAgeOverride: rng.Range(1, 10), maxAgeOverride: 10, minAgeOverride: 1);
            ApplySalvageProfile(content, car, rng, currentYear);
            return car;
        }

        return Create(content, catalog, rng, id, currentYear);
    }

    private static Car CreateCore(ContentDatabase content, WorldCatalog catalog, SimRandom rng, int id, int currentYear,
        string? demographic, string? preferredModelId, int? targetAgeOverride, int maxAgeOverride, int minAgeOverride)
    {
        var specs = catalog.SpecsUpTo(currentYear - minAgeOverride, Math.Max(1970, currentYear - maxAgeOverride)).ToList();
        if (specs.Count == 0)
        {
            specs = catalog.SpecsUpTo(currentYear - 1, Math.Max(1970, currentYear - 10)).ToList();
        }

        if (specs.Count == 0)
        {
            specs = catalog.SpecsUpTo(currentYear).ToList();
        }

        if (preferredModelId is not null)
        {
            var matched = specs.Where(s => s.ModelId == preferredModelId).ToList();
            if (matched.Count == 0) matched = catalog.SpecsUpTo(currentYear).Where(s => s.ModelId == preferredModelId).ToList();
            if (matched.Count > 0) specs = matched;
        }
        else if (demographic is not null)
        {
            var suited = specs.Where(s => s.MarketSegmentId == demographic).ToList();
            if (suited.Count == 0) suited = catalog.SpecsUpTo(currentYear).Where(s => s.MarketSegmentId == demographic).ToList();
            if (suited.Count > 0) specs = suited;
        }

        // Most used stock is 2 to 6 years old, weighted by sales volume.
        int targetAge = targetAgeOverride ?? Math.Clamp((int)Math.Round(Normal(rng, 4, 2)), 1, 10);
        int targetYear = currentYear - targetAge;
        var spec = PickWeighted(rng, specs, s =>
        {
            int ageDiff = Math.Abs(s.Year - targetYear);
            // Some kinds of car change hands more than their factory sales suggest, so every demographic can be stocked.
            double supply = content.Segments.TryGet(s.MarketSegmentId, out var demographic) ? demographic.SupplyWeight : 1.0;
            return Math.Max(100, s.AnnualSalesVolume) * supply * Math.Exp(-0.35 * ageDiff * ageDiff);
        });

        var model = catalog.FindModel(spec.ModelId)!;
        var maker = catalog.FindManufacturer(model.ManufacturerId);
        var engine = catalog.FindEngine(spec.EngineId)!;
        var trans = catalog.FindTransmission(spec.TransmissionId)!;
        var chassis = catalog.FindChassis(spec.ChassisId)!;
        var paint = PickWeighted(rng, content.PaintColors.ToList(), p => p.Popularity);

        string vin = VinGenerator.Generate(
            id,
            spec.Year,
            model.Id,
            model.BodyType,
            model.ManufacturerId,
            maker?.NationId ?? "usa",
            chassis.Drivetrain.ToString(),
            engine.Id);

        var car = new Car(id, model.Id, spec.Year, 0, 98, paint.Id, [])
        {
            ModelYearSpecId = spec.Id,
            Vin = vin,
        };

        int age = Math.Max(1, currentYear - spec.Year);
        int ownerCount = age <= 2 ? 1 : age <= 5 ? rng.Range(1, 3) : rng.Range(2, 4);
        var archetypes = content.EngineeringRules.OwnerArchetypes;
        var owners = new List<OwnerArchetypeDef>(ownerCount);
        for (int i = 0; i < ownerCount; i++)
        {
            var picked = PickOwnerArchetype(rng, archetypes, model.BodyType);
            owners.Add(picked);
            car.MutableOwnerHistory.Add(picked.Archetype);
        }

        var ownerMiles = new int[ownerCount];
        var ownerCascades = new int[ownerCount];
        var ownerStartYear = new int[ownerCount];
        var ownerEndYear = new int[ownerCount];
        var ownerRepairs = new List<string>[ownerCount];
        for (int i = 0; i < ownerCount; i++)
        {
            ownerStartYear[i] = spec.Year + i * age / ownerCount;
            ownerEndYear[i] = i == ownerCount - 1 ? currentYear : spec.Year + (i + 1) * age / ownerCount;
            ownerRepairs[i] = [];
        }

        var stress = EngineeringPhysics.ComputeStressMultipliers(content, spec, engine, trans, chassis);
        var activeQuirks = catalog.QuirksForSpec(spec)
            .Where(q => rng.Chance(q.IncidenceRate))
            .ToList();
        foreach (var quirk in activeQuirks)
        {
            car.MutableActiveQuirkIds.Add(quirk.Id);
        }

        int actualMiles = 0;
        int cascades = 0;

        for (int yearIdx = 0; yearIdx < age; yearIdx++)
        {
            int ownerIdx = Math.Min(owners.Count - 1, yearIdx * owners.Count / age);
            var owner = owners[ownerIdx];

            int annualMiles = rng.Range(owner.AnnualMilesMin, owner.AnnualMilesMax + 1);
            int chunks = Math.Max(1, (int)Math.Ceiling(annualMiles / 10_000.0));
            double milesPerChunk = annualMiles / (double)chunks;

            for (int c = 0; c < chunks; c++)
            {
                int chunkMiles = (int)Math.Round(milesPerChunk);
                actualMiles += chunkMiles;
                ownerMiles[ownerIdx] += chunkMiles;
                double chunkFactor = milesPerChunk / 10_000.0;

                for (int p = 0; p < VehicleComponentCatalog.PartCount; p++)
                {
                    var partDef = content.VehicleParts[p];
                    var partId = (PartId)p;
                    double wear = partDef.BaseWearPer10kMiles * chunkFactor * stress[p] * owner.WearMultiplier;
                    wear *= 0.78 + 0.44 * rng.NextDouble();

                    if (partId is PartId.FrameSubframe or PartId.BodyPanelsPaint)
                    {
                        wear *= owner.RustExposure;
                    }

                    if (!car.Parts[p].QuirkCured)
                    {
                        int partMiles = Math.Max(0, actualMiles - car.Parts[p].InstalledMileage);
                        foreach (var quirk in activeQuirks)
                        {
                            if (quirk.TargetPartId == partId && partMiles >= quirk.TriggerMileageStart)
                            {
                                double windowProgress = partMiles >= quirk.TriggerMileageEnd
                                    ? 1.0
                                    : 0.45 + 0.55 * (partMiles - quirk.TriggerMileageStart) / (double)Math.Max(1, quirk.TriggerMileageEnd - quirk.TriggerMileageStart);
                                wear *= 1.0 + (quirk.WearMultiplier - 1.0) * windowProgress;
                            }
                        }
                    }

                    car.Part(partId).ApplyWear(wear);
                }

                int stepCascades = CascadeEngine.ApplyPriorLifeCascades(content, car, engine, owner, chunkFactor, rng);
                cascades += stepCascades;
                ownerCascades[ownerIdx] += stepCascades;

                // Preventive / necessary replacements by the owner.
                ApplyOwnerMaintenance(content, car, owner, actualMiles, rng, ownerRepairs[ownerIdx]);
            }
        }

        actualMiles = Math.Max(1500, actualMiles);
        if (actualMiles % 100 == 0)
        {
            int nudge = 1 + (int)(VinGenerator.StableHash(vin + "|odo") % 97);
            actualMiles += nudge;
            ownerMiles[^1] += nudge;
        }
        int deltaFix = actualMiles - ownerMiles.Sum();
        if (deltaFix != 0)
        {
            ownerMiles[^1] += deltaFix;
        }

        car.ActualMileage = actualMiles;
        car.PriorLifeCascadesCount = cascades;
        car.RecalculateCondition(content);
        SyncLegacyDefects(content, car);

        BuildSyntheticTitleHistory(car, owners, ownerStartYear, ownerEndYear, ownerMiles, ownerCascades, ownerRepairs);
        return car;
    }

    /// <summary>Builds a dealership tow truck in either rough ($1,800) or good ($3,600) mechanical condition.</summary>
    public static Car CreateTowTruck(ContentDatabase content, WorldCatalog catalog, SimRandom rng, int id, int currentYear, bool goodCondition)
    {
        var allSpecs = catalog.SpecsUpTo(currentYear);
        var truckSpecs = allSpecs.Where(s =>
        {
            string? body = catalog.FindModel(s.ModelId)?.BodyType;
            return body is not null && (body.Contains("truck", StringComparison.OrdinalIgnoreCase)
                || body.Contains("pickup", StringComparison.OrdinalIgnoreCase)
                || body.Contains("van", StringComparison.OrdinalIgnoreCase));
        }).ToList();
        if (truckSpecs.Count == 0) truckSpecs = allSpecs.ToList();

        int targetAge = goodCondition ? rng.Range(4, 9) : rng.Range(10, 16);
        int targetYear = currentYear - targetAge;
        var spec = truckSpecs.OrderBy(s => Math.Abs(s.Year - targetYear))
            .ThenBy(_ => rng.NextInt(100))
            .First();

        var model = catalog.FindModel(spec.ModelId)!;
        var maker = catalog.FindManufacturer(model.ManufacturerId);
        var chassis = catalog.FindChassis(spec.ChassisId);
        var paint = PickWeighted(rng, content.PaintColors.ToList(), p => p.Popularity);
        int mileage = goodCondition ? rng.Range(55_000, 95_000) : rng.Range(125_000, 175_000);
        if (mileage % 100 == 0) mileage += 1 + (int)(VinGenerator.StableHash($"{id}|{spec.Year}|{model.Id}") % 97);
        int baseHealth = goodCondition ? rng.Range(75, 89) : rng.Range(40, 56);
        string vin = VinGenerator.Generate(id, spec.Year, model.Id, model.BodyType, model.ManufacturerId,
            maker?.NationId ?? "usa", chassis?.Drivetrain.ToString() ?? "", spec.EngineId);
        var car = new Car(id, model.Id, spec.Year, mileage, baseHealth, paint.Id, [])
        {
            ModelYearSpecId = spec.Id,
            Vin = vin,
            IsServiceVehicle = true,
            ServiceRole = "tow_truck",
            HeldOffSale = true,
        };

        for (int p = 0; p < VehicleComponentCatalog.PartCount; p++)
        {
            int partHealth = Math.Clamp(baseHealth + rng.Range(-10, 11), 22, 95);
            car.Parts[p].ExactHealth = partHealth;
            car.Parts[p].FaultState = PartState.FaultForHealth(partHealth);
            car.Parts[p].QualityTier = PartQualityTier.Oem;
            car.Parts[p].InstalledMileage = Math.Max(0, mileage - rng.Range(15_000, 55_000));
            car.Parts[p].LastServicedMileage = car.Parts[p].InstalledMileage;
            car.Parts[p].Knowledge = PartKnowledge.Unknown;
        }

        if (!goodCondition)
        {
            PartId[] truckWearParts = [PartId.Brakes, PartId.Tires, PartId.Alternator, PartId.StarterMotor, PartId.Battery, PartId.ShocksBushings];
            PartId first = truckWearParts[rng.NextInt(truckWearParts.Length)];
            PartId second = truckWearParts[(Array.IndexOf(truckWearParts, first) + rng.Range(1, truckWearParts.Length)) % truckWearParts.Length];
            car.Part(first).ExactHealth = rng.Range(24, 38);
            car.Part(first).FaultState = PartFaultState.Failing;
            car.Part(second).ExactHealth = rng.Range(28, 42);
            car.Part(second).FaultState = PartFaultState.Failing;
        }

        car.RecalculateCondition(content);
        SyncLegacyDefects(content, car);
        car.MutableTitleHistory.Add(new CarTitleEntry(
            0,
            "Metro Recovery Fleet",
            "Commercial fleet",
            spec.Year,
            currentYear,
            "Commercial wrecker service",
            0,
            car.ActualMileage,
            car.ActualMileage,
            goodCondition ? "Regular commercial fleet PMs; heavy towing wear" : "Heavy commercial recovery service; bumper & winch scratches",
            "Clean"));
        return car;
    }

    private static void SyncLegacyDefects(ContentDatabase content, Car car)
    {
        // Build synchronized bridge CarDefect entries from failing/failed parts so existing auction/recon/sales keep working.
        var seenDefects = new HashSet<string>(StringComparer.Ordinal);
        for (int p = 0; p < VehicleComponentCatalog.PartCount; p++)
        {
            var partState = car.Parts[p];
            if (partState.FaultState is not (PartFaultState.Failing or PartFaultState.Failed))
            {
                continue;
            }

            string? legacyId = content.VehicleParts[p].LegacyDefectId;
            if (legacyId is not null && seenDefects.Add(legacyId) && car.MutableDefects.Count < 4)
            {
                car.MutableDefects.Add(new CarDefect(legacyId, known: false));
            }
        }
    }

    private static void ApplyScrapYardProfile(ContentDatabase content, Car car, SimRandom rng, int currentYear)
    {
        PartId[] wearParts =
        [
            PartId.BodyPanelsPaint, PartId.FrameSubframe, PartId.Brakes, PartId.Tires,
            PartId.ShocksBushings, PartId.Battery, PartId.Alternator, PartId.StarterMotor,
            PartId.Radiator, PartId.ExhaustMufflerCat, PartId.GlassWindshield,
        ];
        int hitCount = rng.Range(4, 8);
        var pool = wearParts.ToList();
        for (int i = 0; i < hitCount && pool.Count > 0; i++)
        {
            int idx = rng.NextInt(pool.Count);
            var partId = pool[idx];
            pool.RemoveAt(idx);
            int health = rng.Range(8, 35);
            var part = car.Part(partId);
            part.ExactHealth = Math.Min(part.ExactHealth, health);
            part.FaultState = PartState.FaultForHealth(part.Health);
            part.Knowledge = PartKnowledge.Unknown;
        }

        if (rng.Chance(0.55))
        {
            car.BatteryFlat = true;
        }

        if (rng.Chance(0.35))
        {
            car.LotPuddleType = rng.Chance(0.55) ? "oil" : "coolant";
        }

        car.RecalculateCondition(content);
        if (car.Condition > 45)
        {
            car.Condition = rng.Range(22, 46);
        }

        SyncLegacyDefects(content, car);
        EnsureMinimumDefects(content, car, rng, 2);
        car.MutableTitleHistory.Add(new CarTitleEntry(
            0,
            "Scrap Yard Intake",
            "Auto wrecker",
            currentYear,
            currentYear,
            "Sold to scrap yard",
            0,
            0,
            car.ActualMileage,
            "Sold to scrap yard — high-wear / non-running lot",
            car.TitleBrand));
    }

    private static void ApplyRepoProfile(ContentDatabase content, Car car, SimRandom rng, int currentYear)
    {
        PartId[] neglectParts =
        [
            PartId.Battery, PartId.Brakes, PartId.Tires, PartId.OilPumpSeals,
            PartId.TransCoolerFluid, PartId.BodyPanelsPaint,
        ];
        foreach (var partId in neglectParts)
        {
            var part = car.Part(partId);
            double drop = rng.Range(8, 25);
            part.ExactHealth = Math.Max(14, part.ExactHealth - drop);
            part.FaultState = PartState.FaultForHealth(part.Health);
            part.Knowledge = PartKnowledge.Unknown;
        }

        if (rng.Chance(0.45))
        {
            car.BatteryFlat = true;
        }

        car.RecalculateCondition(content);
        SyncLegacyDefects(content, car);
        car.MutableTitleHistory.Add(new CarTitleEntry(
            0,
            "Lender Remarketing",
            "Repossessing bank",
            currentYear,
            currentYear,
            "Bank repossession",
            0,
            0,
            car.ActualMileage,
            "Bank repossession — lender remarketing",
            car.TitleBrand));
    }

    private static void ApplySalvageProfile(ContentDatabase content, Car car, SimRandom rng, int currentYear)
    {
        double roll = rng.NextDouble();
        PartId[] damaged;
        int minHealth;
        int maxHealth;
        string summary;
        if (roll < 0.55)
        {
            damaged = [PartId.BodyPanelsPaint, PartId.FrameSubframe, PartId.GlassWindshield, PartId.Radiator, PartId.ShocksBushings];
            minHealth = 10;
            maxHealth = 35;
            summary = "Major collision — insurance total loss, salvage title";
        }
        else if (roll < 0.80)
        {
            damaged = [PartId.Battery, PartId.Alternator, PartId.StarterMotor, PartId.WiringHvac, PartId.FuelPumpTank, PartId.DistributorIgnition];
            minHealth = 10;
            maxHealth = 36;
            car.BatteryFlat = true;
            summary = "Flood total loss — water intrusion, salvage title";
        }
        else
        {
            damaged = [PartId.Tires, PartId.GlassWindshield, PartId.BodyPanelsPaint, PartId.Battery, PartId.Brakes];
            minHealth = 12;
            maxHealth = 41;
            summary = "Stolen & recovered — insurance write-off, salvage title";
        }

        foreach (var partId in damaged)
        {
            var part = car.Part(partId);
            part.ExactHealth = Math.Min(part.ExactHealth, rng.Range(minHealth, maxHealth));
            part.FaultState = PartState.FaultForHealth(part.Health);
            part.Knowledge = PartKnowledge.Unknown;
        }

        car.TitleBrand = "Salvage";
        car.RecalculateCondition(content);
        SyncLegacyDefects(content, car);
        EnsureMinimumDefects(content, car, rng, 1);
        car.MutableTitleHistory.Add(new CarTitleEntry(
            0,
            "Insurance Total Loss",
            "Salvage carrier",
            currentYear,
            currentYear,
            "Salvage title issued",
            0,
            0,
            car.ActualMileage,
            summary,
            "Salvage"));
    }

    private static void EnsureMinimumDefects(ContentDatabase content, Car car, SimRandom rng, int minimum)
    {
        var existing = car.Defects.Select(d => d.DefectId).ToHashSet(StringComparer.Ordinal);
        var candidates = content.Defects.Select(d => d.Id).Where(id => !existing.Contains(id)).ToList();
        while (car.MutableDefects.Count < minimum && candidates.Count > 0)
        {
            int pick = rng.NextInt(candidates.Count);
            car.MutableDefects.Add(new CarDefect(candidates[pick], known: false));
            candidates.RemoveAt(pick);
        }
    }

    /// <summary>Factory stock has no prior owners or wear, but can carry latent family quirks.</summary>
    public static Car CreateNew(ContentDatabase content, WorldCatalog catalog, SimRandom rng, int id, ModelYearSpec spec)
    {
        var paints = content.PaintColors.ToList();
        var model = catalog.FindModel(spec.ModelId);
        var maker = model is not null ? catalog.FindManufacturer(model.ManufacturerId) : null;
        var chassis = catalog.FindChassis(spec.ChassisId);
        string vin = VinGenerator.Generate(id, spec.Year, spec.ModelId, model?.BodyType ?? "sedan",
            spec.ManufacturerId, maker?.NationId ?? "usa", chassis?.Drivetrain.ToString() ?? "", spec.EngineId);
        var car = new Car(id, spec.ModelId, spec.Year, 0, 100, paints[rng.NextInt(paints.Count)].Id, [])
        {
            ModelYearSpecId = spec.Id,
            Vin = vin,
            TitleBrand = "Clean",
            IsFactoryNew = true,
            ReconInspected = true,
        };
        foreach (var part in car.Parts) { part.ExactHealth = 100; part.Knowledge = PartKnowledge.Verified; }
        foreach (var quirk in catalog.QuirksForSpec(spec)) if (rng.Chance(quirk.IncidenceRate)) car.MutableActiveQuirkIds.Add(quirk.Id);
        return car;
    }

    private static void BuildSyntheticTitleHistory(
        Car car,
        IReadOnlyList<OwnerArchetypeDef> owners,
        int[] startYears,
        int[] endYears,
        int[] ownerMiles,
        int[] ownerCascades,
        List<string>[] ownerRepairs)
    {
        int bodyHealth = car.Part(PartId.BodyPanelsPaint).Health;
        int frameHealth = car.Part(PartId.FrameSubframe).Health;
        int glassHealth = car.Part(PartId.GlassWindshield).Health;
        int age = Math.Max(1, endYears[^1] - startYears[0]);

        int incidentOwnerIdx = owners.Count - 1;
        if (owners.Count > 1)
        {
            int worstIdx = 0;
            double worstScore = -1;
            for (int i = 0; i < owners.Count; i++)
            {
                double score = ownerMiles[i] / 10_000.0 + ownerCascades[i] * 2.5 + (owners[i].Archetype == OwnerArchetype.NeglectfulOwner ? 1.5 : 0);
                if (score > worstScore) { worstScore = score; worstIdx = i; }
            }
            incidentOwnerIdx = worstIdx;
        }

        int odo = 0;
        string highestBrand = "Clean";
        for (int i = 0; i < owners.Count; i++)
        {
            odo += ownerMiles[i];
            ulong h = VinGenerator.StableHash($"{car.Vin}|own|{i}");
            var arch = owners[i].Archetype;
            string titleStatus = "Clean";
            var notes = new List<string>();

            if (i == incidentOwnerIdx && frameHealth < 50 && age >= 4 && h % 5 == 0)
            {
                if ((h >> 4) % 4 == 0)
                {
                    titleStatus = "Flood history";
                    notes.Add("Storm water intrusion claim — interior & wiring repaired");
                }
                else
                {
                    titleStatus = "Rebuilt";
                    notes.Add("Major collision — frame straightened, rebuilt title");
                }
            }
            else if (i == incidentOwnerIdx && (bodyHealth < 68 || frameHealth < 72))
            {
                titleStatus = "Accident reported";
                string crash = (h % 3) switch
                {
                    0 => "Front-end collision — radiator support & bumper replaced",
                    1 => "Side-impact collision — left fender & door panel repaired",
                    _ => "Rear-end collision — trunk/tailgate & frame rail repaired",
                };
                notes.Add(crash);
            }
            else if (bodyHealth < 83 && (i == incidentOwnerIdx || h % 4 == 0))
            {
                string minor = arch switch
                {
                    OwnerArchetype.RustBeltStreetParker => "Winter road-salt exposure — lower panel surface rust",
                    OwnerArchetype.WorkFleet => "Minor loading/hauling scrapes & bed/bumper wear",
                    _ => (h % 3) switch
                    {
                        0 => "Minor parking-lot scrape — bumper cover scuffed",
                        1 => "Minor fender bender — bumper & trim repaired",
                        _ => "Light hail dents on hood & roof",
                    },
                };
                notes.Add(minor);
            }
            else if (glassHealth < 70 && i == incidentOwnerIdx)
            {
                notes.Add("Windshield rock chip / glass replacement reported");
            }
            else
            {
                notes.Add("No accidents reported");
            }

            if (ownerRepairs[i].Count > 0)
            {
                string serviced = string.Join(", ", ownerRepairs[i].Distinct().Take(3));
                notes.Add($"Serviced: {serviced}");
            }

            if (titleStatus != "Clean")
            {
                highestBrand = WorstBrand(highestBrand, titleStatus);
            }

            car.MutableTitleHistory.Add(new CarTitleEntry(
                0,
                Systems.PeopleDirectory.SyntheticOwnerName(car.Id, i),
                Systems.PeopleDirectory.OwnerLabel(arch),
                startYears[i],
                endYears[i],
                i == 0 ? "Original buyer" : "Prior private owner",
                0,
                ownerMiles[i],
                odo,
                string.Join(" · ", notes),
                titleStatus));
        }

        car.TitleBrand = highestBrand;
    }

    private static string WorstBrand(string a, string b)
    {
        static int Rank(string s) => s switch
        {
            "Rebuilt" => 3,
            "Flood history" => 2,
            "Accident reported" => 1,
            _ => 0,
        };
        return Rank(b) > Rank(a) ? b : a;
    }

    private static void ApplyOwnerMaintenance(
        ContentDatabase content,
        Car car,
        OwnerArchetypeDef owner,
        int actualMiles,
        SimRandom rng,
        List<string>? replacedLog = null)
    {
        for (int p = 0; p < VehicleComponentCatalog.PartCount; p++)
        {
            var partDef = content.VehicleParts[p];
            var state = car.Parts[p];
            var partId = (PartId)p;

            bool routineServiceDue = partDef.ServiceIntervalMiles > 0
                                     && actualMiles - state.LastServicedMileage >= partDef.ServiceIntervalMiles;
            bool wearThreshold = state.Health < 26;
            bool criticalToDrive = partId is PartId.Battery or PartId.StarterMotor or PartId.Tires or PartId.Brakes
                                   && state.FaultState == PartFaultState.Failed;

            if (!routineServiceDue && !wearThreshold && !criticalToDrive)
            {
                continue;
            }

            double fixChance = criticalToDrive
                ? Math.Max(0.45, owner.MaintenanceCompliance)
                : routineServiceDue
                    ? owner.MaintenanceCompliance * 0.60
                    : owner.MaintenanceCompliance * 0.45;

            if (!rng.Chance(fixChance))
            {
                continue;
            }

            // Fluid-service parts (oil changes, ATF fluid changes) refresh service history without replacing hardware.
            if (partId is PartId.OilPumpSeals or PartId.TransCoolerFluid && routineServiceDue && !wearThreshold && !criticalToDrive)
            {
                state.LastServicedMileage = actualMiles;
                continue;
            }

            // Don't routinely rebuild an entire engine/trans unless high compliance & luck; normal owners fix wear items.
            if (partId is PartId.BlockPistonsRings or PartId.RodMainBearings or PartId.TransmissionCore && !rng.Chance(0.20))
            {
                continue;
            }

            var tier = owner.MaintenanceCompliance > 0.75 ? PartQualityTier.Oem : PartQualityTier.BudgetAftermarket;
            int restored = tier == PartQualityTier.Oem ? 96 : 86;
            state.ReplaceWith(tier, restored, actualMiles, curesQuirk: false);
            state.Knowledge = PartKnowledge.Unknown; // the dealership still has to inspect the used car later!
            replacedLog?.Add(partDef.Name.ToLowerInvariant());
        }
    }

    private static OwnerArchetypeDef PickOwnerArchetype(SimRandom rng, IReadOnlyList<OwnerArchetypeDef> list, string bodyType) =>
        PickWeighted(rng, list, o => o.Archetype switch
        {
            OwnerArchetype.AverageCommuter => 0.34,
            OwnerArchetype.MeticulousRetiree => 0.16,
            OwnerArchetype.HighwaySalesman => 0.15,
            OwnerArchetype.NeglectfulOwner => 0.15,
            OwnerArchetype.RustBeltStreetParker => 0.12,
            OwnerArchetype.WorkFleet => bodyType == "pickup" ? 0.22 : 0.05,
            _ => 0.10,
        });

    internal static T PickWeighted<T>(SimRandom rng, IReadOnlyList<T> items, Func<T, double> weight)
    {
        double total = items.Sum(weight);
        double roll = rng.NextDouble() * total;
        foreach (var item in items)
        {
            roll -= weight(item);
            if (roll < 0)
            {
                return item;
            }
        }

        return items[^1];
    }

    internal static double Normal(SimRandom rng, double mean, double stdDev)
    {
        // Box-Muller.
        double u1 = 1.0 - rng.NextDouble();
        double u2 = rng.NextDouble();
        return mean + stdDev * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    internal static int Poisson(SimRandom rng, double lambda)
    {
        double limit = Math.Exp(-lambda);
        double product = rng.NextDouble();
        int count = 0;
        while (product > limit && count < 20)
        {
            count++;
            product *= rng.NextDouble();
        }

        return count;
    }
}
