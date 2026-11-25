using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

/// <summary>
/// Not a pass/fail test: prints how a stocked lot performs at different markups, for tuning balance.json.
/// Run with: dotnet test --filter BalanceReport --logger "console;verbosity=detailed"
/// </summary>
public class BalanceReport
{
    private readonly ITestOutputHelper _output;

    public BalanceReport(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Demo_store_over_two_weeks_without_restocking()
    {
        for (ulong seed = 1; seed <= 3; seed++)
        {
            var sim = TestContent.NewGame(seed);
            Dev.DemoSetup.Build(sim);
            sim.ProcessCommands();
            long startCash = sim.Ledger.Cash;
            var events = new List<SimEvent>();
            for (int day = 1; day <= 14; day++)
            {
                for (int i = 0; i < SimTime.TicksPerDay; i++)
                {
                    sim.Tick();
                    sim.DrainEvents(events);
                }

                if (day is 3 or 7 or 14)
                {
                    var sales = events.OfType<CarSold>().ToList();
                    _output.WriteLine($"seed {seed} day {day,2}: cash {sim.Ledger.Cash - startCash,8:N0} vs start, {sales.Count} sold "
                                      + $"(avg profit {(sales.Count == 0 ? 0 : sales.Average(s => s.Profit)),5:N0}), {sim.Cars.Count} in stock, "
                                      + $"{events.OfType<CarStolen>().Count()} stolen, {events.OfType<StaffLeft>().Count()} staff left, rep {sim.State.Reputation:P0}");
                }
            }
        }

        Assert.True(true);
    }

    [Fact]
    public void Sales_by_markup_over_five_days()
    {
        foreach (double markup in new[] { -0.05, 0.0, 0.05, 0.12, 0.2 })
        {
            int arrivals = 0, sales = 0, walkouts = 0;
            long profit = 0;
            for (ulong seed = 1; seed <= 3; seed++)
            {
                var sim = CustomerTests.StockedLot(cars: 12, markup: markup, seed: seed);
                var events = new List<SimEvent>();
                for (int i = 0; i < SimTime.TicksPerDay * 5; i++)
                {
                    sim.Tick();
                    sim.DrainEvents(events);
                }

                arrivals += events.OfType<CustomerArrived>().Count();
                sales += events.OfType<CarSold>().Count();
                walkouts += events.OfType<CustomerLeft>().Count(e => e.Reason == "Unhappy");
                profit += events.OfType<CarSold>().Sum(e => e.Profit);
            }

            _output.WriteLine($"markup {markup,6:P0}: {arrivals / 15.0,5:0.0} visits/day, {sales / 15.0,4:0.0} sales/day, "
                              + $"{walkouts / 15.0,4:0.0} unhappy/day, avg profit/sale {(sales == 0 ? 0 : profit / sales),6:N0}");
        }

        Assert.True(true);
    }
}
