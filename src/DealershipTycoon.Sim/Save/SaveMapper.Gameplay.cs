using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.State;

namespace DealershipTycoon.Sim.Save;

/// <summary>Gameplay state beyond the map and money.</summary>
public sealed record GameplaySave
{
    public IReadOnlyList<CarSave> Cars { get; init; } = [];
    public IReadOnlyList<CarSave> AuctionCars { get; init; } = [];
    public int AuctionListDay { get; init; } = -1;
    public IReadOnlyList<AuctionLotSave> AuctionLots { get; init; } = [];
    public double Reputation { get; init; } = 0.5;
    public IReadOnlyList<StaffSave> Staff { get; init; } = [];
    public IReadOnlyList<StaffSave> Candidates { get; init; } = [];
    public IReadOnlyList<int> ReconQueue { get; init; } = [];
}

public sealed record StaffSave
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Role { get; init; }
    public required double Skill { get; init; }
    public required IReadOnlyList<string> Traits { get; init; }
    public required long DailyWage { get; init; }
    public int HiredDay { get; init; }
    public double Energy { get; init; } = 100;
    public double Hunger { get; init; } = 100;
    public double Bladder { get; init; } = 100;
    public int BadDays { get; init; }
    public int CarsSold { get; init; }
    public long GrossProfit { get; init; }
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
    public bool ReconInspected { get; init; }
    public int AcquiredDay { get; init; }
    public long StickerPrice { get; init; }
    public string Status { get; init; } = nameof(CarStatus.AwaitingStall);
    public int StallId { get; init; }
}

public sealed record AuctionLotSave(int Id, int CarId, double Grade, long RivalTopBid, string Status, long SoldFor)
{
    public IReadOnlyList<AuctionRivalSave>? Rivals { get; init; }

    public long OpeningBid { get; init; }

    public bool Inspected { get; init; }

    public string? SoldTo { get; init; }
}

public sealed record AuctionRivalSave(string Name, long MaxBid, double Nerve);

internal static partial class SaveMapper
{
    private static GameplaySave SaveExtra(SimState state, ContentDatabase content) => new()
    {
        Cars = state.Cars.Values.OrderBy(c => c.Id).Select(SaveCar).ToList(),
        AuctionCars = state.AuctionCars.Values.OrderBy(c => c.Id).Select(SaveCar).ToList(),
        AuctionListDay = state.Auction.ListDay,
        Reputation = state.Reputation,
        Staff = state.Staff.Select(SaveStaff).ToList(),
        Candidates = state.Candidates.Select(SaveStaff).ToList(),
        ReconQueue = state.ReconQueue.ToList(),
        AuctionLots = state.Auction.Lots
            .Select(l => new AuctionLotSave(l.Id, l.CarId, l.Grade, l.RivalTopBid, l.Status.ToString(), l.SoldFor)
            {
                Rivals = l.Rivals.Select(r => new AuctionRivalSave(r.Name, r.MaxBid, r.Nerve)).ToList(),
                OpeningBid = l.OpeningBid,
                Inspected = l.Inspected,
                SoldTo = l.SoldTo,
            })
            .ToList(),
    };

    private static void LoadExtra(SimState state, ContentDatabase content, GameplaySave save)
    {
        foreach (var carSave in save.Cars)
        {
            var car = LoadCar(content, carSave);
            state.MutableCars.Add(car.Id, car);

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

        foreach (var carSave in save.AuctionCars)
        {
            var car = LoadCar(content, carSave);
            state.MutableAuctionCars.Add(car.Id, car);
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
        state.MutableStaff.AddRange(save.Staff.Where(s => content.Roles.Contains(s.Role)).Select(LoadStaff));
        state.MutableCandidates.AddRange(save.Candidates.Where(s => content.Roles.Contains(s.Role)).Select(LoadStaff));

        // Cars in recon stay queued; their work starts over. Cars marked in recon but not queued go back to their stall.
        state.MutableReconQueue.AddRange(save.ReconQueue.Where(id => state.Cars.TryGetValue(id, out var c) && c.Status == CarStatus.InRecon));
        foreach (var car in state.Cars.Values.Where(c => c.Status == CarStatus.InRecon && !state.ReconQueue.Contains(c.Id)))
        {
            car.Status = car.StallId != 0 ? CarStatus.OnStall : CarStatus.AwaitingStall;
        }

        foreach (var car in state.Cars.Values.Where(c => c.Status is CarStatus.InRecon or CarStatus.OnStall))
        {
            if (state.World.FindStall(car.StallId) is { } stall)
            {
                stall.CarId = car.Id;
                car.Position = stall.Center;
                car.Heading = stall.Rotation.Degrees() * Math.PI / 180.0;
            }
        }

        foreach (var lot in save.AuctionLots)
        {
            var status = Enum.TryParse<LotStatus>(lot.Status, out var parsed) ? parsed : LotStatus.Lost;
            if (status == LotStatus.Open && !state.AuctionCars.ContainsKey(lot.CarId))
            {
                throw new SaveLoadException($"Auction lot {lot.Id} references missing car {lot.CarId}.");
            }

            var rivals = lot.Rivals?.Select(r => new AuctionRival(r.Name, r.MaxBid, r.Nerve)).ToList()
                         ?? [new AuctionRival("Another dealer", lot.RivalTopBid, 0.6)];
            long opening = lot.OpeningBid > 0 ? lot.OpeningBid : Math.Max(100, MarketGuide.RoundTo(lot.RivalTopBid * 0.55, 25));
            state.Auction.MutableLots.Add(new AuctionLot(lot.Id, lot.CarId, lot.Grade, rivals, opening)
            {
                Status = status,
                SoldFor = lot.SoldFor,
                Inspected = lot.Inspected,
                SoldTo = lot.SoldTo,
            });
        }
    }

    private static StaffSave SaveStaff(People.StaffMember s) => new()
    {
        Id = s.Id,
        Name = s.Name,
        Role = s.Role,
        Skill = s.Skill,
        Traits = s.Traits.ToList(),
        DailyWage = s.DailyWage,
        HiredDay = s.HiredDay,
        Energy = s.Energy,
        Hunger = s.Hunger,
        Bladder = s.Bladder,
        BadDays = s.BadDays,
        CarsSold = s.CarsSold,
        GrossProfit = s.GrossProfit,
    };

    private static People.StaffMember LoadStaff(StaffSave s) => new(s.Id, s.Name, s.Role, s.Skill, s.Traits, s.DailyWage)
    {
        HiredDay = s.HiredDay,
        Energy = s.Energy,
        Hunger = s.Hunger,
        Bladder = s.Bladder,
        BadDays = s.BadDays,
        CarsSold = s.CarsSold,
        GrossProfit = s.GrossProfit,
    };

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
        ReconInspected = car.ReconInspected,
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
            ReconInspected = save.ReconInspected,
            AcquiredDay = save.AcquiredDay,
            StickerPrice = save.StickerPrice,
            Status = Enum.TryParse<CarStatus>(save.Status, out var status) ? status : CarStatus.AwaitingStall,
            StallId = save.StallId,
        };
    }
}
