using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.People;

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
    public void Salesperson_honors_a_markdown_even_when_the_store_takes_a_loss()
    {
        var (sim, deal) = RunUntilDeal();
        var car = sim.FindCar(deal.CarId)!;
        car.PurchaseCost = 100_000;
        InventoryTests.Run(sim, new SetStickerPriceCommand(car.Id, 500));
        if (deal.HasTradeIn)
            InventoryTests.Run(sim, new SetTradeInCommand(deal.Id, TradeInPlan.Decline));

        var events = new List<SimEvent>();
        RunUntilClosed(sim, deal, events);

        var sale = Assert.Single(events.OfType<CarSold>(), sale => sale.CarId == car.Id);
        Assert.Equal(500, sale.Price);
        Assert.True(sale.Profit < 0);
    }

    [Fact]
    public void Letting_the_salesperson_go_mid_deal_closes_the_deal()
    {
        var (sim, deal) = RunUntilDeal();
        InventoryTests.Run(sim, new TakeOverDealCommand(deal.Id));
        var seller = sim.State.Staff.Single(s => s.PersonId == deal.SalespersonPersonId);

        var events = InventoryTests.Run(sim, new FireCommand(seller.Id));

        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Null(sim.FindDeal(deal.Id));
        Assert.DoesNotContain(sim.OpenDeals, d => d.Id == deal.Id);
        Assert.Contains(events.OfType<DealFellThrough>(), e => e.CarId == deal.CarId);
        Assert.NotEqual(deal.SalespersonPersonId, sim.FindPerson(deal.CustomerPersonId)?.Customer?.SalespersonId);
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

        InventoryTests.Run(sim, new CounterOfferCommand(deal.Id, deal.EffectiveWalkaway));

        Assert.Equal(DealStatus.Agreed, deal.Status);
        Assert.Equal(deal.EffectiveWalkaway, deal.AgreedPrice);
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
                if (sim.OpenDeals.FirstOrDefault(d => d.HasTradeIn) is { } deal)
                {
                    return (sim, deal);
                }
            }
        }

        throw new InvalidOperationException("No trade-in deal in 40 stores.");
    }

    [Theory]
    [InlineData(TradeInPlan.Keep, false)]
    [InlineData(TradeInPlan.Wholesale, false)]
    [InlineData(TradeInPlan.Decline, false)]
    [InlineData(TradeInPlan.Keep, true)]
    public void Deal_cash_quote_matches_the_signing_cash_flow(TradeInPlan plan, bool sandbox)
    {
        var (sim, deal) = RunUntilTradeInDeal();
        var soldCar = sim.FindCar(deal.CarId)!;
        var trade = sim.FindAnyCar(deal.TradeInCarId)!;
        long dealerOffer = sim.Guide.Wholesale(trade);
        sim.State.Rules.Sandbox = false;
        sim.Pay(LedgerCategory.Other, sim.Ledger.Cash, "Test cash position");
        sim.State.Rules.Sandbox = sandbox;
        InventoryTests.Run(sim, new SetTradeInCommand(deal.Id, plan));

        long price = soldCar.FloorplanOwed + deal.TradeInAllowance - 1;
        long cashChange = sim.EstimateCashFromDeal(soldCar, deal, price, plan);
        long expectedCash = plan switch
        {
            TradeInPlan.Wholesale => dealerOffer - 1,
            TradeInPlan.Decline => deal.TradeInAllowance - 1,
            _ => sandbox ? deal.TradeInAllowance - 1 : -1,
        };
        Assert.Equal(expectedCash, cashChange);
        var seller = sim.FindPerson(deal.SalespersonPersonId)!.Staff!;
        seller.Task = StaffTask.Signing;
        seller.TaskUntil = sim.Clock.Tick;
        seller.AgreedPrice = price;
        sim.FindPerson(deal.CustomerPersonId)!.StopMoving();
        var events = new List<SimEvent>();

        RunUntilClosed(sim, deal, events);

        Assert.Single(events.OfType<CarSold>(), sale => sale.CarId == deal.CarId);
        Assert.Equal(cashChange, sim.Ledger.Cash);
    }

    [Theory]
    [InlineData(TradeInPlan.KeepAndRecon)]
    [InlineData(TradeInPlan.Wholesale)]
    [InlineData(TradeInPlan.Decline)]
    public void The_trade_in_plan_decides_where_the_old_car_ends_up(TradeInPlan plan)
    {
        var (sim, deal) = RunUntilTradeInDeal();
        int tradeId = deal.TradeInCarId;
        InventoryTests.Run(sim, new TakeOverDealCommand(deal.Id));
        Assert.Empty(InventoryTests.Run(sim, new SetTradeInCommand(deal.Id, plan)).OfType<CommandRejected>());
        var events = InventoryTests.Run(sim, new AcceptOfferCommand(deal.Id));
        RunUntilClosed(sim, deal, events);

        Assert.Contains(events, e => e is CarSold s && s.CarId == deal.CarId);
        switch (plan)
        {
            case TradeInPlan.KeepAndRecon:
                Assert.Contains(events, e => e is CarAcquired a && a.CarId == tradeId);
                Assert.Equal(Inventory.CarStatus.OnStall, sim.FindCar(tradeId)!.Status); // on sale until a mechanic starts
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

    private static Deal TradeDeal(long allowance, long number, long payoff, TradeInPlan plan = TradeInPlan.Keep) => new()
    {
        Id = 1,
        CustomerPersonId = 2,
        SalespersonPersonId = 3,
        CarId = 4,
        Walkaway = 10_000,
        MaxRounds = 4,
        TradeInCarId = 5,
        TradeInAcv = 2_000,
        TradeInAllowance = allowance,
        CustomerTradeNumber = number,
        TradeInPayoff = payoff,
        TradeInPlan = plan,
    };

    [Fact]
    public void A_short_allowance_and_negative_equity_come_out_of_what_the_customer_will_pay()
    {
        // Their number met, no loan: the trade costs nothing on the car's price.
        Assert.Equal(10_000, TradeDeal(2_400, 2_400, 0).EffectiveWalkaway);

        // $600 under their number counts at the shortfall weight.
        Assert.Equal(10_000 - (long)Math.Round(600 * Deal.TradeShortfallWeight), TradeDeal(1_800, 2_400, 0).EffectiveWalkaway);

        // They owe $3,000 on a car the store gives $2,400 for: the $600 gap comes straight out of their budget.
        var upsideDown = TradeDeal(2_400, 2_400, 3_000);
        Assert.True(upsideDown.TradeUpsideDown);
        Assert.Equal(10_000 - 600, upsideDown.EffectiveWalkaway);

        // A loan smaller than the allowance doesn't matter to the price.
        Assert.Equal(10_000, TradeDeal(2_400, 2_400, 1_000).EffectiveWalkaway);

        // However far under water, the trade takes at most 30% off what they'll pay for the car.
        Assert.Equal(7_000, TradeDeal(0, 2_400, 9_000).EffectiveWalkaway);

        // Decline the trade and they keep the car and the loan: back to their full limit.
        Assert.Equal(10_000, TradeDeal(1_000, 2_400, 3_000, TradeInPlan.Decline).EffectiveWalkaway);
    }

    [Fact]
    public void Lowballing_the_trade_pulls_their_offer_down_and_sours_them_and_meeting_their_number_does_not()
    {
        var (sim, deal) = RunUntilTradeInDeal();
        InventoryTests.Run(sim, new TakeOverDealCommand(deal.Id), new SetTradeInCommand(deal.Id, TradeInPlan.Keep));
        Assert.True(deal.TradeInAcv > 0);
        Assert.True(deal.CustomerTradeNumber >= deal.TradeInAllowance);
        Assert.True(deal.CustomerOffer <= deal.EffectiveWalkaway);

        double mood = deal.Mood;
        long fairLimit = deal.EffectiveWalkaway;
        Assert.Empty(InventoryTests.Run(sim, new SetTradeAllowanceCommand(deal.Id, 0)).OfType<CommandRejected>());
        Assert.True(deal.Mood < mood);
        Assert.True(deal.EffectiveWalkaway < fairLimit);
        Assert.True(deal.CustomerOffer <= deal.EffectiveWalkaway);

        double soured = deal.Mood;
        InventoryTests.Run(sim, new SetTradeAllowanceCommand(deal.Id, deal.CustomerTradeNumber));
        Assert.Equal(soured, deal.Mood); // raising it back doesn't undo the insult...
        Assert.True(deal.EffectiveWalkaway > fairLimit || deal.TradeInAllowance == deal.CustomerTradeNumber); // ...but their limit recovers
        long lienGap = Math.Min((long)(deal.Walkaway * Deal.MaxTradePenaltyShare), Math.Max(0, deal.TradeInPayoff - deal.TradeInAllowance));
        Assert.Equal(deal.Walkaway - lienGap, deal.EffectiveWalkaway);

        Assert.NotEmpty(InventoryTests.Run(sim, new SetTradeAllowanceCommand(deal.Id, -5)).OfType<CommandRejected>());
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
        Assert.Contains("mechanic", Assert.Single(rejected).Reason);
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
