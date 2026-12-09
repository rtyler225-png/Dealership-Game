using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.State;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.City;

/// <summary>
/// Simulates the surrounding municipality in parallel with the dealership:
/// district populations, road corridor traffic waves, a 240-resident household cohort
/// driving commute mileage and replacement demand, rival dealer share, municipal tax
/// contributions, and local credit/sentiment feedback.
/// </summary>
public static class CitySystem
{
    private const int CitizensPerDistrict = 40;
    private const int CitizenShopCooldownDays = 3;

    private static readonly string[] Occupations =
    [
        "Machinist", "Registered nurse", "Route driver", "Electrician", "Accountant", "High school teacher",
        "Auto parts clerk", "Welder", "Bookkeeper", "Postal carrier", "Firefighter", "Carpenter",
        "Restaurant manager", "Retail supervisor", "Paralegal", "Warehouse lead", "Clinic coordinator",
        "Agronomist", "Software analyst", "Dental hygienist", "Plumber", "Sales representative",
        "Lab technician", "Logistics planner",
    ];

    private sealed record DistrictBlueprint(
        string Id,
        string Name,
        string Archetype,
        double DistanceKm,
        int BasePopulation,
        double IncomeFactor,
        double EmploymentRate,
        double CarOwnershipRate,
        double BaseTrafficPerHour,
        double InitialRivalShare,
        string[] PreferredSegments);

    private static readonly DistrictBlueprint[] Blueprints =
    [
        new("crossroads", "Crossroads", "Home Lot Corridor", 0.0, 7_400, 1.00, 0.945, 0.89, 138, 0.20, ["economy", "family", "truck"]),
        new("millbrook", "Millbrook", "Industrial Milltown", 3.5, 5_600, 0.84, 0.915, 0.86, 86, 0.24, ["economy", "truck", "work"]),
        new("oakridge", "Oakridge", "Suburban Estates", 5.2, 6_200, 1.32, 0.962, 0.93, 94, 0.28, ["family", "luxury", "suv"]),
        new("riverbend", "Riverbend", "Commuter Heights", 6.8, 4_800, 1.08, 0.950, 0.91, 78, 0.22, ["economy", "family", "sport"]),
        new("cedar_falls", "Cedar Falls", "University & Tech Park", 8.4, 4_400, 1.18, 0.940, 0.80, 66, 0.25, ["economy", "sport", "luxury"]),
        new("pinehurst", "Pinehurst", "Outlying Farms & Trades", 11.5, 3_200, 0.90, 0.925, 0.94, 52, 0.19, ["truck", "work", "family"]),
    ];

    public static void Initialize(Simulation sim) => Initialize(sim.State, sim.Content);

