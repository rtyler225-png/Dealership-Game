using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Economy;

namespace DealershipTycoon.Sim.Tests;

public class GrowthTests
{
    [Fact]
    public void A_new_small_store_gets_the_short_lists()
    {
        var sim = TestContent.NewGame();

        Assert.Equal(12, sim.State.Auction.Lots.Count);
        Assert.Equal(9, sim.State.Candidates.Count);
        Assert.Equal(1.0, sim.WordOfMouth);
        Assert.Equal(sim.Content.Balance.Customers.MaxOnLot, sim.MaxShoppers);
    }

    [Fact]
    public void A_big_store_starts_with_more_auction_cars_applicants_and_room_for_shoppers()
    {
        var small = PlayableScenarios.Create(TestContent.Database, "route9_early", 3);
        var big = PlayableScenarios.Create(TestContent.Database, "regional_late", 3);

        Assert.True(big.SaleSpaces > small.SaleSpaces);
        Assert.Equal(big.AuctionLotsPerWeek, big.State.Auction.Lots.Count(l => l.House == Inventory.AuctionHouseKind.Local));
        Assert.Equal(big.ApplicantsPerWeek, big.State.Candidates.Count);
        Assert.True(big.State.Auction.Lots.Count >= 50, $"{big.State.Auction.Lots.Count} auction cars");
        Assert.True(big.State.Candidates.Count >= 18, $"{big.State.Candidates.Count} applicants");
        Assert.True(big.MaxShoppers > small.MaxShoppers);
        foreach (string role in new[] { "salesperson", "porter", "recon_tech" })
        {
            Assert.True(big.State.Candidates.Count(c => c.Role == role) >= 3, role);
        }
    }

    [Theory]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void The_auction_lists_a_quarter_more_cars_than_the_lot_has_parking_spaces(string scenario)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, 3);

        var localCount = sim.State.Auction.Lots.Count(l => l.House == Inventory.AuctionHouseKind.Local);
        Assert.Equal((int)Math.Ceiling(sim.ParkingSpaces * 1.25), localCount);
        foreach (var kind in Inventory.AuctionHouses.All)
        {
            Assert.True(sim.IsAuctionHouseUnlocked(kind), $"{scenario} should unlock {kind}");
            Assert.Equal(sim.AuctionLotsFor(kind), sim.State.Auction.Lots.Count(l => l.House == kind));
        }
    }

    [Fact]
    public void Selling_cars_brings_more_applicants_and_shoppers_over_time()
    {
        var sim = TestContent.NewGame();
        int lots = sim.AuctionLotsPerWeek, applicants = sim.ApplicantsPerWeek;

        for (int i = 0; i < 400; i++)
        {
            sim.Ledger.MutableDisposals.Add(new CarDisposal(0, DisposalKind.Retail, "1980 Test Car", 1000, 800, 5));
        }

        sim.Ledger.MutableDisposals.Add(new CarDisposal(0, DisposalKind.Wholesale, "1980 Test Car", 1000, 800, 5));

        Assert.Equal(400, sim.CarsRetailed);
        Assert.Equal(lots, sim.AuctionLotsPerWeek); // the auction follows the lot, not the sales
        Assert.True(sim.ApplicantsPerWeek > applicants);
        Assert.Equal(1 + sim.Content.Balance.Customers.WordOfMouthBonus, sim.WordOfMouth);
    }
}
