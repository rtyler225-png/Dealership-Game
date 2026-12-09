using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim.City;

public enum CitizenVehicleStatus
{
    NoCar,
    PrivateCar,
    DealershipCar,
    RivalCar,
}

public enum MarketingCampaignKind
{
    HighwayBillboard,
    RadioNewspaper,
    DistrictFlyers,
    WeekendBlowout,
}

/// <summary>An active local marketing or advertising campaign targeting the metro corridor or a district.</summary>
public sealed class MarketingCampaign
{
    public MarketingCampaign(int id, MarketingCampaignKind kind, string targetDistrictId, long dailyCost, int startDay, int endDay)
    {
        Id = id;
        Kind = kind;
        TargetDistrictId = targetDistrictId;
        DailyCost = dailyCost;
        StartDay = startDay;
        EndDay = endDay;
    }

    public int Id { get; }

    public MarketingCampaignKind Kind { get; }

    public string TargetDistrictId { get; }

    public long DailyCost { get; }

    public int StartDay { get; }

    /// <summary>Exclusive end day for fixed-duration campaigns, or -1 for ongoing subscriptions.</summary>
    public int EndDay { get; internal set; }

    public bool Active { get; internal set; } = true;
}

/// <summary>
/// One municipality district or commuter corridor in the regional simulation.
/// Prepared for multi-location expansion: each district tracks its own population, traffic,
/// fleet share, local sentiment, and distance from the player's home corridor.
/// </summary>
public sealed class CityDistrict
{
    public CityDistrict(
        string id,
        string name,
        string archetype,
        double distanceKm,
        int baselinePopulation,
        long medianIncome,
        double employmentRate,
        double carOwnershipRate,
        double baseTrafficPerHour)
    {
        Id = id;
        Name = name;
        Archetype = archetype;
        DistanceKm = distanceKm;
        BaselinePopulation = baselinePopulation;
        Population = baselinePopulation;
        MedianIncome = medianIncome;
        EmploymentRate = employmentRate;
        CarOwnershipRate = carOwnershipRate;
        BaseTrafficPerHour = baseTrafficPerHour;
    }

    public string Id { get; }

    public string Name { get; }

    public string Archetype { get; }

    public double DistanceKm { get; }

    public int BaselinePopulation { get; }

    public int Population { get; internal set; }

    public long MedianIncome { get; internal set; }

    public double EmploymentRate { get; internal set; }

    public double CarOwnershipRate { get; internal set; }

    public double BaseTrafficPerHour { get; internal set; }

    public double DealershipFleetShare { get; internal set; }

    public double RivalFleetShare { get; internal set; }

    /// <summary>-1.0 (hostile) to +1.0 (loyal advocate).</summary>
    public double Sentiment { get; internal set; }

    public long LocalTaxGenerated { get; internal set; }

    public int DealerSalesCount { get; internal set; }

    public int PredatoryIncidents { get; internal set; }
}

/// <summary>
/// A persistent local resident in the parallel city cohort, with household finances,
/// commute pattern, current car wear, sentiment toward the dealership, and buying need.
/// </summary>
public sealed class CityCitizen
{
    public CityCitizen(int id, string districtId, string name, int birthYear, string occupation)
    {
        Id = id;
        DistrictId = districtId;
        Name = name;
        BirthYear = birthYear;
        Occupation = occupation;
    }

    public int Id { get; }

    public int PersonProfileId { get; internal set; }

    public string DistrictId { get; internal set; }

    public string Name { get; }

    public int BirthYear { get; }

    public string Occupation { get; internal set; }

    public long AnnualIncome { get; internal set; }

    public int CreditScore { get; internal set; }

    public string PreferredSegmentId { get; internal set; } = string.Empty;

    public double CommuteMilesPerDay { get; internal set; }

    public CitizenVehicleStatus VehicleStatus { get; internal set; }

    public int VehicleYear { get; internal set; }

    public string VehicleModelId { get; internal set; } = string.Empty;

    public int VehicleMileage { get; internal set; }