    internal static void Initialize(SimState state, ContentDatabase content)
    {
        var city = state.City;
        city.MutableDistricts.Clear();
        city.MutableCitizens.Clear();
        city.MutableDailyHistory.Clear();
        city.CumulativeMunicipalTax = 0;
        city.CumulativeLocalPayroll = 0;
        city.CumulativeDealerSales = 0;
        city.CumulativeRivalSales = 0;
        city.CumulativePredatoryFallouts = 0;

        var rng = city.CityRandom;
        int currentYear = state.Clock.CurrentDate.Year;
        double eraIncomeScale = content.Balance.Customers.MedianBudget > 0
            ? Math.Clamp(content.Balance.Customers.MedianBudget / 7_500.0, 0.45, 3.0)
            : 1.0;
        double scenarioPopScale = content.Scenarios.TryGet(state.ScenarioId, out var scen)
            ? Math.Clamp(0.85 + scen.WalkInMultiplier * 0.20, 0.85, 1.35)
            : 1.0;

        bool expandedNames = state.Catalog.Naming == CareerNaming.Expanded;
        var firstNames = expandedNames ? content.Names.Expanded.Starts : content.Names.FirstNames;
        var lastNames = expandedNames ? content.Names.Expanded.Ends : content.Names.LastNames;
        var segmentIds = content.Segments.Select(s => s.Id).ToList();
        var modelIds = state.Catalog.Models.Where(m => m.FirstYear <= currentYear).Select(m => m.Id).ToList();

        int citizenId = 1;
        foreach (var bp in Blueprints)
        {
            int pop = (int)Math.Round(bp.BasePopulation * scenarioPopScale / 10.0) * 10;
            long medianIncome = MarketGuide.RoundTo(Math.Max(14_000, 32_000 * eraIncomeScale * bp.IncomeFactor), 500);
            var district = new CityDistrict(
                bp.Id,
                bp.Name,
                bp.Archetype,
                bp.DistanceKm,
                pop,
                medianIncome,
                bp.EmploymentRate,
                bp.CarOwnershipRate,
                bp.BaseTrafficPerHour * scenarioPopScale)
            {
                Sentiment = rng.Range(-0.02, 0.06),
            };
            city.MutableDistricts.Add(district);

            var preferredPool = bp.PreferredSegments.Where(segmentIds.Contains).ToList();
            if (preferredPool.Count == 0) preferredPool = segmentIds;

            for (int i = 0; i < CitizensPerDistrict; i++)
            {
                string name = $"{firstNames[rng.NextInt(firstNames.Count)]} {lastNames[rng.NextInt(lastNames.Count)]}";
                int age = rng.Range(21, 71);
                string occupation = Occupations[rng.NextInt(Occupations.Length)];
                double incomeJitter = Math.Exp((rng.NextDouble() * 2.0 - 1.0) * 0.38);
                long annualIncome = MarketGuide.RoundTo(Math.Clamp(medianIncome * incomeJitter, 12_000, 220_000), 500);
                int creditScore = Math.Clamp((int)Math.Round(630 + (annualIncome / Math.Max(1.0, medianIncome) - 1.0) * 85 + (rng.NextDouble() * 2.0 - 1.0) * 145), 390, 830);
                string preferredSeg = preferredPool.Count > 0 ? preferredPool[rng.NextInt(preferredPool.Count)] : string.Empty;
                double commuteMiles = Math.Round(4.0 + bp.DistanceKm * 1.4 + rng.NextDouble() * 22.0, 1);

                bool ownsCar = rng.Chance(bp.CarOwnershipRate);
                var status = CitizenVehicleStatus.NoCar;
                int vYear = 0;
                string vModel = string.Empty;
                int vMileage = 0;
                int vCondition = 0;
                double need;

                if (ownsCar)
                {
                    status = rng.Chance(bp.InitialRivalShare) ? CitizenVehicleStatus.RivalCar : CitizenVehicleStatus.PrivateCar;
                    int carAge = rng.Range(1, 14);
                    vYear = Math.Max(1960, currentYear - carAge);
                    vModel = modelIds.Count > 0 ? modelIds[rng.NextInt(modelIds.Count)] : string.Empty;
                    vMileage = Math.Clamp((int)(carAge * commuteMiles * 240 * rng.Range(0.55, 1.15)) + rng.Range(800, 7_500), 1_200, 235_000);
                    vCondition = Math.Clamp(92 - carAge * 5 + rng.Range(-12, 9), 18, 95);
                    need = Math.Clamp((carAge / 14.0) * 0.55 + (100 - vCondition) / 140.0 + rng.Range(-0.12, 0.24), 0.05, 0.96);
                }
                else
                {
                    need = Math.Clamp(0.45 + rng.Range(0.0, 0.50), 0.35, 0.98);
                }

                city.MutableCitizens.Add(new CityCitizen(citizenId++, district.Id, name, currentYear - age, occupation)
                {
                    AnnualIncome = annualIncome,
                    CreditScore = creditScore,
                    PreferredSegmentId = preferredSeg,
                    CommuteMilesPerDay = commuteMiles,
                    VehicleStatus = status,
                    VehicleYear = vYear,
                    VehicleModelId = vModel,
                    VehicleMileage = vMileage,
                    VehicleCondition = vCondition,
                    DealershipSentiment = Math.Clamp(district.Sentiment + rng.Range(-0.08, 0.08), -1.0, 1.0),
                    InMarketNeed = need,
                    LastShoppedDay = -rng.Range(4, 15),
                });
            }
        }

        RecomputeDistrictAggregates(state);
        RecordSnapshot(state, dailyWagesPaid: 0, dailyTraffic: city.CachedBaselineOpenTraffic * 10.0);
    }

    /// <summary>Live hourly passing road traffic in front of the dealership (vehicles/hour).</summary>
    public static double CurrentRoadTrafficPerHour(Simulation sim)
    {
        var city = sim.State.City;
        if (city.Districts.Count == 0)
        {
            return 220;
        }

        if (city.CachedCorridorBase <= 0)
        {
            WarmDerivedCaches(sim.State);
        }

        double rawCorridor = city.CachedCorridorBase;
        double hourCurve = HourTrafficFactor(sim.Clock.Hour);
        double dayCurve = sim.Calendar.DayOfWeekOf(sim.Today) switch
        {
            DayOfWeek.Friday => 1.08,
            DayOfWeek.Saturday => 1.18,
            DayOfWeek.Sunday => 0.85,
            _ => 1.00,
        };

        double macro = sim.State.Rules.FreezeMarket
            ? 1.0
            : Math.Clamp((0.5 + 0.5 * sim.State.Market.ConsumerConfidence) * (1.08 - 0.08 * sim.State.Market.GasPriceIndex), 0.78, 1.24);

        return Math.Max(30.0, rawCorridor * hourCurve * dayCurve * macro);
    }

