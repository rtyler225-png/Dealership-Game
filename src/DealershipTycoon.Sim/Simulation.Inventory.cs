using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim;

// Inventory operations shared by commands and systems: getting cars, parking them, letting them go.
public sealed partial class Simulation
{
    public MarketGuide Guide { get; }

    public IReadOnlyDictionary<int, Car> Cars => State.Cars;

    public int Today => Clock.DayIndex;

    public Car? FindCar(int carId) => State.Cars.GetValueOrDefault(carId);

    /// <summary>Prefer a sale that covers the cash gap with the best profit. Otherwise find the most cash.</summary>
    public CashRecoverySale? FindCashRecoverySale(CashOutlook outlook)
    {
        if (State.Rules.Sandbox || State.Rules.Bankrupt || outlook.CashAfterBills >= 0) return null;
        long shortfall = -outlook.CashAfterBills;
        return Cars.Values
            .Where(car => !car.IsServiceVehicle
                && (car.Status is CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon)
                && !IsBeingBought(car.Id))
            .Select(car =>
            {
                long dealerPrice = Guide.Wholesale(car);
                return new CashRecoverySale(car.Id, dealerPrice - car.FloorplanOwed, dealerPrice - car.TotalInvested);
            })
            .Where(sale => sale.CashAfterPayoff > 0)
            .OrderByDescending(sale => sale.CashAfterPayoff >= shortfall)
            .ThenByDescending(sale => sale.CashAfterPayoff >= shortfall ? sale.Profit : sale.CashAfterPayoff)
            .ThenBy(sale => sale.CarId)
            .Select(sale => (CashRecoverySale?)sale)
            .FirstOrDefault();
    }

    /// <summary>Looks up a car across store stock, weekly auction listings, active trade-in negotiations, and walk-in private sellers.</summary>
    public Car? FindAnyCar(int carId) =>
        State.Cars.GetValueOrDefault(carId)
        ?? State.AuctionCars.GetValueOrDefault(carId)
        ?? _tradeInCars.GetValueOrDefault(carId)
        ?? _privateSellerCars.GetValueOrDefault(carId);

    public string Describe(Car car)
    {
        if (State.Catalog.FindModel(car.ModelId) is { } procModel)
        {
            string maker = State.Catalog.FindManufacturer(procModel.ManufacturerId)?.Name ?? procModel.ManufacturerId;
            string trim = State.Catalog.FindSpec(car.ModelYearSpecId)?.TrimName is { Length: > 0 } badge ? " " + badge : string.Empty;
            return $"{car.Year} {maker} {procModel.Name}{trim}";
        }

        var model = Content.CarModels.Get(car.ModelId);
        string brand = Content.Brands.TryGet(model.BrandId, out var b) ? b.Name : model.BrandId;
        return $"{car.Year} {brand} {model.Name}";
    }

    public (string Name, string BodyType, double LengthM, double WidthM, double Popularity) GetModelInfo(string modelId)
    {
        if (State.Catalog.FindModel(modelId) is { } procModel)
        {
            return (procModel.Name, procModel.BodyType, procModel.LengthM, procModel.WidthM, procModel.Popularity);
        }

        var model = Content.CarModels.Get(modelId);
        return (model.Name, model.BodyType, model.LengthM, model.WidthM, model.Popularity);
    }

    /// <summary>Every asking price goes through here, so the car remembers what it was worth at the time.</summary>
    internal void SetSticker(Car car, long price)
    {
        car.StickerPrice = price;
        car.PricedAtValue = Guide.BuyerValue(car);
    }

    /// <summary>
    /// A repair is done: raise the sticker to keep the markup (or markdown) it was set with, applied to what buyers
    /// think the car is worth now. The price never comes down on its own. Returns the old and new price.
    /// </summary>
    internal (long Old, long New) FollowRepairWithPrice(Car car)
    {
        long old = car.StickerPrice;
        if (car.PricedAtValue <= 0 || car.IsFactoryNew)
        {
            return (old, old);
        }

        long value = Guide.BuyerValue(car);
        long target = MarketGuide.StickerFor((long)Math.Round(old * (double)value / car.PricedAtValue), 0);
        if (value > car.PricedAtValue && target > old)
        {
            SetSticker(car, target);
        }

        return (old, car.StickerPrice);
    }