    public int VehicleCondition { get; internal set; }

    /// <summary>-1.0 to +1.0 personal view of the player's dealership.</summary>
    public double DealershipSentiment { get; internal set; }

    /// <summary>0.0 to 1.0 need/readiness to shop for a vehicle.</summary>
    public double InMarketNeed { get; internal set; }

    public int LastShoppedDay { get; internal set; } = -10;

    public bool HasActiveStoreLoan { get; internal set; }

    public int AgeInYear(int currentYear) => Math.Max(18, currentYear - BirthYear);
}

public sealed record CityDailySnapshot(
    int DayIndex,
    int TotalPopulation,
    int InMarketCitizens,
    int DailyRoadTraffic,
    double DealershipFleetSharePct,
    double RivalFleetSharePct,
    double AvgCreditScore,
    double AvgSentimentPct,
    long MunicipalTaxTotal,
    long LocalPayrollTotal,
    int JobsSupported,
    int DealerSalesCumulative);

/// <summary>
/// Parallel municipal demographics, road corridor traffic, persistent citizen cohort,
/// and local economic impact state with its own deterministic RNG stream.
/// </summary>
public sealed class CityState
{
    public const int MaxHistoryDays = 730;
    public const double SalesTaxRate = 0.06;

    private readonly List<CityDistrict> _districts = [];
    private readonly List<CityCitizen> _citizens = [];
    private readonly List<CityDailySnapshot> _dailyHistory = [];
    private readonly List<MarketingCampaign> _campaigns = [];

    public CityState(ulong careerSeed)
    {
        CityRandom = new SimRandom(careerSeed ^ 0x4349_5459_7F1A_3B2DUL);
    }

    internal CityState(SimRandom cityRandom)
    {
        CityRandom = cityRandom;
    }

    internal SimRandom CityRandom { get; }

    public string CityName { get; internal set; } = "Crossroads Metro";

    public string HomeDistrictId { get; internal set; } = "crossroads";

    public long CumulativeMunicipalTax { get; internal set; }

    public long CumulativeLocalPayroll { get; internal set; }

    public int CumulativeDealerSales { get; internal set; }

    public int CumulativeRivalSales { get; internal set; }

    public int CumulativePredatoryFallouts { get; internal set; }

    internal double CachedCorridorBase { get; set; }

    internal double CachedBaselineOpenTraffic { get; set; }

    internal double CachedInMarketShare { get; set; }

    internal double CachedAvgSentiment { get; set; }

    internal double CachedCampaignArrivalBoost { get; set; } = 1.0;

    internal double CachedCampaignMoodBonus { get; set; }

    internal HashSet<string> CachedTargetedDistricts { get; } = new(StringComparer.Ordinal);

    public IReadOnlyList<CityDistrict> Districts => _districts;

    internal List<CityDistrict> MutableDistricts => _districts;

    public IReadOnlyList<CityCitizen> Citizens => _citizens;

    internal List<CityCitizen> MutableCitizens => _citizens;

    public IReadOnlyList<CityDailySnapshot> DailyHistory => _dailyHistory;

    internal List<CityDailySnapshot> MutableDailyHistory => _dailyHistory;

    public IReadOnlyList<MarketingCampaign> Campaigns => _campaigns;

    internal List<MarketingCampaign> MutableCampaigns => _campaigns;

    public int TotalPopulation => _districts.Sum(d => d.Population);

    public int InMarketCount => _citizens.Count(c => c.InMarketNeed >= 0.60);

    public CityDistrict? FindDistrict(string districtId) =>
        string.IsNullOrEmpty(districtId) ? null : _districts.FirstOrDefault(d => d.Id == districtId);

    public CityCitizen? FindCitizen(int citizenId) =>
        citizenId <= 0 ? null : _citizens.FirstOrDefault(c => c.Id == citizenId);

    public CityCitizen? FindCitizenByProfile(int personProfileId) =>
        personProfileId <= 0 ? null : _citizens.FirstOrDefault(c => c.PersonProfileId == personProfileId);
}
