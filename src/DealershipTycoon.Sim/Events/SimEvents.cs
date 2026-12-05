namespace DealershipTycoon.Sim.Events;

// Events are how the sim tells the outside world that something happened (for alerts, sounds and UI).
// The sim publishes them during a tick; the game drains them once per frame. Events are facts about the
// past: the presentation layer reacts to them but never changes sim state in response, except by issuing
// commands. Every event records the tick it happened on.

public abstract record SimEvent(long Tick);

/// <summary>The store bought the ground in <paramref name="Strip"/> and the lot now includes it.</summary>
public sealed record LotGrown(long Tick, DealershipTycoon.Sim.Grid.TileRect Strip) : SimEvent(Tick);

/// <summary>Midnight passed. <paramref name="DayIndex"/> counts days since the scenario start (0 is the first day).</summary>
public sealed record DayStarted(long Tick, int DayIndex, Core.GameDate Date) : SimEvent(Tick);

public sealed record StoreOpened(long Tick) : SimEvent(Tick);

public sealed record StoreClosed(long Tick) : SimEvent(Tick);

/// <summary>A command could not be carried out. <paramref name="Reason"/> is written for the player.</summary>
public sealed record CommandRejected(long Tick, string Command, string Reason) : SimEvent(Tick);

/// <summary>The store's open hours or days changed.</summary>
public sealed record StoreHoursChanged(long Tick) : SimEvent(Tick);
