using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim;
public sealed partial class Simulation
{
    public bool IsUnlocked(string unlockId) => State.Unlocked.Contains(unlockId);

    /// <summary>First time only: records it and publishes <see cref="SystemUnlocked"/> for the intro card.</summary>
    internal void Unlock(string unlockId)
    {
        if (State.MutableUnlocked.Add(unlockId))
        {
            Publish(new SystemUnlocked(Clock.Tick, unlockId));
        }
    }

    public bool IsGoalDone(string goalId) => State.CompletedGoals.Contains(goalId);

    /// <summary>Disables or skips the guided tutorial without unlocking career milestones.</summary>
    public void SkipTutorial()
    {
        foreach (string id in Goals.All)
        {
            State.MutableCompletedGoals.Add(id);
        }
    }

    internal void CompleteGoal(string goalId)
    {
        if (State.MutableCompletedGoals.Add(goalId))
        {
            Publish(new GoalCompleted(Clock.Tick, goalId, State.CompletedGoals.Count >= Goals.All.Count));
        }
    }

    /// <summary>
    /// An established business (scenario, demo): every system is already in use and the first-week goals don't
    /// apply, so no intro cards and no goals.
    /// </summary>
    public void MarkEstablished()
    {
        foreach (string id in Unlocks.All)
        {
            State.MutableUnlocked.Add(id);
        }

        foreach (string id in Goals.All)
        {
            State.MutableCompletedGoals.Add(id);
        }
    }
}
