namespace DealershipTycoon.Sim.Events;

public sealed record CustomerArrived(long Tick, int PersonId) : SimEvent(Tick);

/// <summary>
/// A customer left. <paramref name="Bought"/> tells whether they drove off in a car, <paramref name="Reason"/> why not
/// when they didn't, and <paramref name="Unhappy"/> that they left annoyed.
/// </summary>
public sealed record CustomerLeft(long Tick, int PersonId, bool Bought, string Reason, bool Unhappy = false) : SimEvent(Tick);

/// <summary>A car was sold. <paramref name="Profit"/> is price minus everything invested in the car.</summary>
public sealed record CarSold(long Tick, int CarId, string Description, long Price, long Profit, int SalespersonStaffId) : SimEvent(Tick);
