using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Runs once at midnight: floorplan interest and curtailments, upkeep, aged-car flags, the weekly
/// auction list, month-end and the bankruptcy check.
/// </summary>
internal sealed class DailySystem : ISimSystem
{
    public void Tick(Simulation sim)
    {
        if (sim.Clock.Tick % SimTime.TicksPerDay != 0)
        {
            return;
        }

        RunDay(sim);
    }

    internal static void RunDay(Simulation sim)
    {
        var clock = sim.Clock;
        if (clock.Date.Day == 1)
        {
            sim.Publish(new MonthStarted(clock.Tick, clock.Date.AddDays(-1)));
        }

        long interest = ChargeFloorplan(sim, out long curtailments);
        long upkeep = ChargeUpkeep(sim);
        long wages = StaffPayroll.PayDay(sim);
        FlagAgedCars(sim);

        if (clock.DayOfWeek == DayOfWeek.Monday)
        {
            AuctionSystem.PostList(sim);
        }

        sim.Publish(new DailyCharges(clock.Tick, interest, upkeep + wages, curtailments));
        CheckBankruptcy(sim);
    }

    private static long ChargeFloorplan(Simulation sim, out long curtailments)
    {
        var balance = sim.Content.Balance.Floorplan;
        long interest = 0;
        curtailments = 0;
        foreach (var car in sim.State.Cars.Values.OrderBy(c => c.Id))
        {
            if (car.FloorplanOwed <= 0)
            {
                continue;
            }

            long carInterest = (long)Math.Round(car.FloorplanOwed * balance.DailyInterestRate);
            car.InterestPaid += carInterest;
            interest += carInterest;

            if (!car.CurtailmentPaid && car.DaysInStock(sim.Today) >= balance.CurtailmentDays)
            {
                long due = Math.Min(car.FloorplanOwed, (long)Math.Round(car.PurchaseCost * balance.CurtailmentRate));
                car.FloorplanOwed -= due;
                sim.Ledger.FloorplanBalance -= due;
                car.CurtailmentPaid = true;
                curtailments += due;
                sim.Pay(LedgerCategory.FloorplanCurtailment, due, $"Curtailment: {sim.Describe(car)}");
            }
        }

        sim.Pay(LedgerCategory.FloorplanInterest, interest, $"Floorplan interest ({sim.State.Cars.Count} cars)");
        return interest;
    }

    private static long ChargeUpkeep(Simulation sim)
    {
        var upkeep = sim.Content.Balance.Upkeep;
        int indoorTiles = 0;
        int lights = 0;
        for (int level = 0; level < sim.World.Floors.Count; level++)
        {
            indoorTiles += sim.RoomsOn(level).Rooms.Sum(r => r.Tiles.Count);
            lights += sim.World.Floors[level].Objects.Count(o => o.DefId == "light_pole");
        }

        long total = (long)Math.Round(upkeep.DailyBase + indoorTiles * upkeep.PerIndoorTile + lights * upkeep.PerLightPole);
        sim.Pay(LedgerCategory.Utilities, total, "Rent, power and phone");
        return total;
    }

    private static void FlagAgedCars(Simulation sim)
    {
        int aged = sim.Content.Balance.Inventory.AgedCarDays;
        foreach (var car in sim.State.Cars.Values)
        {
            if (car.DaysInStock(sim.Today) == aged)
            {
                sim.Publish(new CarAged(sim.Clock.Tick, car.Id, aged));
            }
        }
    }

    private static void CheckBankruptcy(Simulation sim)
    {
        var ledger = sim.Ledger;
        var rules = sim.State.Rules;
        if (rules.Sandbox || rules.Bankrupt)
        {
            ledger.DaysNegativeCash = 0;
            return;
        }

        if (ledger.Cash >= 0)
        {
            ledger.DaysNegativeCash = 0;
            return;
        }

        ledger.DaysNegativeCash++;
        int allowed = sim.Content.Balance.Career.BankruptcyDaysNegativeCash;
        if (ledger.DaysNegativeCash >= allowed)
        {
            rules.Bankrupt = true;
            sim.Publish(new WentBankrupt(sim.Clock.Tick));
        }
        else
        {
            sim.Publish(new CashNegative(sim.Clock.Tick, ledger.DaysNegativeCash, allowed));
        }
    }
}

/// <summary>Posts the weekly auction list.</summary>
internal static class AuctionSystem
{
    public static void PostList(Simulation sim)
    {
        var house = sim.State.Auction;
        var rng = sim.State.Random;
        var balance = sim.Content.Balance;
        int year = sim.Content.Scenarios.Get(sim.State.ScenarioId).Year;

        house.Lots.Clear();
        house.ListDay = sim.Today;
        for (int i = 0; i < balance.Auction.LotsPerWeek; i++)
        {
            var car = CarFactory.Create(sim.Content, rng, sim.State.NewId(), year);

            // The auction announces some problems; the rest stay hidden.
            foreach (var defect in car.Defects)
            {
                defect.Known = rng.Chance(0.5);
            }

            double grade = Math.Clamp(Math.Round((car.Condition / 20.0 + CarFactory.Normal(rng, 0, 0.3)) * 2) / 2, 1, 5);

            // Rival bidders half-see the hidden problems.
            long announced = sim.Guide.AuctionWholesale(car);
            double truth = sim.Guide.TrueRetail(car) * balance.Market.WholesaleRate;
            double spread = balance.Auction.RivalBidSpread;
            double rival = (announced * 0.5 + truth * 0.5) * (1 + (rng.NextDouble() * 2 - 1) * spread);
            house.Lots.Add(new AuctionLot(sim.State.NewId(), car, grade, MarketGuide.RoundTo(rival, 25)));
        }

        sim.Publish(new AuctionListPosted(sim.Clock.Tick, house.Lots.Count));
    }
}
