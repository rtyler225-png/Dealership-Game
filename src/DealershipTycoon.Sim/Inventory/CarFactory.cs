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
        int mileage = (int)Math.Round(Math.Max(1500, milesPerYear * Math.Max(0.4, age + rng.NextDouble() * 0.8 - 0.4)) / 100) * 100;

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

        return new Car(id, model.Id, year, mileage, condition, paint.Id, defects);
    }

    public static Car Create(ContentDatabase content, WorldCatalog catalog, SimRandom rng, int id, int currentYear)
    {
        var specs = catalog.SpecsUpTo(currentYear - 1, Math.Max(1970, currentYear - 10)).ToList();
        if (specs.Count == 0)
        {
            specs = catalog.SpecsUpTo(currentYear).ToList();
        }

        // Most used stock is 2 to 6 years old, weighted by sales volume.
        int targetAge = Math.Clamp((int)Math.Round(Normal(rng, 4, 2)), 1, 10);
        int targetYear = currentYear - targetAge;
        var spec = PickWeighted(rng, specs, s =>
        {
            int ageDiff = Math.Abs(s.Year - targetYear);
            return Math.Max(100, s.AnnualSalesVolume) * Math.Exp(-0.35 * ageDiff * ageDiff);
        });

        var model = catalog.FindModel(spec.ModelId)!;
        var engine = catalog.FindEngine(spec.EngineId)!;
        var trans = catalog.FindTransmission(spec.TransmissionId)!;
        var chassis = catalog.FindChassis(spec.ChassisId)!;
        var paint = PickWeighted(rng, content.PaintColors.ToList(), p => p.Popularity);

        var car = new Car(id, model.Id, spec.Year, 0, 98, paint.Id, [])
        {
            ModelYearSpecId = spec.Id,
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

        var stress = EngineeringPhysics.ComputeStressMultipliers(content, spec, engine, trans, chassis);
        var activeQuirks = catalog.QuirksForSpec(spec)
            .Where(q => rng.Chance(q.IncidenceRate))
            .ToList();
        foreach (var quirk in activeQuirks)
        {
            car.MutableActiveQuirkIds.Add(quirk.Id);
        }

        var rules = content.EngineeringRules;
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
                actualMiles += (int)Math.Round(milesPerChunk);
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

                // Cascade 1: suspension/alignment trouble accelerates tire wear.
                if (car.Part(PartId.ShocksBushings).FaultState >= PartFaultState.Failing
                    || car.Part(PartId.SteeringAlignment).FaultState >= PartFaultState.Failing)
                {
                    car.Part(PartId.Tires).ApplyWear(content.VehicleParts[(int)PartId.Tires].BaseWearPer10kMiles * chunkFactor * (rules.CascadeSuspensionToTiresMultiplier - 1.0));
                }

                // Cascade 2: failed cooling -> overheating -> head gasket -> bearings/pistons.
                bool coolingFailed = car.Part(PartId.Radiator).FaultState == PartFaultState.Failed
                                     || car.Part(PartId.WaterPump).FaultState == PartFaultState.Failed
                                     || car.Part(PartId.ThermostatHoses).FaultState == PartFaultState.Failed;
                if (coolingFailed && rng.Chance(rules.CascadeCoolingToGasketChance * (1.05 - owner.MaintenanceCompliance * 0.6)))
                {
                    double overheatDamage = engine.BlockMaterial == EngineMaterial.CastIron && engine.HeadMaterial == EngineMaterial.Aluminum
                        ? 18.0 * rules.IronAluOverheatMultiplier * 0.5
                        : 18.0;
                    car.Part(PartId.CylinderHeadGasket).ApplyWear(overheatDamage);
                    cascades++;
                }

                if (car.Part(PartId.CylinderHeadGasket).FaultState == PartFaultState.Failed
                    && rng.Chance(rules.CascadeGasketToBearingsChance * (1.0 - owner.MaintenanceCompliance * 0.7)))
                {
                    car.Part(PartId.RodMainBearings).ApplyWear(24.0);
                    car.Part(PartId.BlockPistonsRings).ApplyWear(16.0);
                    cascades++;
                }

                // Cascade 3: overdue interference timing belt snap -> valvetrain & head damage.
                if (engine.IsInterference
                    && engine.TimingDrive == TimingDriveKind.Belt
                    && car.Part(PartId.TimingSystem).Health <= 20
                    && rng.Chance(rules.CascadeTimingSnapChance * (1.0 - owner.MaintenanceCompliance * 0.75)))
                {
                    car.Part(PartId.TimingSystem).ApplyWear(25.0);
                    car.Part(PartId.Valvetrain).ApplyWear(45.0);
                    car.Part(PartId.CylinderHeadGasket).ApplyWear(32.0);
                    cascades++;
                }

                // Cascade 4: failed oil pump/seals -> bearing starvation.
                if (car.Part(PartId.OilPumpSeals).FaultState == PartFaultState.Failed
                    && rng.Chance(rules.CascadeOilToBearingsChance * (1.0 - owner.MaintenanceCompliance * 0.6)))
                {
                    car.Part(PartId.RodMainBearings).ApplyWear(26.0);
                    cascades++;
                }

                // Cascade 5: cooked trans cooler/fluid -> converter & core transmission damage.
                if (car.Part(PartId.TransCoolerFluid).FaultState == PartFaultState.Failed
                    && rng.Chance(rules.CascadeTransFluidToTransChance * (1.0 - owner.MaintenanceCompliance * 0.55)))
                {
                    car.Part(PartId.ClutchTorqueConverter).ApplyWear(22.0);
                    car.Part(PartId.TransmissionCore).ApplyWear(18.0);
                    cascades++;
                }

                // Preventive / necessary replacements by the owner.
                ApplyOwnerMaintenance(content, car, owner, actualMiles, rng);
            }
        }

        car.ActualMileage = Math.Max(1500, (int)Math.Round(actualMiles / 100.0) * 100);
        car.PriorLifeCascadesCount = cascades;
        car.RecalculateCondition(content);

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

        return car;
    }

    private static void ApplyOwnerMaintenance(
        ContentDatabase content,
        Car car,
        OwnerArchetypeDef owner,
        int actualMiles,
        SimRandom rng)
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
