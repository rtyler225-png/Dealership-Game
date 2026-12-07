using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Phase 4 auctions: price-banded fees, selling the store's cars with a reserve, and arbitration.</summary>
public class AuctionSellingTests
{
    [Fact]
    public void Fees_follow_the_price_bands()
    {
        var sim = TestContent.NewGame();
        Assert.True(sim.BuyerFeeFor(800) < sim.BuyerFeeFor(2500));
        Assert.True(sim.BuyerFeeFor(2500) < sim.BuyerFeeFor(9000));
        Assert.True(sim.SellerFeeFor(800) < sim.SellerFeeFor(9000));
    }

    [Fact]
    public void A_consigned_car_leaves_the_lot_and_sells_at_the_next_sale_on_auction_day()
    {
        var sim = CustomerTests.StockedLot(cars: 2, markup: 0.05, seed: 71);
        var car = sim.Cars.Values.OrderBy(c => c.Id).First();
        int stallId = car.StallId;
        long cash = sim.Ledger.Cash;

        var events = InventoryTests.Run(sim, new ConsignCarCommand(car.Id, 0));
        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Equal(CarStatus.Consigned, car.Status);
        Assert.Equal(0, car.StallId);
        Assert.Equal(0, sim.World.FindStall(stallId)!.CarId);

        // Can't wholesale it or consign it twice while it's at the auction.
        Assert.NotEmpty(InventoryTests.Run(sim, new WholesaleCarCommand(car.Id)).OfType<CommandRejected>());
        Assert.NotEmpty(InventoryTests.Run(sim, new ConsignCarCommand(car.Id, 0)).OfType<CommandRejected>());

        var all = new List<SimEvent>();
        int saleDay = sim.NextAuctionDay();
        while (sim.Today <= saleDay)
        {
            sim.Tick();
            sim.DrainEvents(all);
        }

        var sold = Assert.Single(all.OfType<CarSoldAtAuction>());
        Assert.Equal(car.Id, sold.CarId);
        Assert.Null(sim.FindCar(car.Id));
        Assert.Equal(sim.SellerFeeFor(sold.Hammer), sold.SellerFee);
        Assert.Contains(sim.Ledger.Disposals, d => d.Kind == DisposalKind.Auction && d.Price == sold.Hammer - sold.SellerFee);
        Assert.True(sim.Ledger.Cash > cash - 10_000); // proceeds came in (sanity, wages also ran)
    }

    [Fact]
    public void A_reserve_above_the_room_is_a_no_sale_and_the_car_comes_back()
    {
        var sim = CustomerTests.StockedLot(cars: 2, markup: 0.05, seed: 73);
        var car = sim.Cars.Values.OrderBy(c => c.Id).First();
        long reserve = sim.Guide.TrueRetail(car) * 5;

        InventoryTests.Run(sim, new ConsignCarCommand(car.Id, reserve));
        sim.Commands.Enqueue(new WithdrawConsignmentCommand(car.Id));
        sim.ProcessCommands();
        Assert.NotEqual(CarStatus.Consigned, car.Status);

        InventoryTests.Run(sim, new ConsignCarCommand(car.Id, reserve));
        long cash = sim.Ledger.Cash;
        sim.RunConsignmentSales();
        var events = new List<SimEvent>();
        sim.DrainEvents(events);

        var noSale = Assert.Single(events.OfType<CarNoSaleAtAuction>());
        Assert.Equal(reserve, noSale.Reserve);
        Assert.True(noSale.TopBid < reserve);
        Assert.Equal(sim.Content.Balance.Auction.NoSaleFee, noSale.Fee);
        Assert.True(sim.State.Rules.Sandbox || sim.Ledger.Cash == cash - noSale.Fee);
        Assert.NotNull(sim.FindCar(car.Id));
        Assert.Equal(0, car.AuctionReserve);
        Assert.NotEqual(CarStatus.Consigned, car.Status);
    }

