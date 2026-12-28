using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim;

// The store's side of the auction beyond bidding: price-banded fees, selling its own cars at the next sale with a
// reserve, and arbitration (returning a car whose serious problem the auction didn't announce).
public sealed partial class Simulation
{
    /// <summary>The buyer's fee at <paramref name="hammer"/>, from the price-band table (flat fee if none), scaled for the house.</summary>
    public long BuyerFeeFor(long hammer, AuctionHouseKind house = AuctionHouseKind.Local)
    {
        long baseFee = FeeFor(Content.Balance.Auction.BuyerFeeBands, hammer, Content.Balance.Auction.BuyerFee);
        if (house == AuctionHouseKind.Local) return baseFee;
        return Math.Max(25, MarketGuide.RoundTo(baseFee * AuctionHouses.Profile(house).BuyerFeeMultiplier, 5));
    }

    /// <summary>The seller's fee at <paramref name="hammer"/> when the store sells a car at auction.</summary>
    public long SellerFeeFor(long hammer) => FeeFor(Content.Balance.Auction.SellerFeeBands, hammer, Content.Balance.Auction.BuyerFee);

    private static long FeeFor(IReadOnlyList<FeeBandDef> bands, long hammer, long fallback)
    {
        foreach (var band in bands)
        {
            if (hammer <= band.UpTo)
            {
                return band.Fee;
            }
        }

        return bands.Count > 0 ? bands[^1].Fee : fallback;
    }

    /// <summary>Takes a won lot onto the books: buyer's fee in cash, hammer price on the floorplan, arbitration window open if the house allows it.</summary>
    internal void CompleteAuctionPurchase(AuctionLot lot, Car car, long price)
    {
        RecordPlayerAuctionWin(lot);
        State.MutableAuctionCars.Remove(car.Id);
        car.AuctionBuyerFee = BuyerFeeFor(price, lot.House);
        Pay(LedgerCategory.AuctionFees, car.AuctionBuyerFee, $"Auction fee: {Describe(car)}");
        AcquireCar(car, price, "auction");
        car.ArbitrationUntilDay = AuctionHouses.Profile(lot.House).AllowsArbitration
            ? Today + Content.Balance.Auction.ArbitrationDays
            : 0;
        Publish(new AuctionWon(Clock.Tick, lot.Id, car.Id, price));
    }

    /// <summary>The next sale day on or after tomorrow (the sale the car would run in if consigned today).</summary>
    public int NextAuctionDay()
    {
        for (int day = Today + 1; day <= Today + 60; day++)
        {
            if (Calendar.IsAuctionDay(day))
            {
                return day;
            }
        }

        return Today + 1;
    }

    internal CommandResult ConsignCar(int carId, long reserve)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (car.IsServiceVehicle)
        {
            return CommandResult.Fail("Service vehicles cannot be consigned to the customer car auction. Wholesale it directly if replacing it.");
        }

        if (car.Status is not (CarStatus.OnStall or CarStatus.AwaitingStall))
        {
            return CommandResult.Fail("The car has to be parked on the lot to go to auction.");
        }

        if (reserve < 0)
        {
            return CommandResult.Fail("The minimum price can't be negative.");
        }

        ReleaseCarFromWork(car);
        if (car.StallId != 0 && World.FindStall(car.StallId) is { } stall)
        {
            if (stall.CarId == car.Id)
            {
                stall.CarId = 0;
            }

            car.StallId = 0;
        }

