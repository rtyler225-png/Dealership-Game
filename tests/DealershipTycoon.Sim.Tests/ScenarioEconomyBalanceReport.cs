using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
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

    /// <summary>
    /// Judged over a dozen careers together: one career's month is mostly luck (the same seed can sell one car or
    /// five after any change to what a shopper looks at), so it says nothing alone.
    /// </summary>
    [Fact]
    public void A_new_owner_can_trade_profitably_on_the_default_lot()
    {
        const int careers = 12;
        int bought = 0, sold = 0, ahead = 0;
        for (ulong seed = 1; seed <= careers; seed++)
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

            int won = events.OfType<AuctionWon>().Count(), gone = events.OfType<CarSold>().Count();
            long change = Equity(sim) - start;
            output.WriteLine($"Starter seed {seed}: {won} bought, {gone} sold, equity change {change:N0}");
            Assert.False(sim.State.Rules.Bankrupt, $"Seed {seed} went bankrupt.");
            bought += won;
            sold += gone;
            if (change > 0) ahead++;
        }

        // The lot starts with three cars: on average it has to sell through them and buy more to keep going.
        output.WriteLine($"Starter: {bought / (double)careers:0.0} bought and {sold / (double)careers:0.0} sold on average; {ahead} of {careers} ahead");
        Assert.True(sold >= careers * 4, "The starter lot should sell through its stock.");
        Assert.True(bought >= careers * 2, "The starter lot should be able to replenish.");
        Assert.True(ahead >= careers * 3 / 4, "Trading at guide on the starter lot should be viable.");
    }

    [Theory]
    [InlineData(TestContent.Scenario, 4)]
    [InlineData("crossroads_mid", 3)]
    public void A_single_lot_can_raise_cash_and_trade_after_saving_through_a_market_update(string scenario, int seed)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, (ulong)seed);
        int stockTarget = sim.Cars.Values.Count(sim.IsForSale);
        var before = new List<SimEvent>();
        for (int day = 0; day <= sim.Calendar.DaysPerMonth; day++)
        {
            if (sim.Calendar.IsAuctionDay(sim.Today)) BuyAtGuide(sim, stockTarget);
            TradeDay(sim, before);
        }
        Assert.Contains(before, e => e is CarSold);
        var update = Assert.Single(before.OfType<MarketBookUpdated>());

        string json = SaveSerializer.Serialize(sim.CreateSave());
        var resumed = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(json));
        Assert.Equal(sim.Clock.Tick, resumed.Clock.Tick);
        Assert.Equal(sim.Ledger.Cash, resumed.Ledger.Cash);
        Assert.Equal(sim.Ledger.FloorplanBalance, resumed.Ledger.FloorplanBalance);
        Assert.Equal(sim.Cars.Keys.Order(), resumed.Cars.Keys.Order());
        Assert.Equal(sim.Market.Segments.OrderBy(s => s.Key).Select(s => s.Value.PublishedBookIndex),
            resumed.Market.Segments.OrderBy(s => s.Key).Select(s => s.Value.PublishedBookIndex));
        Assert.Null(resumed.FindCashRecoverySale(resumed.GetCashOutlook()));

        // Exercise the cash-short case with a deliberate opening expense, then choose a dealer sale that raises cash.
        long bills = resumed.GetCashOutlook().Bills;
        resumed.Pay(LedgerCategory.Other, resumed.Ledger.Cash - bills + 250, "Test cash squeeze");
        var outlook = resumed.GetCashOutlook();
        Assert.True(outlook.CashAfterBills < 0);
        var candidate = resumed.FindCashRecoverySale(outlook);
        Assert.NotNull(candidate);
        long cashBefore = resumed.Ledger.Cash;
        long expected = candidate.Value.CashAfterPayoff;
        Assert.True(expected > 0);
        var sale = InventoryTests.Run(resumed, new WholesaleCarCommand(candidate.Value.CarId));
        Assert.Equal(candidate.Value.Profit, Assert.Single(sale.OfType<CarWholesaled>()).Profit);
        Assert.Equal(cashBefore + expected, resumed.Ledger.Cash);

        var after = new List<SimEvent>();
        for (int day = 0; day <= resumed.Calendar.DaysPerMonth * 2; day++)
        {
            if (resumed.Calendar.IsAuctionDay(resumed.Today)) BuyAtGuide(resumed, stockTarget);
            TradeDay(resumed, after);
        }
        Assert.Contains(after, e => e is AuctionWon);
        Assert.Contains(after, e => e is CarSold);
        Assert.False(resumed.State.Rules.Bankrupt);
        output.WriteLine($"{scenario}, seed {seed}: resumed after {update.Month}/{update.Year}; dealer sale freed ${expected:N0}, "
            + $"then won {after.OfType<AuctionWon>().Count()} cars and sold {after.OfType<CarSold>().Count()} at retail.");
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

    /// <summary>A store that turns lending on has to see loan buyers often enough for the choice to matter.</summary>
    [Fact]
    public void BalanceReport_what_lending_does_to_a_used_lot()
    {
        foreach (var (name, weakest, down) in new[] { ("no loans", (CreditGrade?)null, 20), ("Fair, 20% down", CreditGrade.Fair, 20),
                     ("Shaky, 20% down", CreditGrade.Shaky, 20), ("Bad, 10% down", CreditGrade.Bad, 10) })
        {
            int sales = 0, loans = 0;
            long cash = 0, stock = 0, owed = 0, lowest = 0;
            const int careers = 4, days = 24;
            for (ulong seed = 1; seed <= careers; seed++)
            {
                var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", seed);
                sim.State.Rules.MinSaleCondition = 0; // the scripted owner never repairs, so nothing may be held back
                if (weakest is { } credit)
                {
                    sim.Commands.Enqueue(new SetLendingPolicyCommand(true, credit, down));
                    sim.ProcessCommands();
                }

                var events = new List<SimEvent>();
                int target = sim.Cars.Count, lastAuction = -1;
                long low = sim.Ledger.Cash;
                for (int day = 0; day < days; day++)
                {
                    if (sim.Calendar.IsAuctionDay(sim.Today) && sim.Today != lastAuction)
                    {
                        lastAuction = sim.Today;
                        BuyAtGuide(sim, target);
                    }

                    TradeDay(sim, events);
                    low = Math.Min(low, sim.Ledger.Cash);
                }

                sales += events.OfType<CarSold>().Count();
                loans += sim.Loans.Count;
                cash += sim.Ledger.Cash;
                stock += sim.Cars.Values.Sum(car => car.PurchaseCost) - sim.Ledger.FloorplanBalance;
                owed += sim.Loans.Sum(loan => loan.Owed);
                lowest += low;
            }

            output.WriteLine($"{name}: {sales / (double)careers:0.0} sales ({loans / (double)careers:0.0} on loan), cash {cash / careers:N0}, "
                + $"lowest cash {lowest / careers:N0}, stock equity {stock / careers:N0}, still owed to the store {owed / careers:N0}");
            if (weakest is not null) Assert.True(loans >= careers * 2, $"{name}: only {loans / (double)careers:0.0} loans in {days} days.");
        }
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
