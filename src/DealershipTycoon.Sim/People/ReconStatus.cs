namespace DealershipTycoon.Sim.People;

/// <summary>Where a car in the recon queue stands. Working stages share their values with <see cref="StaffTask"/>.</summary>
public enum ReconStage
{
    GoingToLift = StaffTask.GoingToLift,
    Inspecting = StaffTask.Inspecting,
    Repairing = StaffTask.Repairing,
    Detailing = StaffTask.Detailing,

    /// <summary>In line for a free lift or tech.</summary>
    Waiting = 100,

    /// <summary>The store is closed or no tech is on shift; work picks up at opening.</summary>
    AfterHours,

    /// <summary>The recon bay was taken apart.</summary>
    NoBay,

    /// <summary>The last recon tech left.</summary>
    NoTech,
}

/// <param name="Progress">How far through the current step, 0 to 1.</param>
/// <param name="Repair">The defect being fixed, while repairing.</param>
/// <param name="RepairsLeft">Repairs left including the current one, while repairing.</param>
public sealed record ReconStatus(int CarId, ReconStage Stage, double Progress, string? TechName, string? Repair, int RepairsLeft);
