using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.State;

namespace DealershipTycoon.Sim.Save;

/// <summary>Gameplay state beyond the map and money.</summary>
public sealed record GameplaySave
{
    public IReadOnlyList<CarSave> Cars { get; init; } = [];
    public int AuctionListDay { get; init; } = -1;
    public IReadOnlyList<AuctionLotSave> AuctionLots { get; init; } = [];
    public double Reputation { get; init; } = 0.5;
}

public sealed record CarDefectSave(string Id, bool Known);

public sealed record CarSave
{
    public required int Id { get; init; }
    public required string ModelId { get; init; }
    public required int Year { get; init; }
    public required int Mileage { get; init; }
    public required int Condition { get; init; }
    public required string PaintId { get; init; }
    public required IReadOnlyList<CarDefectSave> Defects { get; init; }
    public long PurchaseCost { get; init; }
    public long FloorplanOwed { get; init; }
    public long InterestPaid { get; init; }
    public long ReconSpent { get; init; }
    public bool CurtailmentPaid { get; init; }
    public int AcquiredDay { get; init; }
    public long StickerPrice { get; init; }
    public string Status { get; init; } = nameof(CarStatus.AwaitingStall);
    public int StallId { get; init; }
}

public sealed record AuctionLotSave(int Id, CarSave Car, double Grade, long RivalTopBid, string Status, long SoldFor);

internal static partial class SaveMapper
{
    private static GameplaySave SaveExtra(SimState state, ContentDatabase content) => new()
    {
        Cars = state.Cars.Values.OrderBy(c => c.Id).Select(SaveCar).ToList(),
        AuctionListDay = state.Auction.ListDay,
        Reputation = state.Reputation,
        AuctionLots = state.Auction.Lots
            .Select(l => new AuctionLotSave(l.Id, SaveCar(l.Car), l.Grade, l.RivalTopBid, l.Status.ToString(), l.SoldFor))
            .ToList(),
    };

    private static void LoadExtra(SimState state, ContentDatabase content, GameplaySave save)
    {
        foreach (var carSave in save.Cars)
        {
            var car = LoadCar(content, carSave);
            state.Cars.Add(car.Id, car);

            // People aren't saved, so anything a person was doing with a car is undone: the car goes back to its stall.
            var stall = car.StallId != 0 ? state.World.FindStall(car.StallId) : null;
            if (car.Status is CarStatus.Moving or CarStatus.OnTestDrive or CarStatus.OnStall)
            {
                if (stall is not null && (stall.CarId == car.Id || stall.CarId == 0))
                {
                    stall.CarId = car.Id;
                    car.Status = CarStatus.OnStall;
                    car.Position = stall.Center;
                    car.Heading = stall.Rotation.Degrees() * Math.PI / 180.0;
                }
                else
                {
                    car.Status = CarStatus.AwaitingStall;
                    car.StallId = 0;
                }
            }
        }

        // Stalls pointing at cars that no longer exist are freed.
        foreach (var stall in state.World.Floors.SelectMany(f => f.Stalls))
        {
            if (stall.CarId != 0 && !state.Cars.ContainsKey(stall.CarId))
            {
                stall.CarId = 0;
            }
        }

        state.Auction.ListDay = save.AuctionListDay;
        state.Reputation = Math.Clamp(save.Reputation, 0, 1);
        foreach (var lot in save.AuctionLots)
        {
            state.Auction.Lots.Add(new AuctionLot(lot.Id, LoadCar(content, lot.Car), lot.Grade, lot.RivalTopBid)
            {
                Status = Enum.TryParse<LotStatus>(lot.Status, out var status) ? status : LotStatus.Lost,
                SoldFor = lot.SoldFor,
            });
        }
    }

    private static CarSave SaveCar(Car car) => new()
    {
        Id = car.Id,
        ModelId = car.ModelId,
        Year = car.Year,
        Mileage = car.Mileage,
        Condition = car.Condition,
        PaintId = car.PaintId,
        Defects = car.Defects.Select(d => new CarDefectSave(d.DefectId, d.Known)).ToList(),
        PurchaseCost = car.PurchaseCost,
        FloorplanOwed = car.FloorplanOwed,
        InterestPaid = car.InterestPaid,
        ReconSpent = car.ReconSpent,
        CurtailmentPaid = car.CurtailmentPaid,
        AcquiredDay = car.AcquiredDay,
        StickerPrice = car.StickerPrice,
        Status = car.Status.ToString(),
        StallId = car.StallId,
    };

    private static Car LoadCar(ContentDatabase content, CarSave save)
    {
        if (!content.CarModels.Contains(save.ModelId))
        {
            throw new SaveLoadException($"The save has a car model '{save.ModelId}' this game doesn't have.");
        }

        var defects = save.Defects
            .Where(d => content.Defects.Contains(d.Id))
            .Select(d => new CarDefect(d.Id, d.Known));
        return new Car(save.Id, save.ModelId, save.Year, save.Mileage, save.Condition, save.PaintId, defects)
        {
            PurchaseCost = save.PurchaseCost,
            FloorplanOwed = save.FloorplanOwed,
            InterestPaid = save.InterestPaid,
            ReconSpent = save.ReconSpent,
            CurtailmentPaid = save.CurtailmentPaid,
            AcquiredDay = save.AcquiredDay,
            StickerPrice = save.StickerPrice,
            Status = Enum.TryParse<CarStatus>(save.Status, out var status) ? status : CarStatus.AwaitingStall,
            StallId = save.StallId,
        };
    }
}
