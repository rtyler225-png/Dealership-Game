using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Inventory;

/// <summary>Where a car is right now.</summary>
public enum CarStatus
{
    /// <summary>Owned but not on a stall yet (just bought, or no free stall). Still costs interest.</summary>
    AwaitingStall,

    /// <summary>Parked on a stall, for sale.</summary>
    OnStall,

    /// <summary>Being driven by a porter to another stall or the recon bay.</summary>
    Moving,

    /// <summary>In the recon queue or on the lift.</summary>
    InRecon,

    /// <summary>Off the map with a customer and a salesperson.</summary>
    OnTestDrive,
}

/// <summary>A problem with a car. Unknown defects are real but nobody at the store knows about them yet.</summary>
public sealed class CarDefect
{
    public CarDefect(string defectId, bool known)
    {
        DefectId = defectId;
        Known = known;
    }

    public string DefectId { get; }

    public bool Known { get; set; }
}

/// <summary>A car the store owns (or one listed at auction, before it's bought).</summary>
public sealed class Car
{
    public Car(int id, string modelId, int year, int mileage, int condition, string paintId, IEnumerable<CarDefect> defects)
    {
        Id = id;
        ModelId = modelId;
        Year = year;
        Mileage = mileage;
        Condition = condition;
        PaintId = paintId;
        Defects = defects.ToList();
    }

    public int Id { get; }

    public string ModelId { get; }

    public int Year { get; }

    public int Mileage { get; }

    /// <summary>Visible wear, 0 to 100. Detailing raises it a little.</summary>
    public int Condition { get; set; }

    public string PaintId { get; }

    public List<CarDefect> Defects { get; }

    public IEnumerable<CarDefect> KnownDefects => Defects.Where(d => d.Known);

    /// <summary>What the store paid, before fees.</summary>
    public long PurchaseCost { get; set; }

    /// <summary>What is still owed to the bank on this car.</summary>
    public long FloorplanOwed { get; set; }

    /// <summary>Interest charged on this car so far, for the car card.</summary>
    public long InterestPaid { get; set; }

    /// <summary>Recon money spent on this car so far.</summary>
    public long ReconSpent { get; set; }

    public bool CurtailmentPaid { get; set; }

    /// <summary>A recon tech has inspected it during this recon visit, so work resumes with the repairs after closing time.</summary>
    public bool ReconInspected { get; set; }

    /// <summary>The day (scenario day index) the store got the car.</summary>
    public int AcquiredDay { get; set; }

    public long StickerPrice { get; set; }

    public CarStatus Status { get; set; } = CarStatus.AwaitingStall;

    /// <summary>The stall the car is on or heading to, or 0.</summary>
    public int StallId { get; set; }

    /// <summary>Where it is on the map (meters) and which way it faces (radians, 0 = north, clockwise).</summary>
    public WorldPos Position { get; set; }

    public double Heading { get; set; }

    public int DaysInStock(int today) => Math.Max(0, today - AcquiredDay);

    /// <summary>Everything the car has cost so far: purchase, interest and recon.</summary>
    public long TotalInvested => PurchaseCost + InterestPaid + ReconSpent;
}