    public static double BaselineOpenHourTraffic(Simulation sim)
    {
        var city = sim.State.City;
        if (city.CachedBaselineOpenTraffic <= 0 && city.Districts.Count > 0)
        {
            WarmDerivedCaches(sim.State);
        }
        return city.CachedBaselineOpenTraffic > 0 ? city.CachedBaselineOpenTraffic : 220.0;
    }

    /// <summary>
    /// Normalized foot-traffic multiplier feeding <see cref="CustomerSystem.ArrivalsPerHour"/>.
    /// Averages near 1.0 at career start so scenarios remain balanced while rush hours, weekends,
    /// city population growth, local buyer need, and word-of-mouth move lot traffic organically.
    /// </summary>
    public static double TrafficArrivalMultiplier(Simulation sim)
    {
        var city = sim.State.City;
        if (sim.State.Rules.FreezeMarket || city.Districts.Count == 0)
        {
            return 1.0;
        }

        if (city.CachedBaselineOpenTraffic <= 0)
        {
            WarmDerivedCaches(sim.State);
        }

        double baseline = Math.Max(1.0, city.CachedBaselineOpenTraffic);
        double current = CurrentRoadTrafficPerHour(sim);
        double roadFactor = Math.Clamp(current / baseline, 0.72, 1.42);

        if (city.Citizens.Count == 0)
        {
            return roadFactor;
        }

        double cityDemandFactor = Math.Clamp(1.0 + (city.CachedInMarketShare - 0.25) * 0.35 + city.CachedAvgSentiment * 0.12, 0.85, 1.20);
        double adBoost = Math.Max(1.0, city.CachedCampaignArrivalBoost);
        return Math.Clamp(roadFactor * cityDemandFactor * adBoost, 0.70, 2.10);
    }

    public static (string Name, long DailyCost, int DurationDays, double ArrivalBoost, double DailySentiment, double MoodBonus) CampaignSpec(MarketingCampaignKind kind) => kind switch
    {
        MarketingCampaignKind.HighwayBillboard => ("Highway Billboard", 85, -1, 0.15, 0.004, 0.00),
        MarketingCampaignKind.RadioNewspaper => ("Radio & Newspaper", 160, -1, 0.24, 0.008, 0.02),
        MarketingCampaignKind.DistrictFlyers => ("District Flyers", 95, 7, 0.10, 0.020, 0.01),
        _ => ("Weekend Blowout Sale", 240, 3, 0.38, 0.006, 0.06),
    };

    public static long DailyAdvertisingCost(Simulation sim) =>
        sim.State.City.Campaigns.Where(c => c.Active).Sum(c => c.DailyCost);

    internal static Commands.CommandResult StartCampaign(Simulation sim, MarketingCampaignKind kind, string targetDistrictId)
    {
        if (sim.GameOverBlock() is { } gameOver) return gameOver;
        var city = sim.State.City;
        string district = kind == MarketingCampaignKind.DistrictFlyers ? targetDistrictId : string.Empty;
        if (kind == MarketingCampaignKind.DistrictFlyers && city.FindDistrict(district) is null)
        {
            return Commands.CommandResult.Fail("Choose a valid city district to target with flyers.");
        }

        if (city.Campaigns.Any(c => c.Active && c.Kind == kind && c.TargetDistrictId == district))
        {
            return Commands.CommandResult.Fail("That marketing campaign is already running.");
        }

        var spec = CampaignSpec(kind);
        int endDay = spec.DurationDays > 0 ? sim.Today + spec.DurationDays : -1;
        city.MutableCampaigns.Add(new MarketingCampaign(sim.State.NewId(), kind, district, spec.DailyCost, sim.Today, endDay));
        WarmDerivedCaches(sim.State);
        return Commands.CommandResult.Ok;
    }

    internal static Commands.CommandResult CancelCampaign(Simulation sim, int campaignId)
    {
        var city = sim.State.City;
        int idx = city.MutableCampaigns.FindIndex(c => c.Id == campaignId);
        if (idx < 0)
        {
            return Commands.CommandResult.Fail("That campaign is no longer active.");
        }

        city.MutableCampaigns.RemoveAt(idx);
        WarmDerivedCaches(sim.State);
        return Commands.CommandResult.Ok;
    }

    public static double OverallDealershipFleetShare(Simulation sim) =>
        OverallFleetShare(sim.State, CitizenVehicleStatus.DealershipCar);

    public static double OverallRivalFleetShare(Simulation sim) =>
        OverallFleetShare(sim.State, CitizenVehicleStatus.RivalCar);

