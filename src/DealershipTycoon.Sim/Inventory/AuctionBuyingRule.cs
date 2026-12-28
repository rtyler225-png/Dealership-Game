namespace DealershipTycoon.Sim.Inventory;

/// <summary>Per-career requirements for batch purchases. Only the public auction listing and reports count.</summary>
public sealed record AuctionBuyingRule(bool Enabled = false, int MaxAge = 0, int MaxMiles = 0,
    double MinGrade = 0, bool RequireInspection = false, bool AvoidProblems = false)
{
    internal bool Valid => MaxAge is >= 0 and <= 150 && MaxMiles is >= 0 and <= 9_999_999
        && (MinGrade == 0 || MinGrade is >= 1 and <= 5 && MinGrade * 2 == Math.Truncate(MinGrade * 2));

    public string? Block(AuctionLot lot, Car car, int year, bool beforeInspection = false)
    {
        if (!Enabled) return null;
        if (MaxAge > 0 && year - car.Year > MaxAge) return "Older than the buying limit.";
        if (MaxMiles > 0 && car.DisplayedMileage > MaxMiles) return "Above the displayed mileage limit.";
        if (MinGrade > 0 && !lot.HasGrade) return "No auction grade (sold as-is).";
        if (lot.Grade < MinGrade) return "Below the minimum auction grade.";
        if (AvoidProblems && (car.KnownDefects.Any() || car.ObservedSymptoms.Count > 0))
            return "Known problem or observed symptom.";
        if (RequireInspection && !AuctionHouses.Profile(lot.House).AllowsInspection)
            return "Pre-sale inspection isn't available at this house.";
        if (RequireInspection && !beforeInspection && !lot.Inspected) return "Inspection required before batch bidding.";
        return null;
    }
}
