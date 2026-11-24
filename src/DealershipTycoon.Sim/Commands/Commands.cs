namespace DealershipTycoon.Sim.Commands;

/// <summary>
/// The only way anything outside the sim changes sim state. The player's clicks, a future controllable
/// owner character, debug tools and tests all issue the same commands. A command checks that it is
/// allowed, then applies itself; if it is not allowed, nothing changes and the player is told why.
/// </summary>
public interface ISimCommand
{
    CommandResult Execute(Simulation sim);
}

public readonly record struct CommandResult(bool Succeeded, string? Error)
{
    public static CommandResult Ok => new(true, null);

    public static CommandResult Fail(string error) => new(false, error);
}

/// <summary>
/// Commands waiting to be applied. They are applied in the order they were issued, at frame boundaries
/// and at the start of each tick, never in the middle of one. That way building still works while paused.
/// </summary>
public sealed class CommandQueue
{
    private List<ISimCommand> _pending = [];
    private List<ISimCommand> _spare = [];

    public int Count => _pending.Count;

    public void Enqueue(ISimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _pending.Add(command);
    }

    /// <summary>Takes every pending command. Commands issued while these run wait for the next batch.</summary>
    internal List<ISimCommand> TakeAll()
    {
        (_pending, _spare) = (_spare, _pending);
        _pending.Clear();
        return _spare;
    }
}
