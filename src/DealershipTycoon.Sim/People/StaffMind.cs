namespace DealershipTycoon.Sim.People;

/// <summary>What a staff member on the map is doing. Filled in with staff (Build 5).</summary>
public sealed class StaffMind
{
    public required int StaffId { get; init; }

    /// <summary>Role id from roles.json.</summary>
    public required string Role { get; init; }
}
