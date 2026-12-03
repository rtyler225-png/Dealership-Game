using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Vehicles;

/// <summary>
/// Centralized physical failure cascade graph shared by synthetic prior-life generation, live test drives,
/// and shady Hack/Patch decay ticks: neglecting primary faults destroys connected downstream assemblies.
/// </summary>
public static class CascadeEngine
{
    public const int HackPatchMaxMaskedDays = 45;

    internal static int ApplyPriorLifeCascades(
        ContentDatabase content,
        Car car,
        EngineFamily engine,
        OwnerArchetypeDef owner,
        double chunkFactor,
        SimRandom rng)
    {
        var rules = content.EngineeringRules;
        int cascades = 0;

        // Cascade 1: suspension/alignment trouble accelerates tire wear.
        if (car.Part(PartId.ShocksBushings).FaultState >= PartFaultState.Failing
            || car.Part(PartId.SteeringAlignment).FaultState >= PartFaultState.Failing)
        {
            double extra = content.VehicleParts[(int)PartId.Tires].BaseWearPer10kMiles * chunkFactor * (rules.CascadeSuspensionToTiresMultiplier - 1.0);
            car.Part(PartId.Tires).ApplyWear(extra);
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

        // Cascade 4: failed oil pump/seals -> bearing & valvetrain starvation.
        if (car.Part(PartId.OilPumpSeals).FaultState == PartFaultState.Failed
            && rng.Chance(rules.CascadeOilToBearingsChance * (1.0 - owner.MaintenanceCompliance * 0.6)))
        {
            car.Part(PartId.RodMainBearings).ApplyWear(26.0);
            car.Part(PartId.Valvetrain).ApplyWear(14.0);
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

        // Cascade 6: dead/overcharging alternator -> battery drain/sulfation.
        if (car.Part(PartId.Alternator).FaultState == PartFaultState.Failed
            && rng.Chance(0.45 * (1.0 - owner.MaintenanceCompliance * 0.5)))
        {
            car.Part(PartId.Battery).ApplyWear(20.0);
            cascades++;
        }

        return cascades;
    }

    /// <summary>
    /// Rolls low-probability live cascades when a car with severe failed primary components is driven on a test drive.
    /// Returns how many secondary cascade hits occurred.
    /// </summary>
    internal static int RollTestDriveCascade(
        ContentDatabase content,
        WorldCatalog catalog,
        Car car,
        SimRandom rng)
    {
        var spec = !string.IsNullOrEmpty(car.ModelYearSpecId) ? catalog.FindSpec(car.ModelYearSpecId) : null;
        var engine = spec is not null ? catalog.FindEngine(spec.EngineId) : null;
        int cascades = 0;

        bool coolingFailed = car.Part(PartId.Radiator).FaultState == PartFaultState.Failed
                             || car.Part(PartId.WaterPump).FaultState == PartFaultState.Failed
                             || car.Part(PartId.ThermostatHoses).FaultState == PartFaultState.Failed;
        if (coolingFailed && rng.Chance(0.14))
        {
            double mult = engine is { BlockMaterial: EngineMaterial.CastIron, HeadMaterial: EngineMaterial.Aluminum } ? 1.5 : 1.0;
            car.Part(PartId.CylinderHeadGasket).ApplyWear(16.0 * mult);
            cascades++;
        }

        if (engine is { IsInterference: true, TimingDrive: TimingDriveKind.Belt }
            && car.Part(PartId.TimingSystem).Health <= 15
            && rng.Chance(0.18))
        {
            car.Part(PartId.TimingSystem).ApplyWear(15.0);
            car.Part(PartId.Valvetrain).ApplyWear(38.0);
            cascades++;
        }

        if (car.Part(PartId.OilPumpSeals).FaultState == PartFaultState.Failed && rng.Chance(0.12))
        {
            car.Part(PartId.RodMainBearings).ApplyWear(18.0);
            cascades++;
        }

        if (car.Part(PartId.Alternator).FaultState == PartFaultState.Failed && rng.Chance(0.20))
        {
            car.Part(PartId.Battery).ApplyWear(14.0);
            cascades++;
        }

        if (cascades > 0)
        {
            car.RecalculateCondition(content);
        }

        return cascades;
    }

    /// <summary>
    /// Hack/Patch repairs mask symptoms temporarily while accelerating underlying wear 2x per day until the
    /// patch gives way and unmasks back to Failing/Failed.
    /// </summary>
    internal static bool TickPatchedParts(ContentDatabase content, Car car, int today)
    {
        bool unmasked = false;
        for (int i = 0; i < car.Parts.Count; i++)
        {
            var part = car.Parts[i];
            if (part.FaultState != PartFaultState.Patched)
            {
                continue;
            }

            double dailyDecay = Math.Max(0.25, content.VehicleParts[i].BaseWearPer10kMiles * 0.08);
            part.ExactHealth = Math.Clamp(part.ExactHealth - dailyDecay, 0, 100);

            int patchedDays = part.PatchedDay > 0 ? Math.Max(0, today - part.PatchedDay) : 0;
            if (patchedDays >= HackPatchMaxMaskedDays || part.ExactHealth <= 10)
            {
                part.FaultState = PartState.FaultForHealth(part.Health);
                if (part.FaultState < PartFaultState.Failing)
                {
                    part.FaultState = PartFaultState.Failing;
                }

                part.PatchedDay = 0;
                unmasked = true;
            }
        }

        if (unmasked)
        {
            car.RecalculateCondition(content);
        }

        return unmasked;
    }
}
