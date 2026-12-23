using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim;

public sealed record RepairAssignment(int CarId, int? PreviousId, int StaffId);
public sealed record MechanicLoad(StaffMember Mechanic, long CurrentTicks, long WithAllTicks, long BalancedTicks, int Picks);
public sealed record RepairWorkload(MechanicLoad[] Loads, RepairAssignment[] Assignments);

public sealed partial class Simulation
{
    /// <summary>Committed labor only. Includes pending plans, excludes waits and unknown repairs.
    /// Place long jobs first, choosing the lowest resulting workload for each job.</summary>
    public RepairWorkload PreviewRepairAssignments(IEnumerable<int> carIds)
    {
        var techs = Staff.Where(s => s.Role == "recon_tech").OrderBy(s => s.Id).ToArray();
        var jobs = carIds.Distinct().Select(FindCar).OfType<Inventory.Car>().Where(CanAssignRepairMechanic).ToArray();
        if (techs.Length == 0 || jobs.Length == 0) return new([], []);
        var selected = jobs.Select(c => c.Id).ToHashSet();
        var current = techs.ToDictionary(t => t.Id, _ => 0L);
        var other = techs.ToDictionary(t => t.Id, _ => 0L);
        foreach (var car in Cars.Values.Where(IsAwaitingRepair))
        {
            var worker = ReconWorker(car.Id);
            if ((worker?.StaffId ?? car.RepairMechanicId) is not { } id || !current.ContainsKey(id)) continue;
            long ticks = ReconWork.LaborLeft(this, car, worker);
            current[id] += ticks;
            if (!selected.Contains(car.Id)) other[id] += ticks;
        }

        var balanced = new Dictionary<int, long>(other);
        var assignments = new List<RepairAssignment>();
        var estimates = jobs.Select(car => (Car: car, Time: techs.ToDictionary(t => t.Id,
            t => ReconWork.LaborLeft(this, car, null, t)))).ToArray();
        foreach (var (car, time) in estimates.OrderByDescending(e => e.Time.Values.Min()).ThenBy(e => e.Car.Id))
        {
            var best = techs.OrderBy(t => balanced[t.Id] + time[t.Id])
                .ThenByDescending(t => t.Id == car.RepairMechanicId).First();
            balanced[best.Id] += time[best.Id];
            assignments.Add(new(car.Id, car.RepairMechanicId, best.Id));
        }
        var loads = techs.Select(t => new MechanicLoad(t, current[t.Id],
            other[t.Id] + estimates.Sum(e => e.Time[t.Id]), balanced[t.Id],
            assignments.Count(a => a.StaffId == t.Id))).ToArray();
        return new(loads, assignments.ToArray());
    }
}
