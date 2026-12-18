namespace DealershipTycoon.Sim.People;

/// <summary>Where a car in the recon queue stands. Working stages share their values with <see cref="StaffTask"/>.</summary>
public enum ReconStage
{
    GoingToLift = StaffTask.GoingToLift,
    Inspecting = StaffTask.Inspecting,
    Repairing = StaffTask.Repairing,
    Detailing = StaffTask.Detailing,

    /// <summary>Ready to be assigned when the shop next checks the queue.</summary>
    Waiting = 100,

    /// <summary>The store is closed.</summary>
    AfterHours,

    /// <summary>The recon bay was taken apart.</summary>
    NoBay,

    /// <summary>The last recon tech left.</summary>
    NoTech,
    NoTechOnShift,
    WaitingForLift,
    WaitingForTech,
    WaitingForCar,
    OnBreak,
    WaitingForAssignedTech,
}

public sealed record ReconCapacity(int UsableLifts, int FreeLifts, int Mechanics, int OnShift, int Idle);

/// <param name="Progress">How far through the current step, 0 to 1.</param>
/// <param name="Repair">The defect being fixed, while repairing.</param>
/// <param name="RepairsLeft">Repairs left including the current one, while repairing.</param>
public sealed record ReconStatus(int CarId, ReconStage Stage, double Progress, string? TechName, string? Repair, int RepairsLeft);

public sealed record RepairForecast(long LaborTicks, bool InspectionOnly, bool Assigned, long? FinishTick);