    [Fact]
    public void An_unannounced_serious_problem_can_be_arbitrated_for_a_refund_but_an_announced_one_cannot()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 4);
        var lot = sim.State.Auction.Lots[0];
        var events = InventoryTests.Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid + 2000));
        var won = Assert.Single(events.OfType<AuctionWon>());
        var car = sim.FindCar(won.CarId)!;
        Assert.Equal(sim.Today + sim.Content.Balance.Auction.ArbitrationDays, car.ArbitrationUntilDay);

        // Nothing serious known yet: no claim.
        car.MutableDefects.RemoveAll(d => d.DefectId == "slipping_transmission");
        car.MutableAnnouncedAtSale.Remove("slipping_transmission");
        Assert.Null(sim.ArbitrableDefect(car));
        Assert.NotEmpty(InventoryTests.Run(sim, new FileArbitrationCommand(car.Id)).OfType<CommandRejected>());

        // An announced serious problem isn't grounds for arbitration.
        car.MutableDefects.Add(new CarDefect("slipping_transmission", known: true));
        car.MutableAnnouncedAtSale.Add("slipping_transmission");
        Assert.Null(sim.ArbitrableDefect(car));

        // The same problem, unannounced and now found, is.
        car.MutableAnnouncedAtSale.Remove("slipping_transmission");
        Assert.Equal("slipping_transmission", sim.ArbitrableDefect(car));

        long buyerFee = sim.BuyerFeeFor(won.Price);
        Assert.Equal(buyerFee, car.AuctionBuyerFee);
        sim = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(buyerFee, sim.FindCar(car.Id)!.AuctionBuyerFee);
        long floorplanBefore = sim.Ledger.FloorplanBalance;
        long cash = sim.Ledger.Cash;
        events = InventoryTests.Run(sim, new FileArbitrationCommand(car.Id));
        var returned = Assert.Single(events.OfType<CarReturnedByArbitration>());
        Assert.Equal(won.Price, returned.Refund);
        Assert.Null(sim.FindCar(car.Id));
        Assert.Equal(floorplanBefore - won.Price, sim.Ledger.FloorplanBalance);
        Assert.Equal(cash - sim.Content.Balance.Auction.ArbitrationFee, sim.Ledger.Cash);
        Assert.Equal(buyerFee + sim.Content.Balance.Auction.ArbitrationFee, returned.Lost);
        Assert.Equal(-returned.Lost, Assert.Single(sim.Ledger.Disposals, d => d.Kind == DisposalKind.Returned).Profit);
    }

    [Fact]
    public void The_arbitration_window_closes()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 4);
        var lot = sim.State.Auction.Lots[0];
        var won = Assert.Single(InventoryTests.Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid + 2000)).OfType<AuctionWon>());
        var car = sim.FindCar(won.CarId)!;
        car.MutableDefects.RemoveAll(d => d.DefectId == "rough_engine");
        car.MutableAnnouncedAtSale.Remove("rough_engine");
        car.MutableDefects.Add(new CarDefect("rough_engine", known: true));
        Assert.NotNull(sim.ArbitrableDefect(car));

        for (int i = 0; i < SimTime.TicksPerDay * (sim.Content.Balance.Auction.ArbitrationDays + 1); i++)
        {
            sim.Tick();
        }

        if (sim.FindCar(car.Id) is { } still)
        {
            Assert.Null(sim.ArbitrableDefect(still));
        }
    }

    [Fact]
    public void Consignment_and_arbitration_state_survive_save_and_load()
    {
        var sim = CustomerTests.StockedLot(cars: 2, markup: 0.05, seed: 79);
        var cars = sim.Cars.Values.OrderBy(c => c.Id).ToList();
        InventoryTests.Run(sim, new ConsignCarCommand(cars[0].Id, 1234));
        cars[1].ArbitrationUntilDay = sim.Today + 2;
        cars[1].MutableAnnouncedAtSale.Add("rust");

        var restored = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        var c0 = restored.FindCar(cars[0].Id)!;
        Assert.Equal(CarStatus.Consigned, c0.Status);
        Assert.Equal(1234, c0.AuctionReserve);
        var c1 = restored.FindCar(cars[1].Id)!;
        Assert.Equal(sim.Today + 2, c1.ArbitrationUntilDay);
        Assert.Contains("rust", c1.AnnouncedAtSale);
    }
}
