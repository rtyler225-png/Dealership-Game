using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim;

public sealed partial class Simulation
{
    internal void RecordRivalBuy(string? name, Car car, long price, bool beatPlayer = false, bool fromPlayer = false)
    {
        var dealer = State.RivalDealers.FirstOrDefault(d => d.Name == name);
        if (dealer is null) return;
        State.MutableRivalRecords[dealer.Id].Buy(new RivalPurchase(Today, car.ModelId, Describe(car), price, fromPlayer), beatPlayer);
        State.MutableWorldHistory.Add(new Catalog.WorldHistoryEntry(Today, Clock.Tick, "Rival dealers",
            $"{dealer.Name} bought {Describe(car)}", $"Paid ${price:N0}." + (fromPlayer ? " Bought from your dealership." : " Bought at auction."),
            car.ModelId, State.Catalog.FindModel(car.ModelId)?.ManufacturerId ?? "", dealer.Id));
    }

    internal void RecordPlayerAuctionWin(AuctionLot lot)
    {
        foreach (var rival in lot.Rivals)
        {
            var dealer = State.RivalDealers.FirstOrDefault(d => d.Name == rival.Name);
            if (dealer is not null) State.MutableRivalRecords[dealer.Id].TimesYouBeatThem++;
        }
    }

    internal void SettleUnplayedLots()
    {
        // Bookkeeping only; no bids, purchases by the player, or random draws.
        foreach (var lot in State.Auction.Lots.Where(l => l.Status == LotStatus.Open))
        {
            var rivals = lot.Rivals.OrderByDescending(r => r.MaxBid).ToList();
            if (rivals.Count == 0 || rivals[0].MaxBid < lot.OpeningBid) continue;
            long runner = rivals.Count > 1 ? rivals[1].MaxBid : 0;
            long price = Math.Min(rivals[0].MaxBid, Math.Max(lot.OpeningBid, runner + AuctionHouse.Step(runner)));
            RecordRivalBuy(rivals[0].Name, State.AuctionCars[lot.CarId], price);
            lot.Status = LotStatus.Lost;
            lot.SoldTo = rivals[0].Name;
            lot.SoldFor = price;
        }
    }
}
