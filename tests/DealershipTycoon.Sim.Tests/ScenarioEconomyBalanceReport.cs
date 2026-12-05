using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

public class ScenarioEconomyBalanceReport(ITestOutputHelper output)
{
    [Theory]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Premade_lots_have_a_viable_first_month(string scenario)
    {
        var results = new List<long>();
        foreach (ulong seed in new ulong[] { 3, 17, 41 })
        {
            var sim = PlayableScenarios.Create(TestContent.Database, scenario, seed);
            long start = Equity(sim);
            var events = new List<SimEvent>();
            for (int day = 0; day < 8; day++) TradeDay(sim, events);

            long change = Equity(sim) - start;
            results.Add(change);
            int sold = events.OfType<CarSold>().Count();
            output.WriteLine($"{scenario} seed {seed}: {sold} sales, equity change {change:N0}, cash {sim.Ledger.Cash:N0}");
            Assert.True(sold > 0 && !sim.State.Rules.Bankrupt, $"Seed {seed} did not trade successfully.");
        }

        Assert.True(results.Count(change => change > 0) >= 2,
            $"Most starts should cover their costs for the first short month: {string.Join(", ", results)}");
    }

    [Theory]
    [InlineData(3UL)]
    [InlineData(17UL)]
    [InlineData(41UL)]
    public void A_new_owner_can_trade_profitably_on_the_default_lot(ulong seed)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, TestContent.Scenario, seed);
        long start = Equity(sim);
        var events = new List<SimEvent>();
        int lastAuction = -1;
        for (int day = 0; day < 24; day++)
        {
            if (sim.Calendar.IsAuctionDay(sim.Today) && sim.Today != lastAuction)
            {
                lastAuction = sim.Today;
                BuyAtGuide(sim, sim.SaleSpaces); // the off-sale space is no place to hold stock
            }

            TradeDay(sim, events);
        }

        int bought = events.OfType<AuctionWon>().Count();
        int sold = events.OfType<CarSold>().Count();
        long change = Equity(sim) - start;
        output.WriteLine($"Starter seed {seed}: {bought} bought, {sold} sold, equity change {change:N0}");
        // The lot starts with three cars: it has to sell through them and buy more to keep going.
        Assert.True(bought >= 2 && sold >= 3, "The starter lot should sell and replenish its stock.");
        Assert.True(change > 0 && !sim.State.Rules.Bankrupt, "Trading at guide on the starter lot should be viable.");
    }

    [Fact]
    public void A_restocked_flagship_can_cover_four_months_of_running_costs()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "regional_late", 17);
        long openingEquity = Equity(sim);
        long openingCash = sim.Ledger.Cash;
        int stockTarget = sim.Cars.Count;
        int nextModel = 0;
        int lastAuction = -1;
        var events = new List<SimEvent>();
        for (int day = 0; day < 32; day++)
        {
            if (sim.Calendar.IsAuctionDay(sim.Today) && sim.Today != lastAuction)
            {
                lastAuction = sim.Today;
                BuyAtGuide(sim, stockTarget);
            }

            var lineup = sim.CurrentFactoryLineup();
            int vacancies = stockTarget - sim.Cars.Count;
            for (int i = 0; i < vacancies; i++)
            {
                sim.Commands.Enqueue(new OrderNewCarCommand(lineup[(nextModel++ * 7) % lineup.Count].Id));
                sim.ProcessCommands();
            }

            TradeDay(sim, events);
        }

        int sold = events.OfType<CarSold>().Count();
        long gain = Equity(sim) - openingEquity;
        output.WriteLine($"Flagship: {sold} sales, {sim.Cars.Count} in stock, equity change {gain:N0}, cash change {sim.Ledger.Cash - openingCash:N0}");
        Assert.True(sold > stockTarget && sim.Cars.Count >= stockTarget * 0.8, "The store must turn over its stock and stay stocked.");
        Assert.True(gain > 0 && sim.Ledger.Cash >= openingCash * 0.9 && !sim.State.Rules.Bankrupt,
            "Restocking should build equity without draining cash.");
    }

    private static void BuyAtGuide(Simulation sim, int stockTarget)
    {
        foreach (var lot in sim.State.Auction.Lots.Where(lot => lot.Status == LotStatus.Open).ToArray())
        {
            if (sim.Cars.Count >= stockTarget || sim.BestFreeStall() is null) break;
            long bid = sim.Guide.AuctionWholesale(sim.FindAnyCar(lot.CarId)!);
            sim.Commands.Enqueue(new PlaceBidCommand(lot.Id, bid));
            sim.ProcessCommands();
        }
    }

    private static void TradeDay(Simulation sim, List<SimEvent> events)
    {
        for (int tick = 0; tick < SimTime.TicksPerDay; tick++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }
    }

    private static long Equity(Simulation sim) =>
        sim.Ledger.Cash + sim.Cars.Values.Sum(car => car.PurchaseCost) - sim.Ledger.FloorplanBalance;
}
