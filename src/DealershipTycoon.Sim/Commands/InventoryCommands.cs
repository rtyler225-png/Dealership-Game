using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Commands;

/// <summary>
/// An absentee bid: leave a top bid with the auctioneer instead of bidding live. If <see cref="MaxBid"/> beats every
/// other dealer's limit, the car is bought for one step over the highest of them (never more than the max),
/// financed on the floorplan; the buyer fee is paid in cash. Otherwise the lot goes to that dealer. Live bidding
/// can do better: rivals can miss the hammer or fold to a jump bid.
/// </summary>
public sealed record PlaceBidCommand(int LotId, long MaxBid) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var lot = sim.FindLot(LotId);
        if (lot is null || lot.Status != LotStatus.Open)
        {
            return CommandResult.Fail("That lot isn't up for bidding anymore.");
        }

        if (!sim.IsAuctionHouseUnlocked(lot.House))
        {
            return CommandResult.Fail($"The {AuctionHouses.Profile(lot.House).Name.ToLowerInvariant()} isn't unlocked yet.");
        }

        if (sim.LiveAuction is { Finished: false } live && live.LotId == lot.Id)
        {
            return CommandResult.Fail("That car is on the block right now.");
        }

        if (MaxBid < 1 || MaxBid > 1_000_000_000)
        {
            return CommandResult.Fail("Bids must be between $1 and $1,000,000,000.");
        }

        if (sim.GameOverBlock() is { } gameOver)
        {
            return gameOver;
        }

        if (sim.State.Rules.Bankrupt)
        {
            return CommandResult.Fail("The bank has stopped lending you money for cars.");
        }

        if (sim.ParkingRoom == 0)
        {
            return CommandResult.Fail(Simulation.NoParkingRoom);
        }

        // Ties go to the rival, who bid first.
        var top = lot.Rivals.MaxBy(r => r.MaxBid);
        bool wins = MaxBid > lot.RivalTopBid;
        long price = Math.Max(lot.OpeningBid, Math.Min(MaxBid, lot.RivalTopBid + AuctionHouse.Step(lot.RivalTopBid)));

        if (wins)
        {
            if (price > MaxBid) return CommandResult.Fail($"Bidding opens at ${lot.OpeningBid:N0}.");
            if (sim.AuctionPurchaseBlock(price, lot.House) is { } reason) return CommandResult.Fail(reason);
        }

        if (!wins)
        {
            lot.Status = LotStatus.Lost;
            lot.SoldFor = Math.Min(lot.RivalTopBid, Math.Max(lot.OpeningBid, MaxBid + AuctionHouse.Step(MaxBid)));
            lot.SoldTo = top?.Name;
            sim.RecordRivalBuy(lot.SoldTo, sim.State.AuctionCars[lot.CarId], lot.SoldFor, beatPlayer: true);
            sim.Publish(new AuctionLost(sim.Clock.Tick, lot.Id, lot.SoldFor));
            return CommandResult.Ok;
        }

        lot.Status = LotStatus.Won;
        lot.SoldFor = price;
        sim.CompleteAuctionPurchase(lot, sim.State.AuctionCars[lot.CarId], price);
        return CommandResult.Ok;
    }
}

public sealed record SetStickerPriceCommand(int CarId, long Price) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindCar(CarId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (car.IsServiceVehicle)
        {
            return CommandResult.Fail("Service vehicles are not for sale.");
        }

        if (car.Status == CarStatus.Consigned)
        {
            return CommandResult.Fail("It's away at the auction.");
        }

        if (Price < 1 || Price > 1_000_000_000)
        {
            return CommandResult.Fail("Prices must be between $1 and $1,000,000,000.");
        }

        sim.SetSticker(car, Price);
        sim.CompleteGoal(Systems.Goals.CheckStock);
        return CommandResult.Ok;
    }
}

/// <summary>Prices every car in stock at guide value plus <see cref="Markup"/> (0.1 = 10% over guide).</summary>
public sealed record PriceAllAtGuideCommand(double Markup) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!double.IsFinite(Markup) || Markup < -0.99 || Markup > 100.0)
        {
            return CommandResult.Fail("Pick a markup between -99% and +10,000%.");
        }

        foreach (var car in sim.State.Cars.Values.Where(c => !c.IsServiceVehicle && c.Status != CarStatus.Consigned))
        {
            sim.SetSticker(car, MarketGuide.StickerFor(sim.Guide.Retail(car), Markup));
        }

        sim.CompleteGoal(Systems.Goals.CheckStock);
        return CommandResult.Ok;
    }
}

/// <summary>Moves a car to another stall. A porter drives it if the store has one; otherwise it happens at once.</summary>
public sealed record MoveCarCommand(int CarId, int StallId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var car = sim.FindCar(CarId);
        if (ParkingBlock(car) is { } reason) return CommandResult.Fail(reason);

        if (sim.World.FindStall(StallId) is not { } stall)
        {
            return CommandResult.Fail("There's no parking space there.");
        }

        if (stall.Id == car!.StallId)
        {
            return CommandResult.Ok;
        }

        if (!stall.IsFree)
        {
            return CommandResult.Fail("That space is taken.");
        }

        // Moving a car into a For sale space is the player offering it again (service vehicles stay off sale).
        if (!car.IsServiceVehicle && stall.Role == Grid.StallRole.Display)
        {
            car.HeldOffSale = car.HeldForStandard = false;
        }
        else if (!car.IsServiceVehicle && !sim.IsAwaitingRepair(car) && stall.Role == Grid.StallRole.OffSale)
        {
            car.HeldOffSale = true;
            car.HeldForStandard = false;
        }

        sim.RequestCarMove(car, stall);
        return CommandResult.Ok;
    }

    internal static string? ParkingBlock(Car? car) => car?.Status switch
    {
        null => "That car isn't in stock.",
        CarStatus.OnStall or CarStatus.AwaitingStall => null,
        CarStatus.OnTestDrive => "That car is out on a test drive.",
        CarStatus.InRecon => "That car is in recon.",
        CarStatus.Sublet or CarStatus.Consigned => "That car is off the lot right now.",
        _ => "That car is already on the move.",
    };
}

/// <summary>Sells a car to a wholesaler on the spot: fast cash, usually at a loss.</summary>
public sealed record WholesaleCarCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindCar(CarId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (car.Status is CarStatus.OnTestDrive or CarStatus.Moving)
        {
            return CommandResult.Fail("Wait until the car is parked.");
        }

        if (car.Status is CarStatus.Sublet or CarStatus.Consigned)
        {
            return CommandResult.Fail("The car is off the lot right now.");
        }

        sim.WholesaleNow(car);
        return CommandResult.Ok;
    }
}

/// <summary>A shop confirmation applies only while the same financial terms and approval hold remain.</summary>
public sealed record SellPendingRepairCommand(int CarId, long Offer, long Payoff, long Invested) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindCar(CarId) is not { ActiveReconPlan.AwaitingApproval: true } car || !sim.CanSkipRepairs(car))
            return CommandResult.Fail("This car is no longer waiting for repair approval.");
        if (car.FloorplanOwed != Payoff || car.TotalInvested != Invested || sim.Guide.Wholesale(car) != Offer)
            return CommandResult.Fail("The offer or costs changed. Check the updated dealer sale before confirming.");
        return new WholesaleCarCommand(CarId).Execute(sim);
    }
}

/// <summary>Jump-starts a car whose battery went flat while sitting on the lot.</summary>
public sealed record JumpStartCarCommand(int CarId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => sim.JumpStartCar(CarId);
}