    internal static void TickDaily(Simulation sim, long dailyWagesPaid)
    {
        var city = sim.State.City;
        if (city.Districts.Count == 0)
        {
            return;
        }

        var rng = city.CityRandom;
        city.CumulativeLocalPayroll += Math.Max(0, dailyWagesPaid);

        // Process active marketing campaigns: charge daily cost, apply sentiment lift, retire expired runs.
        var activeAds = city.MutableCampaigns.Where(c => c.Active).ToList();
        if (activeAds.Count > 0)
        {
            long adSpend = activeAds.Sum(c => c.DailyCost);
            if (adSpend > 0)
            {
                sim.Pay(LedgerCategory.Advertising, adSpend,
                    $"Advertising ({activeAds.Count} active campaign{(activeAds.Count == 1 ? "" : "s")})");
            }

            foreach (var ad in activeAds)
            {
                var spec = CampaignSpec(ad.Kind);
                if (ad.Kind == MarketingCampaignKind.DistrictFlyers && city.FindDistrict(ad.TargetDistrictId) is { } targetDist)
                {
                    targetDist.Sentiment = Math.Clamp(targetDist.Sentiment + spec.DailySentiment, -1.0, 1.0);
                    foreach (var c in city.Citizens.Where(x => x.DistrictId == targetDist.Id))
                    {
                        c.DealershipSentiment = Math.Clamp(c.DealershipSentiment + spec.DailySentiment, -1.0, 1.0);
                    }
                }
                else if (ad.Kind == MarketingCampaignKind.HighwayBillboard && city.FindDistrict(city.HomeDistrictId) is { } homeDist)
                {
                    homeDist.Sentiment = Math.Clamp(homeDist.Sentiment + spec.DailySentiment, -1.0, 1.0);
                }
                else
                {
                    foreach (var d in city.Districts)
                    {
                        d.Sentiment = Math.Clamp(d.Sentiment + spec.DailySentiment, -1.0, 1.0);
                    }
                }
            }

            city.MutableCampaigns.RemoveAll(c => c.EndDay >= 0 && sim.Today >= c.EndDay);
            WarmDerivedCaches(sim.State);
        }

        bool weekend = sim.Calendar.DayOfWeekOf(sim.Today) is DayOfWeek.Saturday or DayOfWeek.Sunday;
        double confidence = sim.State.Rules.FreezeMarket ? 1.0 : sim.State.Market.ConsumerConfidence;
        double staffStimulus = Math.Clamp(sim.State.Staff.Count * 0.0004, 0.0, 0.004);

        foreach (var d in city.Districts)
        {
            double growthBias = (confidence - 0.995) * 0.002 + (d.Id == city.HomeDistrictId ? staffStimulus : staffStimulus * 0.35);
            double dailyDrift = rng.Range(-0.0008, 0.0012) + growthBias;
            int minPop = Math.Max(800, (int)(d.BaselinePopulation * 0.75));
            int maxPop = (int)(d.BaselinePopulation * 2.25);
            d.Population = Math.Clamp((int)Math.Round(d.Population * (1.0 + dailyDrift)), minPop, maxPop);
            d.EmploymentRate = Math.Clamp(d.EmploymentRate + (confidence - 1.0) * 0.004 + rng.Range(-0.0015, 0.0015), 0.82, 0.985);
            d.MedianIncome = Math.Max(12_000, d.MedianIncome + (long)Math.Round((confidence - 1.0) * 18 + rng.Range(-15, 22)));
        }

        var modelIds = sim.State.Catalog.Models.Where(m => m.FirstYear <= sim.Clock.CurrentDate.Year).Select(m => m.Id).ToList();
        var districtLookup = city.Districts.ToDictionary(d => d.Id, StringComparer.Ordinal);
        double storeRepBias = (sim.State.Reputation - 0.5) * 0.04;

        foreach (var c in city.Citizens)
        {
            if (c.VehicleStatus != CitizenVehicleStatus.NoCar)
            {
                double commuteScale = weekend ? 0.55 : rng.Range(0.80, 1.25);
                int driven = Math.Max(1, (int)Math.Round(c.CommuteMilesPerDay * commuteScale));
                c.VehicleMileage += driven;

                if (c.VehicleCondition > 10 && rng.Chance(driven / 1400.0))
                {
                    c.VehicleCondition = Math.Max(10, c.VehicleCondition - 1);
                }

                double wearPressure = (100 - c.VehicleCondition) / 100.0 * 0.0020 + (c.VehicleMileage > 130_000 ? 0.0012 : 0.0004);
                c.InMarketNeed = Math.Clamp(c.InMarketNeed + wearPressure, 0.0, 1.0);
            }
            else
            {
                c.InMarketNeed = Math.Clamp(c.InMarketNeed + (c.AnnualIncome >= 22_000 ? 0.0025 : 0.0012), 0.0, 1.0);
            }

            // Gentle daily drift toward district mood + store reputation.
            double dSentiment = districtLookup.TryGetValue(c.DistrictId, out var dist) ? dist.Sentiment : 0.0;
            c.DealershipSentiment = Math.Clamp(c.DealershipSentiment * 0.985 + (dSentiment * 0.6 + storeRepBias) * 0.015, -1.0, 1.0);

            // In-market citizens who didn't just visit your lot may buy from rival dealers or private sellers.
            if (c.InMarketNeed >= 0.70 && sim.Today - c.LastShoppedDay >= 4 && !c.HasActiveStoreLoan)
            {
                double rivalChance = c.CreditScore >= 560 ? 0.010 : 0.005;
                if (rng.Chance(rivalChance))
                {
                    bool boughtFromRival = rng.Chance(0.62);
                    c.VehicleStatus = boughtFromRival ? CitizenVehicleStatus.RivalCar : CitizenVehicleStatus.PrivateCar;
                    c.VehicleYear = Math.Max(1970, sim.Clock.CurrentDate.Year - rng.Range(1, 8));
                    c.VehicleModelId = modelIds.Count > 0 ? modelIds[rng.NextInt(modelIds.Count)] : c.VehicleModelId;
                    c.VehicleMileage = rng.Range(14_000, 68_000);
                    c.VehicleCondition = rng.Range(68, 93);
                    c.InMarketNeed = rng.Range(0.03, 0.14);
                    if (boughtFromRival)
                    {
                        city.CumulativeRivalSales++;
                    }
                }
            }
        }

        RecomputeDistrictAggregates(sim.State);
        RecordSnapshot(sim.State, dailyWagesPaid, EstimateOpenBaseline(sim.State) * 10.0);
    }