    /// <summary>The lot a scenario hands the player is on sale as it stands.</summary>
    internal const string StartingStock = "starting inventory";

    /// <summary>The markup over retail guide used when pricing newly acquired stock.</summary>
    public double EffectiveDefaultMarkup => State.Rules.DefaultMarkup ?? Content.Balance.Inventory.DefaultMarkup;

    public decimal StaffDiscountRate => State.Rules.StaffDiscountPercent is int percent
        ? percent / 100m : (decimal)Content.Balance.Staff.MaxDiscount;

    /// <summary>Lowest staff-negotiated sticker deal before trade allowance. Owner pricing overrides the gross floor.</summary>
    public long StaffPriceFloor(Car car)
    {
        // Round the discount down to whole dollars so a fractional dollar never exceeds the cap.
        long discounted = car.StickerPrice - (long)(car.StickerPrice * StaffDiscountRate);
        long costFloor = car.TotalInvested + State.Rules.Markdowns.StaffMargin(car, Today);
        return Math.Min(car.StickerPrice, Math.Max(costFloor, discounted));
    }

    /// <summary>Takes ownership of a car bought for <paramref name="cost"/>, financed on the floorplan, and parks it.</summary>
    internal void AcquireCar(Car car, long cost, string how, long cashFees = 0)
    {
        car.PurchaseCost = cost + cashFees;
        car.BookValueAtPurchase = Guide.Retail(car);
        car.FloorplanOwed = cost;
        car.AcquiredDay = Today;
        SetSticker(car, MarketGuide.StickerFor(Guide.Retail(car), EffectiveDefaultMarkup));
        car.Status = CarStatus.AwaitingStall;
        car.BuyersGuide = State.Rules.DefaultBuyersGuide;
        Systems.PeopleDirectory.PopulateInitialTitleHistory(this, car);
        State.MutableCars.Add(car.Id, car);
        Ledger.FloorplanBalance += cost;
        Publish(new CarAcquired(Clock.Tick, car.Id, how));
        if (how != StartingStock)
        {
            CompleteGoal(Systems.Goals.BuyThree);
            HoldIfBelowStandard(car);
        }

        if (FreeStallFor(car) is { } stall)
        {
            ParkCar(car, stall);
        }
        else
        {
            Publish(new CarNeedsStall(Clock.Tick, car.Id));
        }
    }

    /// <summary>Puts a car on a stall immediately (delivery drivers, and moves when there's no porter).</summary>
    internal void ParkCar(Car car, ParkingStall stall)
    {
        if (car.StallId != 0 && car.StallId != stall.Id && World.FindStall(car.StallId) is { } old)
        {
            if (old.CarId == car.Id)
            {
                old.CarId = 0;
            }

            if (old.ReservedForCarId == car.Id)
            {
                old.ReservedForCarId = 0;
            }
        }

        stall.CarId = car.Id;
        stall.ReservedForCarId = 0;
        car.StallId = stall.Id;
        car.Status = CarStatus.OnStall;
        car.Position = stall.Center;
        car.Heading = stall.Rotation.Degrees() * Math.PI / 180.0;
        Publish(new CarParked(Clock.Tick, car.Id, stall.Id));
    }

    /// <summary>Moves a car to a free stall: a porter drives it when the store has one, otherwise it's done at once.</summary>
    internal void RequestCarMove(Car car, ParkingStall stall)
    {
        if (!TryAssignPorter(car, stall))
        {
            ParkCar(car, stall);
        }
    }

    internal Car CreateTowTruck(bool goodCondition, long purchaseCost)
    {
        var truck = CarFactory.CreateTowTruck(Content, State.Catalog, State.Random, State.NewId(), Clock.CurrentDate.Year, goodCondition);
        truck.PurchaseCost = purchaseCost;
        truck.BookValueAtPurchase = Guide.Retail(truck);
        truck.FloorplanOwed = 0;
        truck.AcquiredDay = Today;
        truck.StickerPrice = 0;
        truck.Status = CarStatus.AwaitingStall;
        State.MutableCars.Add(truck.Id, truck);
        if (FreeStallFor(truck) is { } stall)
        {
            ParkCar(truck, stall);
        }
        else
        {
            Publish(new CarNeedsStall(Clock.Tick, truck.Id));
        }

        return truck;
    }

