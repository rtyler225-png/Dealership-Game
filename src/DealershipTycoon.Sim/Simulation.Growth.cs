using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim;

/// <summary>
/// What grows with the store: a bigger lot brings a longer auction list, and a bigger lot and more cars sold bring
/// more people applying for work and more shoppers. The numbers are in balance.json.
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

    /// <summary>Parking spaces of every kind: the most cars the store can hold.</summary>
    public int ParkingSpaces => World.Floors.Sum(f => f.Stalls.Count);

    public const string NoParkingRoom = "You have no parking space left for another car. Build more spaces or sell one first.";

    /// <summary>
    /// Spaces no car of the store's has a claim on, so how many more it may bid for. Cars in the shop or at a
    /// specialist are coming back and still count; cars sent to the auction don't.
    /// </summary>
    public int ParkingRoom => Math.Max(0, ParkingSpaces - Cars.Values.Count(c => c.Status != Inventory.CarStatus.Consigned));

    /// <summary>
    /// Cars on the weekly auction list: more than the store can park, so it has to choose. A small store still gets
    /// the shortest list.
    /// </summary>
    public int AuctionLotsPerWeek
    {
        get
        {
            var balance = Content.Balance.Auction;
            int forSize = (int)Math.Ceiling(ParkingSpaces * balance.LotsPerSpace);
            return Math.Max(balance.LotsPerWeek, Math.Min(balance.MaxLotsPerWeek, forSize));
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