    internal static CityCitizen? PickShopperCitizen(Simulation sim, bool loanBuyer)
    {
        var city = sim.State.City;
        if (city.Citizens.Count == 0)
        {
            return null;
        }

        var onLotIds = sim.People.Values
            .Where(p => p.Customer is { CityCitizenId: > 0 })
            .Select(p => p.Customer!.CityCitizenId)
            .ToHashSet();

        bool MatchesBand(CityCitizen c) => loanBuyer
            ? !c.HasActiveStoreLoan && c.CreditScore is >= 380 and <= 660
            : c.CreditScore is >= 640 and <= 835;

        var candidates = city.Citizens
            .Where(c => !onLotIds.Contains(c.Id)
                && sim.Today - c.LastShoppedDay >= CitizenShopCooldownDays
                && MatchesBand(c))
            .ToList();

        if (candidates.Count == 0)
        {
            candidates = city.Citizens.Where(c => !onLotIds.Contains(c.Id) && MatchesBand(c)).ToList();
        }

        if (candidates.Count == 0)
        {
            candidates = city.Citizens.Where(MatchesBand).ToList();
        }

        if (candidates.Count == 0)
        {
            candidates = city.Citizens.ToList();
        }

        var rng = city.CityRandom;
        double totalWeight = 0;
        double[] weights = new double[candidates.Count];
        var districts = city.Districts.ToDictionary(d => d.Id, StringComparer.Ordinal);
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            double distFactor = districts.TryGetValue(c.DistrictId, out var d) ? 1.0 / (1.0 + d.DistanceKm * 0.08) : 1.0;
            double needFactor = 0.20 + Math.Pow(Math.Clamp(c.InMarketNeed, 0.05, 1.0), 1.6) * 2.2;
            double sentimentFactor = Math.Clamp(1.0 + c.DealershipSentiment * 0.45, 0.45, 1.55);
            double flyerBoost = city.CachedTargetedDistricts.Contains(c.DistrictId) ? 2.5 : 1.0;
            double w = distFactor * needFactor * sentimentFactor * flyerBoost;
            weights[i] = w;
            totalWeight += w;
        }

        double roll = rng.NextDouble() * Math.Max(1e-6, totalWeight);
        double acc = 0;
        CityCitizen picked = candidates[^1];
        for (int i = 0; i < candidates.Count; i++)
        {
            acc += weights[i];
            if (roll <= acc)
            {
                picked = candidates[i];
                break;
            }
        }

