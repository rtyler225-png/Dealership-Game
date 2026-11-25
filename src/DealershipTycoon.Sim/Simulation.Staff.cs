using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim;

// Hooks between inventory and staff. Filled in when staff arrive (Build 5).
public sealed partial class Simulation
{
    /// <summary>Gives a car move to an available porter. False if nobody can take it.</summary>
    internal bool TryAssignPorter(Car car, ParkingStall stall) => false;

    /// <summary>True when a salesperson is at work to look after customers.</summary>
    public bool HasSalesStaffOnShift => false;

    internal CommandResult QueueRecon(int carId) => CommandResult.Fail("You need a recon bay and a recon tech first.");

    /// <summary>Cancels any recon or porter work on a car that is leaving the store.</summary>
    internal void ReleaseCarFromWork(Car car)
    {
    }
}
