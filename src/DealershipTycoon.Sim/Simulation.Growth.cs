using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim;

/// <summary>
/// What grows with the store: a bigger lot and more cars sold bring a longer auction list, more people applying
/// for work and more shoppers. The numbers are in balance.json.
/// </summary>
public sealed partial class Simulation
{
    private int _countedDisposals;
    private int _carsRetailed;

    /// <summary>Parking spaces marked For sale: how big a store this is.</summary>
    public int SaleSpaces => World.Floors.Sum(f => f.Stalls.Count(s => s.Role == StallRole.Display));

    /// <summary>Cars sold to customers since the career began: how well known the store is.</summary>
    public int CarsRetailed
    {
        get
        {
            var disposals = Ledger.Disposals;
            if (disposals.Count < _countedDisposals)
            {
                _countedDisposals = _carsRetailed = 0;
            }

            for (; _countedDisposals < disposals.Count; _countedDisposals++)
            {
                if (disposals[_countedDisposals].Kind == DisposalKind.Retail) _carsRetailed++;
            }

            return _carsRetailed;
        }
    }

    /// <summary>Cars on the weekly auction list.</summary>
    public int AuctionLotsPerWeek
    {
        get
        {
            var balance = Content.Balance.Auction;
            int forSize = (int)(Math.Max(0, SaleSpaces - balance.SpacesBeforeMoreLots) * balance.LotsPerExtraSpace);
            int forName = Math.Min(balance.MaxExtraLotsFromSales, CarsRetailed / balance.SalesPerExtraLot);
            return Math.Max(balance.LotsPerWeek, Math.Min(balance.MaxLotsPerWeek, balance.LotsPerWeek + forSize + forName));
        }
    }

    /// <summary>People on the weekly hiring list.</summary>
    public int ApplicantsPerWeek
    {
        get
        {
            var balance = Content.Balance.Staff;
            int extra = SaleSpaces / balance.SpacesPerExtraCandidate + CarsRetailed / balance.SalesPerExtraCandidate;
            return Math.Max(balance.CandidatesPerWeek, Math.Min(balance.MaxCandidatesPerWeek, balance.CandidatesPerWeek + extra));
        }
    }

    /// <summary>How much word of mouth has added to walk-in traffic: 1 for a new store.</summary>
    public double WordOfMouth => 1 + Content.Balance.Customers.WordOfMouthBonus
        * Math.Min(1.0, CarsRetailed / (double)Content.Balance.Customers.SalesForFullWordOfMouth);

    /// <summary>Most shoppers the store holds at once; bigger lots hold more.</summary>
    public int MaxShoppers
    {
        get
        {
            var balance = Content.Balance.Customers;
            return Math.Max(balance.MaxOnLot, Math.Min(balance.MaxOnLargeLot, SaleSpaces));
        }
    }
}