        picked.LastShoppedDay = sim.Today;
        return picked;
    }

    internal static void RecordDealershipSale(
        Simulation sim,
        int citizenId,
        int buyerPersonProfileId,
        string modelId,
        int carYear,
        int carMileage,
        int carCondition,
        long salePrice,
        bool isStoreLoan,
        double? loanApr)
    {
        var city = sim.State.City;
        if (city.Districts.Count == 0)
        {
            return;
        }

        var citizen = city.FindCitizen(citizenId) ?? city.FindCitizenByProfile(buyerPersonProfileId);
        if (citizen is null)
        {
            citizen = city.Citizens.FirstOrDefault(c => c.PersonProfileId == 0) ?? city.Citizens.FirstOrDefault();
        }

        long municipalTax = (long)Math.Round(Math.Max(0, salePrice) * CityState.SalesTaxRate);
        city.CumulativeMunicipalTax += municipalTax;
        city.CumulativeDealerSales++;

        if (citizen is not null)
        {
            if (buyerPersonProfileId > 0) citizen.PersonProfileId = buyerPersonProfileId;
            citizen.VehicleStatus = CitizenVehicleStatus.DealershipCar;
            citizen.VehicleModelId = modelId;
            citizen.VehicleYear = carYear;
            citizen.VehicleMileage = carMileage;
            citizen.VehicleCondition = carCondition;
            citizen.InMarketNeed = 0.04;
            citizen.HasActiveStoreLoan = isStoreLoan;

            bool predatoryApr = isStoreLoan && loanApr is { } aprVal && aprVal >= 1.00;
            double delta = predatoryApr ? -0.10 : 0.18;
            citizen.DealershipSentiment = Math.Clamp(citizen.DealershipSentiment + delta, -1.0, 1.0);

            if (city.FindDistrict(citizen.DistrictId) is { } district)
            {
                district.LocalTaxGenerated += municipalTax;
                district.DealerSalesCount++;
                district.Sentiment = Math.Clamp(district.Sentiment + (predatoryApr ? -0.01 : 0.015), -1.0, 1.0);
            }
        }

        RecomputeDistrictAggregates(sim.State);
    }

    internal static void RecordLoanPaidOff(Simulation sim, int buyerPersonProfileId)
    {
        if (sim.State.City.FindCitizenByProfile(buyerPersonProfileId) is { } citizen)
        {
            citizen.HasActiveStoreLoan = false;
            citizen.CreditScore = Math.Clamp(citizen.CreditScore + 18, 300, 850);
            citizen.DealershipSentiment = Math.Clamp(citizen.DealershipSentiment + 0.12, -1.0, 1.0);
        }
    }

    internal static void RecordLoanGrace(Simulation sim, int buyerPersonProfileId)
    {
        var city = sim.State.City;
        if (city.FindCitizenByProfile(buyerPersonProfileId) is { } citizen)
        {
            citizen.DealershipSentiment = Math.Clamp(citizen.DealershipSentiment + 0.15, -1.0, 1.0);
            if (city.FindDistrict(citizen.DistrictId) is { } district)
            {
                district.Sentiment = Math.Clamp(district.Sentiment + 0.015, -1.0, 1.0);
            }
            WarmDerivedCaches(sim.State);
        }
    }

    internal static void RecordLoanSoldOrForgiven(Simulation sim, int buyerPersonProfileId, bool forgiven)
    {
        var city = sim.State.City;
        if (city.FindCitizenByProfile(buyerPersonProfileId) is { } citizen)
        {
            citizen.HasActiveStoreLoan = false;
            if (forgiven)
            {
                citizen.DealershipSentiment = Math.Clamp(citizen.DealershipSentiment + 0.08, -1.0, 1.0);
            }
            WarmDerivedCaches(sim.State);
        }
    }

    internal static void RecordPredatoryOrDefaultImpact(Simulation sim, int buyerPersonProfileId, double? apr, bool repossessed)
    {
        var city = sim.State.City;
        if (city.Districts.Count == 0)
        {
            return;
        }

        bool predatory = apr is { } aprVal && aprVal >= StoreLoans.PredatoryAprThreshold;
        var citizen = city.FindCitizenByProfile(buyerPersonProfileId);
        if (citizen is not null)
        {
            int creditDrop = predatory ? (repossessed ? 42 : 20) : (repossessed ? 24 : 12);
            double sentimentDrop = predatory ? (repossessed ? 0.55 : 0.25) : (repossessed ? 0.30 : 0.12);
            citizen.CreditScore = Math.Clamp(citizen.CreditScore - creditDrop, 300, 850);
            citizen.DealershipSentiment = Math.Clamp(citizen.DealershipSentiment - sentimentDrop, -1.0, 1.0);
            if (repossessed)
            {
                citizen.HasActiveStoreLoan = false;
                citizen.VehicleStatus = CitizenVehicleStatus.NoCar;
                citizen.VehicleYear = 0;
                citizen.VehicleModelId = string.Empty;
                citizen.VehicleMileage = 0;
                citizen.VehicleCondition = 0;
                citizen.InMarketNeed = 0.72;
            }

            if (city.FindDistrict(citizen.DistrictId) is { } district)
            {
                if (predatory || repossessed)
                {
                    district.PredatoryIncidents++;
                    city.CumulativePredatoryFallouts++;
                }

                double ripple = predatory ? -0.055 : -0.02;
                district.Sentiment = Math.Clamp(district.Sentiment + ripple, -1.0, 1.0);
                foreach (var neighbor in city.Citizens.Where(c => c.DistrictId == district.Id && c.Id != citizen.Id))
                {
                    neighbor.DealershipSentiment = Math.Clamp(neighbor.DealershipSentiment + ripple * 0.45, -1.0, 1.0);
                }
            }
        }
        else if (predatory || repossessed)
        {
            city.CumulativePredatoryFallouts++;
        }

        RecomputeDistrictAggregates(sim.State);
    }

    internal static void RecordWalkout(Simulation sim, int citizenId, bool unhappy)
    {
        if (!unhappy || citizenId <= 0)
        {
            return;
        }

        if (sim.State.City.FindCitizen(citizenId) is { } citizen)
        {
            citizen.DealershipSentiment = Math.Clamp(citizen.DealershipSentiment - 0.06, -1.0, 1.0);
        }
    }

    internal static void RecordComebackOutcome(Simulation sim, bool paidByDealer, bool concealed = false)
    {
        var city = sim.State.City;
        if (city.FindDistrict(city.HomeDistrictId) is { } home)
        {
            double delta = concealed ? -0.045 : paidByDealer ? 0.015 : -0.030;
            home.Sentiment = Math.Clamp(home.Sentiment + delta, -1.0, 1.0);
        }
    }

    internal static void BackfillLegacy(SimState state, ContentDatabase content)
    {
        Initialize(state, content);
        var city = state.City;

        long retailTotal = state.Ledger.Disposals
            .Where(d => d.Kind == DisposalKind.Retail)
            .Sum(d => Math.Max(0, d.Price));
        int retailCount = state.Ledger.Disposals.Count(d => d.Kind == DisposalKind.Retail);
        long payrollTotal = state.Ledger.Entries
            .Where(e => e.Category == LedgerCategory.Wages && e.Amount < 0)
            .Sum(e => -e.Amount);

        long tax = (long)Math.Round(retailTotal * CityState.SalesTaxRate);
        city.CumulativeMunicipalTax = tax;
        city.CumulativeLocalPayroll = payrollTotal;
        city.CumulativeDealerSales = retailCount;
        if (city.FindDistrict(city.HomeDistrictId) is { } home)
        {
            home.LocalTaxGenerated = tax;
            home.DealerSalesCount = retailCount;
        }

        var dealersSlice = city.Citizens.Take(Math.Min(retailCount, city.Citizens.Count / 4)).ToList();
        foreach (var citizen in dealersSlice)
        {
            citizen.VehicleStatus = CitizenVehicleStatus.DealershipCar;
            citizen.DealershipSentiment = Math.Clamp(citizen.DealershipSentiment + 0.15, -1.0, 1.0);
        }

        RecomputeDistrictAggregates(state);
        city.MutableDailyHistory.Clear();
        RecordSnapshot(state, dailyWagesPaid: 0, dailyTraffic: EstimateOpenBaseline(state) * 10.0);
    }

    private static void RecomputeDistrictAggregates(SimState state)
    {
        var city = state.City;
        foreach (var d in city.Districts)
        {
            var local = city.Citizens.Where(c => c.DistrictId == d.Id).ToList();
            if (local.Count == 0) continue;

            int carOwners = local.Count(c => c.VehicleStatus != CitizenVehicleStatus.NoCar);
            int dealerCars = local.Count(c => c.VehicleStatus == CitizenVehicleStatus.DealershipCar);
            int rivalCars = local.Count(c => c.VehicleStatus == CitizenVehicleStatus.RivalCar);
            d.CarOwnershipRate = carOwners / (double)local.Count;
            d.DealershipFleetShare = dealerCars / (double)local.Count;
            d.RivalFleetShare = rivalCars / (double)local.Count;
            d.Sentiment = Math.Clamp(local.Average(c => c.DealershipSentiment), -1.0, 1.0);
        }

        WarmDerivedCaches(state);
    }

    internal static void WarmDerivedCaches(SimState state)
    {
        var city = state.City;
        double rawCorridor = 0;
        foreach (var d in city.Districts)
        {
            double popRatio = d.BaselinePopulation > 0 ? d.Population / (double)d.BaselinePopulation : 1.0;
            double proximity = 1.0 / (1.0 + d.DistanceKm * 0.06);
            rawCorridor += d.BaseTrafficPerHour * popRatio * (0.45 + 0.55 * d.CarOwnershipRate) * proximity;
        }

        city.CachedCorridorBase = rawCorridor > 0 ? rawCorridor : 220.0;
        city.CachedBaselineOpenTraffic = EstimateOpenBaseline(state);
        if (city.Citizens.Count > 0)
        {
            int inMkt = 0;
            double sentSum = 0;
            foreach (var c in city.Citizens)
            {
                if (c.InMarketNeed >= 0.60) inMkt++;
                sentSum += c.DealershipSentiment;
            }
            city.CachedInMarketShare = inMkt / (double)city.Citizens.Count;
            city.CachedAvgSentiment = sentSum / city.Citizens.Count;
        }
        else
        {
            city.CachedInMarketShare = 0.25;
            city.CachedAvgSentiment = 0.0;
        }

        double boostSum = 0.0;
        double moodSum = 0.0;
        city.CachedTargetedDistricts.Clear();
        foreach (var ad in city.Campaigns)
        {
            if (!ad.Active) continue;
            var spec = CampaignSpec(ad.Kind);
            boostSum += spec.ArrivalBoost;
            moodSum += spec.MoodBonus;
            if (ad.Kind == MarketingCampaignKind.DistrictFlyers && !string.IsNullOrEmpty(ad.TargetDistrictId))
            {
                city.CachedTargetedDistricts.Add(ad.TargetDistrictId);
            }
        }
        city.CachedCampaignArrivalBoost = Math.Clamp(1.0 + boostSum, 1.0, 1.65);
        city.CachedCampaignMoodBonus = Math.Clamp(moodSum, 0.0, 0.15);
    }

    private static void RecordSnapshot(SimState state, long dailyWagesPaid, double dailyTraffic)
    {
        var city = state.City;
        int day = (int)(state.Clock.Tick / SimTime.TicksPerDay);
        int totalPop = city.TotalPopulation;
        int inMarket = city.InMarketCount;
        double dealerSharePct = OverallFleetShare(state, CitizenVehicleStatus.DealershipCar) * 100.0;
        double rivalSharePct = OverallFleetShare(state, CitizenVehicleStatus.RivalCar) * 100.0;
        double avgCredit = city.Citizens.Count > 0 ? city.Citizens.Average(c => c.CreditScore) : 650.0;
        double avgSentimentPct = city.Citizens.Count > 0 ? city.Citizens.Average(c => c.DealershipSentiment) * 100.0 : 0.0;

        var snap = new CityDailySnapshot(
            day,
            totalPop,
            inMarket,
            (int)Math.Round(dailyTraffic),
            dealerSharePct,
            rivalSharePct,
            avgCredit,
            avgSentimentPct,
            city.CumulativeMunicipalTax,
            city.CumulativeLocalPayroll,
            state.Staff.Count,
            city.CumulativeDealerSales);

        var history = city.MutableDailyHistory;
        int existingIdx = history.FindIndex(s => s.DayIndex == day);
        if (existingIdx >= 0)
        {
            history[existingIdx] = snap;
        }
        else
        {
            history.Add(snap);
            if (history.Count > CityState.MaxHistoryDays)
            {
                history.RemoveRange(0, history.Count - CityState.MaxHistoryDays);
            }
        }
    }

    private static double OverallFleetShare(SimState state, CitizenVehicleStatus status)
    {
        var citizens = state.City.Citizens;
        if (citizens.Count == 0) return 0.0;
        return citizens.Count(c => c.VehicleStatus == status) / (double)citizens.Count;
    }

    private static double EstimateOpenBaseline(SimState state)
    {
        var city = state.City;
        if (city.Districts.Count == 0) return 220.0;

        double raw = 0;
        foreach (var d in city.Districts)
        {
            double proximity = 1.0 / (1.0 + d.DistanceKm * 0.06);
            raw += d.BaseTrafficPerHour * (0.45 + 0.55 * 0.88) * proximity;
        }

        return Math.Max(30.0, raw * 1.03);
    }

    private static double HourTrafficFactor(int hour) => hour switch
    {
        0 or 1 or 2 or 3 or 4 => 0.18,
        5 => 0.34,
        6 => 0.58,
        7 => 0.88,
        8 => 1.08,
        9 => 1.05,
        10 => 0.90,
        11 => 0.96,
        12 => 1.12,
        13 => 1.06,
        14 => 0.92,
        15 => 0.96,
        16 => 1.10,
        17 => 1.24,
        18 => 0.98,
        19 => 0.80,
        20 => 0.62,
        21 => 0.44,
        _ => 0.28,
    };
}
