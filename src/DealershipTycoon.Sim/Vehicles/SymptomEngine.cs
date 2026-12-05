using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Vehicles;

/// <summary>
/// Maps failing/failed components on a <see cref="Car"/> to observable symptoms without leaking the hidden
/// root part ID. Multiple plausible candidate parts share symptoms and get flagged as <see cref="PartKnowledge.Suspected"/>.
/// </summary>
public static class SymptomEngine
{
    /// <summary>Returns all active observable symptoms currently exhibited by failing/failed (unpatched) parts.</summary>
    public static IReadOnlyList<SymptomDef> EvaluateActiveSymptoms(ContentDatabase content, Car car)
    {
        var active = new List<SymptomDef>();
        foreach (var symptom in content.Symptoms)
        {
            if (IsSymptomTriggered(car, symptom))
            {
                active.Add(symptom);
            }
        }

        return active;
    }

    /// <summary>
    /// Simulates a pre-sale auction inspection or walkaround preview. Observes a subset of active symptoms and
    /// flags plausible candidate parts as <see cref="PartKnowledge.Suspected"/>.
    /// </summary>
    internal static IReadOnlyList<SymptomDef> ObserveOnAuctionPreview(
        ContentDatabase content,
        Car car,
        SimRandom rng,
        double inspectorSkill = 0.65)
    {
        var observed = new List<SymptomDef>();
        foreach (var symptom in EvaluateActiveSymptoms(content, car))
        {
            double chance = Math.Clamp(symptom.AuctionPreviewNoticeChance * (0.75 + 0.45 * inspectorSkill), 0.12, 0.96);
            if (!rng.Chance(chance))
            {
                continue;
            }

            if (RecordObservation(car, symptom))
            {
                observed.Add(symptom);
            }
        }

        car.LotPuddleType = VisibleLotPuddle(car);
        return observed;
    }

    /// <summary>
    /// Rolls observable symptoms surfaced during a customer test drive and flags their candidate parts as suspected.
    /// </summary>
    internal static IReadOnlyList<SymptomDef> ObserveOnTestDrive(ContentDatabase content, Car car, SimRandom rng)
    {
        var newlyObserved = new List<SymptomDef>();
        foreach (var symptom in EvaluateActiveSymptoms(content, car))
        {
            if (!rng.Chance(symptom.TestDriveNoticeChance))
            {
                continue;
            }

            if (RecordObservation(car, symptom))
            {
                newlyObserved.Add(symptom);
            }
        }

        return newlyObserved;
    }

    /// <summary>Marks <paramref name="symptom"/> on the car and updates unknown candidate parts to <see cref="PartKnowledge.Suspected"/>.</summary>
    internal static bool RecordObservation(Car car, SymptomDef symptom)
    {
        bool added = car.AddObservedSymptom(symptom.Id);
        if (added) car.ShopChecked = ShopCheck.None; // something new to look into
        foreach (var candidate in symptom.Candidates)
        {
            if (VehicleComponentCatalog.TryFromContentId(candidate.PartId, out var partId))
            {
                var part = car.Part(partId);
                if (part.Knowledge == PartKnowledge.Unknown)
                {
                    part.Knowledge = PartKnowledge.Suspected;
                }
            }
        }

        return added;
    }

    /// <summary>Determines whether a parked car drips visible fluid onto its lot stall.</summary>
    public static string? VisibleLotPuddle(Car car)
    {
        var oil = car.Part(PartId.OilPumpSeals);
        if (oil.FaultState is PartFaultState.Failing or PartFaultState.Failed)
        {
            return "oil";
        }

        bool coolantLeak = IsFailingOrFailedBelow(car.Part(PartId.Radiator), 30)
                           || IsFailingOrFailedBelow(car.Part(PartId.WaterPump), 30)
                           || IsFailingOrFailedBelow(car.Part(PartId.ThermostatHoses), 30)
                           || car.Part(PartId.CylinderHeadGasket).FaultState == PartFaultState.Failed;
        if (coolantLeak)
        {
            return "coolant";
        }

        if (IsFailingOrFailedBelow(car.Part(PartId.TransCoolerFluid), 32))
        {
            return "atf";
        }

        return null;
    }

    /// <summary>Removes any observed symptom whose candidate parts are no longer failing or failed.</summary>
    internal static void PruneResolvedSymptoms(ContentDatabase content, Car car)
    {
        for (int i = car.ObservedSymptoms.Count - 1; i >= 0; i--)
        {
            string id = car.ObservedSymptoms[i];
            if (!content.Symptoms.TryGet(id, out var def) || !IsSymptomTriggered(car, def))
            {
                car.ClearObservedSymptom(id);
            }
        }

        car.LotPuddleType = VisibleLotPuddle(car);
    }

    private static bool IsSymptomTriggered(Car car, SymptomDef symptom)
    {
        foreach (var candidate in symptom.Candidates)
        {
            if (!VehicleComponentCatalog.TryFromContentId(candidate.PartId, out var partId))
            {
                continue;
            }

            var part = car.Part(partId);
            if (part.FaultState is PartFaultState.Failing or PartFaultState.Failed)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFailingOrFailedBelow(PartState part, int healthCutoff) =>
        part.FaultState == PartFaultState.Failed
        || (part.FaultState == PartFaultState.Failing && part.Health <= healthCutoff);
}
