namespace DealershipTycoon.Sim.People;

/// <summary>How many shoppers gave the same reason for leaving without buying on one day.</summary>
public sealed record ShopperDeparture(int Day, string Reason, int Count);