    /// <summary>Takes a car off the books: frees its stall and pays off its floorplan from the proceeds.</summary>
    internal void RemoveCar(Car car, long proceeds, LedgerCategory category, string memo, DisposalKind? kindOverride = null,
        long? disposalPrice = null)
    {
        if (car.StallId != 0 && World.FindStall(car.StallId) is { } stall)
        {
            if (stall.CarId == car.Id)
            {
                stall.CarId = 0;
            }

            if (stall.ReservedForCarId == car.Id)
            {
                stall.ReservedForCarId = 0;
            }
        }

        State.MutableCars.Remove(car.Id);
        if (car.IsServiceVehicle)
        {
            State.Rules.OwnsTowTruck = FindTowTruck() is not null;
        }
        var kind = kindOverride ?? category switch
        {
            LedgerCategory.CarSales => DisposalKind.Retail,
            LedgerCategory.Wholesale => DisposalKind.Wholesale,
            _ => DisposalKind.Stolen,
        };
        Ledger.MutableDisposals.Add(new CarDisposal(Today, kind, Describe(car), disposalPrice ?? proceeds, car.TotalInvested, car.DaysInStock(Today), car.ModelId));
        Receive(category, proceeds, memo);
        if (car.FloorplanOwed > 0)
        {
            Ledger.FloorplanBalance -= car.FloorplanOwed;
            Ledger.Post(Clock.Tick, Today, LedgerCategory.FloorplanPayoff, -car.FloorplanOwed, $"Car loan paid back: {memo}");
            car.FloorplanOwed = 0;
        }
    }

    /// <summary>The free stall matching <paramref name="role"/> (falling back to any free stall) with the best visibility, or null.</summary>
    public ParkingStall? BestFreeStall(StallRole? role = StallRole.Display) =>
        World.Floors.SelectMany(f => f.Stalls)
            .Where(s => s.IsFree)
            .OrderByDescending(s => role is null || s.Role == role)
            .ThenByDescending(StallVisibility)
            .ThenBy(s => s.Id)
            .FirstOrDefault();

    /// <summary>How far a light pole lights the lot, in meters (for visibility, theft and the night view).</summary>
    public const double LightPoleRadius = 9;

    /// <summary>
    /// How easily customers notice a car on this stall, 0 to 1: close to the road, under a light pole,
    /// or inside the showroom is better.
    /// </summary>
    public double StallVisibility(ParkingStall stall) =>
        VisibilityAt(stall.Level, stall.Center, new TileCoord(stall.Rect.X, stall.Rect.Y));

    /// <summary>
    /// How easily customers would notice a car parked at <paramref name="pos"/>, 0 to 1. <paramref name="roomTile"/>
    /// is the tile checked for being inside a showroom. The same formula drives stalls and the visibility heatmap.
    /// </summary>
    public double VisibilityAt(int level, WorldPos pos, TileCoord roomTile)
    {
        var lot = World.LotBounds;
        double distanceToRoad = Math.Max(0, lot.Bottom - pos.Y);
        // Measured against the depth the store started with, so buying land at the back doesn't make every car easier to see.
        int depth = Content.Scenarios.Get(State.ScenarioId).Map.LotBounds.Height;
        double road = 1 - Math.Clamp(distanceToRoad / Math.Max(1, depth), 0, 1);

        var grid = World.Floors[level];
        bool lit = grid.Objects.Any(o => o.DefId == "light_pole"
            && new WorldPos(o.Footprint.X + 0.5, o.Footprint.Y + 0.5).DistanceTo(pos) <= LightPoleRadius);

        bool showroom = RoomsOn(level).RoomAt(roomTile)?.TypeId == "showroom";

        double score = 0.25 + 0.45 * road + (lit ? 0.12 : 0) + (showroom ? 0.35 : 0);
        return Math.Clamp(score, 0, 1);
    }

    internal CommandResult JumpStartCar(int carId)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (!car.BatteryFlat)
        {
            return CommandResult.Ok;
        }

        car.BatteryFlat = false;
        car.DaysSinceStarted = 0;
        Publish(new CarJumpStarted(Clock.Tick, car.Id));
        return CommandResult.Ok;
    }
}
