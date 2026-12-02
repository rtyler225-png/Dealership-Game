using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// The prototype's one event: at 2 a.m. a car may be stolen off the lot. Dark, unlit stalls are the risk;
/// light poles cut it sharply and cars inside a building are safe. Insurance pays off the floorplan, the
/// store pays the deductible and loses whatever it had put into the car.
/// </summary>
internal sealed class TheftSystem : ISimSystem
{
    public const double RiskPerUnlitCar = 0.012;
    public const double LitRiskFactor = 0.2;
    public const long Deductible = 500;

    public void Tick(Simulation sim)
    {
        if (sim.Clock.Tick % SimTime.TicksPerDay != SimTime.TicksPerHour * 2)
        {
            return;
        }

        var rng = sim.State.Random;
        foreach (var car in sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).OrderBy(c => c.Id).ToList())
        {
            double risk = RiskFor(sim, car);
            if (risk > 0 && rng.Chance(risk))
            {
                Steal(sim, car);
                return; // one theft a night is plenty
            }
        }
    }

    public static double RiskFor(Simulation sim, Car car)
    {
        if (sim.World.FindStall(car.StallId) is not { } stall)
        {
            return 0;
        }

        if (sim.RoomsOn(stall.Level).IsIndoor(new TileCoord(stall.Rect.X, stall.Rect.Y)))
        {
            return 0;
        }

        bool lit = sim.World.Floors[stall.Level].Objects.Any(o => o.DefId == "light_pole"
            && new WorldPos(o.Footprint.X + 0.5, o.Footprint.Y + 0.5).DistanceTo(stall.Center) <= Simulation.LightPoleRadius);
        return RiskPerUnlitCar * (lit ? LitRiskFactor : 1);
    }

    internal static void Steal(Simulation sim, Car car)
    {
        string description = sim.Describe(car);
        long lost = car.TotalInvested;
        sim.ReleaseCarFromWork(car);

        // Insurance clears the floorplan; the store eats the deductible.
        sim.Ledger.FloorplanBalance -= car.FloorplanOwed;
        car.FloorplanOwed = 0;
        sim.RemoveCar(car, 0, LedgerCategory.Theft, $"Stolen: {description}");
        sim.Pay(LedgerCategory.Theft, Deductible, $"Insurance deductible: {description}");
        sim.Publish(new CarStolen(sim.Clock.Tick, car.Id, description, lost));
    }
}
