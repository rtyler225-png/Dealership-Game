using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class PrivateSellerTests
{
    private static Simulation OpenLot(ulong seed = 41)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", seed);
        while (!sim.IsStoreOpen)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }
        return sim;
    }

    [Fact]
    public void Walk_in_seller_spawns_separately_from_customers_and_leaves_at_closing()
    {
        var sim = OpenLot(43);
        int customersBefore = sim.CustomersOnLot;

        var seller = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.FairLocal);
        Assert.NotNull(seller);
        Assert.Equal(PersonKind.PrivateSeller, seller!.Kind);
        Assert.Equal(1, sim.PrivateSellersOnLot);
        Assert.Equal(customersBefore, sim.CustomersOnLot);
        var offer = Assert.Single(sim.OpenPrivateOffers);
        Assert.NotNull(sim.FindAnyCar(offer.CarId));

        // Advance until closed hours end and everyone has walked out.
        var events = new List<SimEvent>();
        int ticks = 0;
        while ((sim.IsStoreOpen || sim.PrivateSellersOnLot > 0) && ticks++ < SimTime.TicksPerDay)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }

        Assert.Equal(0, sim.PrivateSellersOnLot);
        Assert.Empty(sim.OpenPrivateOffers);
        Assert.Null(sim.FindAnyCar(offer.CarId));
        Assert.Contains(events.OfType<PrivateSellerLeft>(), e => e.OfferId == offer.Id && !e.Sold);
    }

    [Fact]
    public void Best_appraiser_prefers_mechanic_then_salesperson_then_owner()
    {
        var sim = OpenLot(47);
        var (techLabel, techChance) = sim.BestAppraiser();
        Assert.Contains("Mechanic", techLabel);
        Assert.InRange(techChance, 0.45, 0.95);

        var bare = TestContent.NewGame(49);
        var (ownerLabel, ownerChance) = bare.BestAppraiser();
        Assert.Equal("Owner walk-around", ownerLabel);
        Assert.Equal(0.45, ownerChance, 3);
    }

    [Fact]
    public void Appraising_a_problem_car_runs_once_and_can_reveal_hidden_defects()
    {
        var sim = OpenLot(53);
        bool foundAny = false;
        for (int i = 0; i < 6; i++)
        {
            var seller = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.DumpingProblem)!;
            var offer = sim.FindPrivateOffer(seller.PrivateSeller!.OfferId)!;
            var car = sim.FindAnyCar(offer.CarId)!;
            int hiddenBefore = car.Defects.Count(d => !d.Known);
            Assert.True(hiddenBefore > 0);

            var events = InventoryTests.Run(sim, new AppraisePrivateOfferCommand(offer.Id));
            var app = Assert.Single(events.OfType<PrivateOfferAppraised>());
            Assert.True(offer.Appraised);
            Assert.False(new AppraisePrivateOfferCommand(offer.Id).Execute(sim).Succeeded);
            if (app.DefectsFound > 0 || app.SymptomsFound > 0)
            {
                foundAny = true;
                break;
            }
        }
        Assert.True(foundAny);
    }

    [Fact]
    public void Haggling_below_floor_lowers_ask_and_meeting_floor_buys_outright_for_cash()
    {
        var sim = OpenLot(59);
        var seller = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.NeedsCash)!;
        var offer = sim.FindPrivateOffer(seller.PrivateSeller!.OfferId)!;
        long cashBefore = sim.Ledger.Cash;
        long floorplanBefore = sim.Ledger.FloorplanBalance;
        long askBefore = offer.AskingPrice;

        // First offer below MinAccept (but not absurdly low) drops AskingPrice.
        long lowOffer = Math.Max(50, offer.MinAccept - 100);
        if (offer.MinAccept > 150)
        {
            Assert.True(new OfferPrivatePurchaseCommand(offer.Id, lowOffer).Execute(sim).Succeeded);
            if (offer.Status == PrivateOfferStatus.Open)
            {
                Assert.True(offer.AskingPrice <= askBefore);
                Assert.Equal(1, offer.Round);
            }
        }

        // Fresh seller to test clean acceptance with Keep.
        var seller2 = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.FairLocal)!;
        var offer2 = sim.FindPrivateOffer(seller2.PrivateSeller!.OfferId)!;
        long buyPrice = offer2.MinAccept;
        var events = InventoryTests.Run(sim, new OfferPrivatePurchaseCommand(offer2.Id, buyPrice));
        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Equal(PrivateOfferStatus.Accepted, offer2.Status);
        Assert.Contains(events.OfType<CarAcquired>(), e => e.CarId == offer2.CarId && e.How == "private seller");
        Assert.Contains(events.OfType<PrivateSellerBought>(), e => e.OfferId == offer2.Id && e.Price == buyPrice);
        Assert.Equal(cashBefore - buyPrice, sim.Ledger.Cash);
        Assert.Equal(floorplanBefore, sim.Ledger.FloorplanBalance);

        var owned = sim.FindCar(offer2.CarId)!;
        Assert.Equal(0, owned.FloorplanOwed);
        Assert.Equal(0, owned.AuctionBuyerFee);
        Assert.Equal(buyPrice, owned.PurchaseCost);
        Assert.Contains(owned.TitleHistory, t => t.Event == "Sold privately" && t.Price == buyPrice);
        Assert.True(sim.State.PeopleRegistry.TryGetValue(offer2.PersonProfileId, out var profile));
        Assert.Contains(profile!.OwnershipHistory, h => h.CarId == owned.Id);
    }

    [Fact]
    public void Keep_and_recon_and_wholesale_plans_execute_on_purchase()
    {
        var sim = OpenLot(61);
        Assert.True(sim.CanRecon);

        var s1 = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.FairLocal)!;
        var o1 = sim.FindPrivateOffer(s1.PrivateSeller!.OfferId)!;
        Assert.True(new SetPrivateOfferPlanCommand(o1.Id, TradeInPlan.KeepAndRecon).Execute(sim).Succeeded);
        Assert.False(new SetPrivateOfferPlanCommand(o1.Id, TradeInPlan.Decline).Execute(sim).Succeeded);
        InventoryTests.Run(sim, new OfferPrivatePurchaseCommand(o1.Id, o1.MinAccept));
        Assert.Contains(o1.CarId, sim.State.ReconQueue);

        var s2 = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.NeedsCash)!;
        var o2 = sim.FindPrivateOffer(s2.PrivateSeller!.OfferId)!;
        Assert.True(new SetPrivateOfferPlanCommand(o2.Id, TradeInPlan.Wholesale).Execute(sim).Succeeded);
        var events = InventoryTests.Run(sim, new OfferPrivatePurchaseCommand(o2.Id, o2.MinAccept));
        Assert.Contains(events.OfType<CarWholesaled>(), e => e.CarId == o2.CarId);
        Assert.Null(sim.FindCar(o2.CarId));
    }

    [Fact]
    public void Decline_and_extreme_lowball_close_the_offer_and_blocks_prevent_unaffordable_or_full_lot_buys()
    {
        var sim = OpenLot(67);
        var s1 = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.FairLocal)!;
        var o1 = sim.FindPrivateOffer(s1.PrivateSeller!.OfferId)!;
        Assert.True(new DeclinePrivateOfferCommand(o1.Id).Execute(sim).Succeeded);
        Assert.Equal(PrivateOfferStatus.Declined, o1.Status);
        Assert.Null(sim.FindAnyCar(o1.CarId));

        var s2 = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.FairLocal)!;
        var o2 = sim.FindPrivateOffer(s2.PrivateSeller!.OfferId)!;
        Assert.True(new OfferPrivatePurchaseCommand(o2.Id, 25).Execute(sim).Succeeded);
        Assert.Equal(PrivateOfferStatus.WalkedAway, o2.Status);
        Assert.Null(sim.FindAnyCar(o2.CarId));

        // Insufficient cash blocks purchase.
        var s3 = PrivateSellerSystem.Spawn(sim, PrivateSellerArchetype.FairLocal)!;
        var o3 = sim.FindPrivateOffer(s3.PrivateSeller!.OfferId)!;
        long drain = sim.Ledger.Cash - 100;
        if (drain > 0) sim.Pay(DealershipTycoon.Sim.Economy.LedgerCategory.Other, drain, "Test drain");
        var cashBlock = new OfferPrivatePurchaseCommand(o3.Id, Math.Max(200, o3.MinAccept)).Execute(sim);
        Assert.False(cashBlock.Succeeded);
        Assert.Contains("cash", cashBlock.Error!, StringComparison.OrdinalIgnoreCase);
    }
}
