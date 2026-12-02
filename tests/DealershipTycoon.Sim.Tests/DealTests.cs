using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;

namespace DealershipTycoon.Sim.Tests;

public class DealTests
{
    /// <summary>The demo store, run until a salesperson opens a deal.</summary>
    private static (Simulation Sim, Deal Deal) RunUntilDeal(ulong seed = 5)
    {
        var sim = TestContent.NewGame(seed);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        for (int i = 0; i < SimTime.TicksPerDay * 3; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
            if (sim.OpenDeals.FirstOrDefault() is { } deal)
            {
                return (sim, deal);
            }
        }

        throw new InvalidOperationException("No deal opened in three days.");
    }

    private static void RunUntilClosed(Simulation sim, Deal deal, List<SimEvent> events)
    {
        for (int i = 0; i < SimTime.TicksPerHour * 3 && sim.FindDeal(deal.Id) is not null; i++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }
    }

    [Fact]
    public void Taking_over_and_accepting_the_offer_sells_at_that_price()
    {
        var (sim, deal) = RunUntilDeal();
        InventoryTests.Run(sim, new TakeOverDealCommand(deal.Id));
        long offer = deal.CustomerOffer;
        var events = InventoryTests.Run(sim, new AcceptOfferCommand(deal.Id));
        Assert.Empty(events.OfType<CommandRejected>());

        RunUntilClosed(sim, deal, events);

        var sale = Assert.Single(events.OfType<CarSold>(), s => s.CarId == deal.CarId);
        Assert.Equal(offer, sale.Price);
    }

    [Fact]
    public void Customers_come_up_toward_their_limit_then_walk_if_pushed()
    {
        var (sim, deal) = RunUntilDeal(seed: 9);
        InventoryTests.Run(sim, new TakeOverDealCommand(deal.Id));
        long first = deal.CustomerOffer;
        long greedy = deal.Walkaway * 3;

        InventoryTests.Run(sim, new CounterOfferCommand(deal.Id, greedy));
        if (deal.Status == DealStatus.Open)
        {
            Assert.True(deal.CustomerOffer >= first);
            Assert.True(deal.CustomerOffer <= deal.Walkaway);
        }

        for (int round = 0; round < 6 && deal.Status == DealStatus.Open; round++)
        {
            InventoryTests.Run(sim, new CounterOfferCommand(deal.Id, greedy));
        }

        Assert.Equal(DealStatus.WalkedAway, deal.Status);
    }

    [Fact]
    public void A_counter_within_their_limit_is_accepted()
    {
        var (sim, deal) = RunUntilDeal(seed: 11);
        InventoryTests.Run(sim, new TakeOverDealCommand(deal.Id));

        InventoryTests.Run(sim, new CounterOfferCommand(deal.Id, deal.Walkaway));

        Assert.Equal(DealStatus.Agreed, deal.Status);
        Assert.Equal(deal.Walkaway, deal.AgreedPrice);
    }

    /// <summary>Runs demo stores until a salesperson opens a deal that comes with a trade-in.</summary>
    private static (Simulation Sim, Deal Deal) RunUntilTradeInDeal()
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var sim = TestContent.NewGame(seed);
            DemoSetup.Build(sim);
            sim.ProcessCommands();
            for (int i = 0; i < SimTime.TicksPerDay * 2; i++)
            {
                sim.Tick();
                sim.DrainEvents([]);
                if (sim.OpenDeals.FirstOrDefault(d => d.TradeIn is not null) is { } deal)
                {
                    return (sim, deal);
                }
            }
        }

        throw new InvalidOperationException("No trade-in deal in 40 stores.");
    }

    [Theory]
    [InlineData(TradeInPlan.KeepAndRecon)]
    [InlineData(TradeInPlan.Wholesale)]
    [InlineData(TradeInPlan.Decline)]
    public void The_trade_in_plan_decides_where_the_old_car_ends_up(TradeInPlan plan)
    {
        var (sim, deal) = RunUntilTradeInDeal();
        int tradeId = deal.TradeIn!.Id;
        InventoryTests.Run(sim, new TakeOverDealCommand(deal.Id));
        Assert.Empty(InventoryTests.Run(sim, new SetTradeInCommand(deal.Id, plan)).OfType<CommandRejected>());
        var events = InventoryTests.Run(sim, new AcceptOfferCommand(deal.Id));
        RunUntilClosed(sim, deal, events);

        Assert.Contains(events, e => e is CarSold s && s.CarId == deal.CarId);
        switch (plan)
        {
            case TradeInPlan.KeepAndRecon:
                Assert.Contains(events, e => e is CarAcquired a && a.CarId == tradeId);
                Assert.Equal(Inventory.CarStatus.InRecon, sim.FindCar(tradeId)!.Status);
                Assert.Contains(tradeId, sim.State.ReconQueue);
                break;
            case TradeInPlan.Wholesale:
                Assert.Contains(events, e => e is CarWholesaled w && w.CarId == tradeId);
                Assert.Null(sim.FindCar(tradeId));
                break;
            default:
                Assert.DoesNotContain(events, e => e is CarAcquired a && a.CarId == tradeId);
                break;
        }
    }

    [Fact]
    public void Keep_and_recon_is_refused_without_a_recon_bay_and_tech()
    {
        var (sim, deal) = RunUntilTradeInDeal();
        foreach (var tech in sim.Staff.Where(s => s.Role == "recon_tech").ToList())
        {
            InventoryTests.Run(sim, new FireCommand(tech.Id));
        }

        var rejected = InventoryTests.Run(sim, new SetTradeInCommand(deal.Id, TradeInPlan.KeepAndRecon)).OfType<CommandRejected>();
        Assert.Contains("recon tech", Assert.Single(rejected).Reason);
    }

    [Fact]
    public void Trade_ins_join_the_inventory_owned_outright()
    {
        int tradeIns = 0;
        for (ulong seed = 1; seed <= 6 && tradeIns == 0; seed++)
        {
            var sim = TestContent.NewGame(seed);
            DemoSetup.Build(sim);
            sim.ProcessCommands();
            var events = new List<SimEvent>();
            for (int i = 0; i < SimTime.TicksPerDay * 4; i++)
            {
                sim.Tick();
                sim.DrainEvents(events);
            }

            foreach (var acquired in events.OfType<CarAcquired>().Where(e => e.How == "trade-in"))
            {
                tradeIns++;
                if (sim.FindCar(acquired.CarId) is { } car)
                {
                    Assert.Equal(0, car.FloorplanOwed);
                    Assert.True(car.PurchaseCost > 0);
                }
            }
        }

        Assert.True(tradeIns > 0);
    }
}
