using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Queues a car for reconditioning: inspection/diagnosis, planned repairs, and a detail.</summary>
public sealed record SendToReconCommand(int CarId, bool DeepTeardown = false) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.QueueRecon(CarId, DeepTeardown);
}

/// <summary>Reserve jobs for one mechanic, or release the reservation with null.</summary>
public sealed record AssignRepairMechanicCommand(IReadOnlyList<int> CarIds, int? StaffId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.AssignRepairMechanic(CarIds, StaffId);
}

/// <summary>Only apply the reviewed split if the same jobs and assignments are still valid.</summary>
public sealed record BalanceRepairJobsCommand(IReadOnlyList<RepairAssignment> Assignments) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (Assignments.Count == 0 || !sim.PreviewRepairAssignments(Assignments.Select(a => a.CarId)).Assignments.SequenceEqual(Assignments))
            return CommandResult.Fail("The shop changed. Review mechanic workloads again.");
        foreach (var job in Assignments) sim.Cars[job.CarId].RepairMechanicId = job.StaffId;
        return CommandResult.Ok;
    }
}

/// <summary>Moves an unstarted job to the front of the waiting line.</summary>
public sealed record PrioritizeRepairCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.MoveRepairs([CarId], RepairMove.Front);
}

public enum RepairMove { Front, Earlier, Later, Back, OldestStockFirst }

/// <summary>Reorder only the selected waiting jobs, keeping assigned work in its original slots.</summary>
public sealed record MoveRepairsCommand(IReadOnlyList<int> CarIds, RepairMove Move) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.MoveRepairs(CarIds, Move);
}

/// <summary>
/// Puts together a repair plan from what the shop already found on this car, without inspecting it again. It waits
/// for the owner's OK like a big estimate does.
/// </summary>
public sealed record PlanRepairsCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.PlanRepairs(CarId);
}

/// <summary>Configures the minimum extra gross required to proceed without approval.</summary>
public sealed record SetRepairReviewCommand(ReconPolicyBand Band, bool Enabled, long MinimumAdvantage) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!Enum.IsDefined(Band) || MinimumAdvantage is < 0 or > ReconPolicyRule.MaxAdvantage)
            return CommandResult.Fail("Choose a repair band and a minimum advantage from $0 to $1,000,000.");
        var rule = sim.State.ReconPolicies.ForBand(Band);
        rule.ReviewLowAdvantage = Enabled;
        rule.MinimumAdvantage = MinimumAdvantage;
        return CommandResult.Ok;
    }
}

/// <summary>Configures default repair tiers and a repair bill approval threshold for a price band.</summary>
public sealed record SetReconPolicyCommand(
    ReconPolicyBand Band,
    ReconPreset Preset,
    bool EnableAutoCutoff = false,
    double AutoCutoffMaxPctOfRetail = 0.35) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        sim.SetReconPolicy(Band, Preset, EnableAutoCutoff, AutoCutoffMaxPctOfRetail);
}

/// <summary>Overrides a single part's planned repair tier on a car's active recon plan.</summary>
public sealed record SetReconPartTierCommand(int CarId, PartId PartId, RepairTier Tier) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.SetReconPartTier(CarId, PartId, Tier);
}

/// <summary>Approves a pending recon plan and re-queues work.</summary>
public sealed record ApproveReconPlanCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.ApproveReconPlan(CarId);
}
