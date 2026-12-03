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

    /// <summary>An established business (scenario, demo, old save): everything is already in use, no intro cards.</summary>
    public void UnlockAll()
    {
        foreach (string id in Unlocks.All)
        {
            State.MutableUnlocked.Add(id);
        }
    }
}