        car.AuctionReserve = reserve;
        car.Status = CarStatus.Consigned;
        Publish(new CarConsigned(Clock.Tick, car.Id, reserve, NextAuctionDay()));
        return CommandResult.Ok;
    }

    internal CommandResult WithdrawConsignment(int carId)
    {
        if (FindCar(carId) is not { Status: CarStatus.Consigned } car)
        {
            return CommandResult.Fail("That car isn't waiting at the auction.");
        }

        ReturnFromAuction(car);
        return CommandResult.Ok;
    }

    private void ReturnFromAuction(Car car)
    {
        car.AuctionReserve = 0;
        car.Status = CarStatus.AwaitingStall;
        if (FreeStallFor(car) is { } stall)
        {
            ParkCar(car, stall);
        }
        else
        {
            Publish(new CarNeedsStall(Clock.Tick, car.Id));
        }
    }

    /// <summary>What the room would pay for <paramref name="car"/> if the store sent it in, and who'd take it.</summary>
    internal (long Hammer, string Buyer) DrawConsignmentSale(Car car, Core.SimRandom rng)
    {
        long announced = Guide.AuctionWholesale(car);
        double demand = 1 + Content.Balance.Auction.ConsignmentPremium;
        var ordered = AuctionSystem.MakeRivals(this, car, announced, rng)
            .Select(rival => rival with { MaxBid = MarketGuide.RoundTo((long)(rival.MaxBid * demand), 25) })
            .OrderByDescending(r => r.MaxBid)
            .ToList();
        long opening = MarketGuide.RoundTo(announced * Content.Balance.Auction.OpeningShare, 25);
        long hammer = ordered.Count switch
        {
            0 => 0,
            1 => Math.Min(ordered[0].MaxBid, opening),
            _ => Math.Min(ordered[0].MaxBid, Math.Max(opening, ordered[1].MaxBid + AuctionHouse.Step(ordered[1].MaxBid))),
        };
        return (MarketGuide.RoundTo(hammer, 25), ordered.Count == 0 ? string.Empty : ordered[0].Name);
    }

    /// <summary>
    /// Runs the store's consigned cars through today's sale. The same kind of rival dealers bid on them as on the
    /// auction's own lots, each half-seeing the hidden problems, so the hammer is what the market really pays.
    /// The store's known problems are announced; the car sells to the top rival at one step over the runner-up.
    /// </summary>
    internal void RunConsignmentSales()
    {
        var rng = State.Random;
        foreach (var car in State.Cars.Values.Where(c => c.Status == CarStatus.Consigned).OrderBy(c => c.Id).ToList())
        {
            var (hammer, buyer) = DrawConsignmentSale(car, rng);
            string description = Describe(car);

            if (hammer <= 0 || hammer < car.AuctionReserve)
            {
                long fee = Content.Balance.Auction.NoSaleFee;
                long reserve = car.AuctionReserve;
                Pay(LedgerCategory.AuctionFees, fee, $"Auction no-sale fee: {description}");
                ReturnFromAuction(car);
                Publish(new CarNoSaleAtAuction(Clock.Tick, car.Id, description, hammer, reserve, fee));
                continue;
            }

            long sellerFee = SellerFeeFor(hammer);
            long net = hammer - sellerFee;
            long profit = net - car.TotalInvested;
            RecordRivalBuy(buyer, car, hammer, fromPlayer: true);
            car.AuctionReserve = 0;

            // The auction pays the store the hammer price less its seller's fee; the disposal records that net.
            RemoveCar(car, net, LedgerCategory.Wholesale, $"Sold at auction to {buyer} for ${hammer:N0} less ${sellerFee:N0} fee: {description}", DisposalKind.Auction);
            Publish(new CarSoldAtAuction(Clock.Tick, car.Id, description, hammer, sellerFee, profit, buyer));
        }
    }

    /// <summary>
    /// The serious problem that makes this car arbitrable right now, or null: bought at auction within the window,
    /// a problem on the arbitrable list that the store now knows about and the auction didn't announce.
    /// </summary>
    public string? ArbitrableDefect(Car car)
    {
        if (car.ArbitrationUntilDay <= 0 || Today > car.ArbitrationUntilDay)
        {
            return null;
        }

        if (car.Status is not (CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon))
        {
            return null;
        }

        var list = Content.Balance.Auction.ArbitrableDefects;
        return car.KnownDefects
            .Select(d => d.DefectId)
            .Where(id => list.Contains(id, StringComparer.Ordinal) && !car.AnnouncedAtSale.Contains(id, StringComparer.Ordinal))
            .OrderBy(id => id, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>
    /// Sends the car back to the auction: the hammer price is refunded (paying off its floorplan), the arbitration
    /// fee, buyer's fee, interest and any recon spent are lost.
    /// </summary>
    internal CommandResult FileArbitration(int carId)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (ArbitrableDefect(car) is not { } defectId)
        {
            return CommandResult.Fail(car.ArbitrationUntilDay > 0 && Today > car.ArbitrationUntilDay
                ? "The arbitration window has closed."
                : "Nothing serious that the auction failed to announce is known on this car.");
        }

        long fee = Content.Balance.Auction.ArbitrationFee;
        if (!CanAfford(fee))
        {
            return CommandResult.Fail($"Filing a claim costs ${fee:N0}.");
        }

        ReleaseCarFromWork(car);
        string description = Describe(car);
        long refund = car.PurchaseCost;
        long lost = car.TotalInvested - refund + fee;
        Pay(LedgerCategory.AuctionFees, fee, $"Return fee: {description}");
        car.ArbitrationUntilDay = 0;
        RemoveCar(car, refund, LedgerCategory.CarPurchases, $"Arbitration refund: {description}", DisposalKind.Returned,
            disposalPrice: refund - fee);
        string defectName = Content.Defects.TryGet(defectId, out var def) ? def.Name : defectId;
        Publish(new CarReturnedByArbitration(Clock.Tick, car.Id, description, defectName, refund, lost));
        return CommandResult.Ok;
    }
}
