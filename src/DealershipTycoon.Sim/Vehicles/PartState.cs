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
        Health = Math.Clamp(health, 0, 100);
        FaultState = FaultForHealth(Health);
    }

    public PartId PartId { get; }

    /// <summary>Remaining health, 0 (failed) to 100 (new).</summary>
    public int Health { get; internal set; }

    public PartFaultState FaultState { get; internal set; }

    public PartQualityTier QualityTier { get; internal set; } = PartQualityTier.Factory;

    public int InstalledMileage { get; internal set; }

    public int LastServicedMileage { get; internal set; }

    public PartKnowledge Knowledge { get; internal set; } = PartKnowledge.Unknown;

    /// <summary>True once repaired with an Upgraded/Bulletproof component that eliminates factory quirks on this part.</summary>
    public bool QuirkCured { get; internal set; }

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

        int next = Math.Clamp((int)Math.Round(Health - amount), 0, 100);
        Health = next;
        if (FaultState != PartFaultState.Patched)
        {
            FaultState = FaultForHealth(next);
        }
    }

    internal void ReplaceWith(PartQualityTier tier, int health, int mileage, bool curesQuirk)
    {
        QualityTier = tier;
        Health = Math.Clamp(health, 0, 100);
        FaultState = FaultForHealth(Health);
        InstalledMileage = mileage;
        LastServicedMileage = mileage;
        Knowledge = PartKnowledge.Verified;
        if (curesQuirk)
        {
            QuirkCured = true;
        }
    }
}
