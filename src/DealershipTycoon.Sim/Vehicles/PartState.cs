namespace DealershipTycoon.Sim.Vehicles;

/// <summary>
/// Live wear and repair state for one of a car's 30 replaceable parts. Owned by <see cref="Inventory.Car"/>.
/// Health runs 0 (destroyed) to 100 (brand new).
/// </summary>
public sealed class PartState
{
    public PartState(PartId partId, int health = 100)
    {
        PartId = partId;
        ExactHealth = Math.Clamp(health, 0, 100);
        FaultState = FaultForHealth(Health);
    }

    public PartId PartId { get; }

    /// <summary>Remaining health, 0 (failed) to 100 (new).</summary>
    public int Health
    {
        get => Math.Clamp((int)Math.Round(ExactHealth), 0, 100);
        internal set => ExactHealth = Math.Clamp(value, 0, 100);
    }

    /// <summary>Sub-integer wear accumulator so small daily weathering (e.g., 0.05/day) is preserved accurately.</summary>
    public double ExactHealth { get; internal set; }

    public PartFaultState FaultState { get; internal set; }

    public PartQualityTier QualityTier { get; internal set; } = PartQualityTier.Factory;

    public int InstalledMileage { get; internal set; }

    public int LastServicedMileage { get; internal set; }

    public PartKnowledge Knowledge { get; internal set; } = PartKnowledge.Unknown;

    /// <summary>The mechanic's reading of its health when <see cref="Knowledge"/> is <see cref="PartKnowledge.Checked"/>.</summary>
    public int CheckedHealth { get; internal set; }

    /// <summary>True once repaired with an Upgraded/Bulletproof component that eliminates factory quirks on this part.</summary>
    public bool QuirkCured { get; internal set; }

    /// <summary>Scenario day when a shady Hack/Patch repair was applied, or 0 if not patched.</summary>
    public int PatchedDay { get; internal set; }

    internal static PartFaultState FaultForHealth(int health) => health switch
    {
        <= 15 => PartFaultState.Failed,
        <= 38 => PartFaultState.Failing,
        <= 64 => PartFaultState.Worn,
        _ => PartFaultState.Healthy,
    };

    internal void ApplyWear(double amount)
    {
        if (amount <= 0)
        {
            return;
        }

        ExactHealth = Math.Clamp(ExactHealth - amount, 0, 100);
        if (FaultState != PartFaultState.Patched)
        {
            FaultState = FaultForHealth(Health);
        }
    }

    internal void ReplaceWith(PartQualityTier tier, int health, int mileage, bool curesQuirk)
    {
        QualityTier = tier;
        ExactHealth = Math.Clamp(health, 0, 100);
        FaultState = FaultForHealth(Health);
        PatchedDay = 0;
        InstalledMileage = mileage;
        LastServicedMileage = mileage;
        Knowledge = PartKnowledge.Verified;
        if (curesQuirk)
        {
            QuirkCured = true;
        }
    }

    internal void ApplyHackPatch(int today)
    {
        FaultState = PartFaultState.Patched;
        PatchedDay = Math.Max(1, today);
        Knowledge = PartKnowledge.Verified;
    }
}
