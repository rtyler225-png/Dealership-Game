using System.Globalization;
using System.Text;
using DealershipTycoon.Sim.City;

namespace DealershipTycoon.Sim.Economy;

public sealed record CityKpiSummary
{
    public int TotalPopulation { get; init; }
    public int PopulationDelta { get; init; }
    public int InMarketCount { get; init; }
    public double InMarketPct { get; init; }
    public double CurrentTrafficPerHour { get; init; }
    public double TrafficVsBaselinePct { get; init; }
    public double DealershipFleetSharePct { get; init; }
    public double RivalFleetSharePct { get; init; }
    public long MunicipalTaxTotal { get; init; }
    public long LocalPayrollTotal { get; init; }
    public int JobsSupported { get; init; }
    public double AvgCreditScore { get; init; }
    public double AvgSentimentPct { get; init; }
}

public sealed record CityDistrictRow
{
    public string DistrictId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Archetype { get; init; } = string.Empty;
    public bool IsHomeDistrict { get; init; }
    public double DistanceKm { get; init; }
    public int Population { get; init; }
    public long MedianIncome { get; init; }
    public double EmploymentPct { get; init; }
    public double TrafficPerHour { get; init; }
    public int InMarketCount { get; init; }
    public double DealershipSharePct { get; init; }
    public double RivalSharePct { get; init; }
    public double SentimentPct { get; init; }
    public long TaxGenerated { get; init; }
    public int DealerSales { get; init; }
    public int PredatoryIncidents { get; init; }
}

public sealed record CityDemographicBucket(string Label, int Count, double SharePct, string Detail);

public sealed record CityDemographicsSummary
{
    public IReadOnlyList<CityDemographicBucket> AgeBrackets { get; init; } = [];
    public IReadOnlyList<CityDemographicBucket> CreditBands { get; init; } = [];
    public IReadOnlyList<CityDemographicBucket> IncomeTiers { get; init; } = [];
    public IReadOnlyList<BreakdownSlice> FleetSlices { get; init; } = [];
}

/// <summary>
/// Pure-C# aggregation of municipality demographics, road corridor traffic, local fleet share,
/// and municipal economic contribution for charts and spreadsheets.
/// </summary>
public static class CityAnalytics
{
    public static IReadOnlyList<CityDailySnapshot> BuildTimeline(Simulation sim, int? windowDays = null)
    {
        var history = sim.State.City.DailyHistory;
        if (history.Count == 0)
        {
            return [];
        }

        if (windowDays is not { } days || days >= history.Count)
        {
            return history;
        }

        return history.Skip(history.Count - days).ToList();
    }

    public static CityKpiSummary BuildKpis(Simulation sim, int? windowDays = null)
    {
        var city = sim.State.City;
        var timeline = BuildTimeline(sim, windowDays);
        int totalPop = city.TotalPopulation;
        int popDelta = timeline.Count >= 2 ? totalPop - timeline[0].TotalPopulation : 0;

        int citizenCount = Math.Max(1, city.Citizens.Count);
        int inMarket = city.InMarketCount;
        double inMarketPct = city.Citizens.Count > 0 ? inMarket * 100.0 / citizenCount : 0.0;

        double traffic = CitySystem.CurrentRoadTrafficPerHour(sim);
        double baseline = Math.Max(1.0, CitySystem.BaselineOpenHourTraffic(sim));
        double vsBase = (traffic / baseline - 1.0) * 100.0;

        double dealerShare = CitySystem.OverallDealershipFleetShare(sim) * 100.0;
        double rivalShare = CitySystem.OverallRivalFleetShare(sim) * 100.0;
        double avgCredit = city.Citizens.Count > 0 ? city.Citizens.Average(c => c.CreditScore) : 650.0;
        double avgSent = city.Citizens.Count > 0 ? city.Citizens.Average(c => c.DealershipSentiment) * 100.0 : 0.0;

        return new CityKpiSummary
        {
            TotalPopulation = totalPop,
            PopulationDelta = popDelta,
            InMarketCount = inMarket,
            InMarketPct = inMarketPct,
            CurrentTrafficPerHour = traffic,
            TrafficVsBaselinePct = vsBase,
            DealershipFleetSharePct = dealerShare,
            RivalFleetSharePct = rivalShare,
            MunicipalTaxTotal = city.CumulativeMunicipalTax,
            LocalPayrollTotal = city.CumulativeLocalPayroll,
            JobsSupported = sim.Staff.Count,
            AvgCreditScore = avgCredit,
            AvgSentimentPct = avgSent,
        };
    }

    public static IReadOnlyList<CityDistrictRow> BuildDistrictTable(Simulation sim)
    {
        var city = sim.State.City;
        double totalRaw = city.Districts.Sum(d =>
            d.BaseTrafficPerHour * (d.BaselinePopulation > 0 ? d.Population / (double)d.BaselinePopulation : 1.0)
            * (0.45 + 0.55 * d.CarOwnershipRate) / (1.0 + d.DistanceKm * 0.06));
        double liveTraffic = CitySystem.CurrentRoadTrafficPerHour(sim);

        return city.Districts.Select(d =>
        {
            var local = city.Citizens.Where(c => c.DistrictId == d.Id).ToList();
            int inMarket = local.Count(c => c.InMarketNeed >= 0.60);
            double dRaw = d.BaseTrafficPerHour * (d.BaselinePopulation > 0 ? d.Population / (double)d.BaselinePopulation : 1.0)
                * (0.45 + 0.55 * d.CarOwnershipRate) / (1.0 + d.DistanceKm * 0.06);
            double dTraffic = totalRaw > 0 ? liveTraffic * (dRaw / totalRaw) : 0;

            return new CityDistrictRow
            {
                DistrictId = d.Id,
                Name = d.Name,
                Archetype = d.Archetype,
                IsHomeDistrict = d.Id == city.HomeDistrictId,
                DistanceKm = d.DistanceKm,
                Population = d.Population,
                MedianIncome = d.MedianIncome,
                EmploymentPct = d.EmploymentRate * 100.0,
                TrafficPerHour = dTraffic,
                InMarketCount = inMarket,
                DealershipSharePct = d.DealershipFleetShare * 100.0,
                RivalSharePct = d.RivalFleetShare * 100.0,
                SentimentPct = d.Sentiment * 100.0,
                TaxGenerated = d.LocalTaxGenerated,
                DealerSales = d.DealerSalesCount,
                PredatoryIncidents = d.PredatoryIncidents,
            };
        }).ToList();
    }

    public static string DistrictsToTsv(IReadOnlyList<CityDistrictRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("District\tArchetype\tDistance (km)\tPopulation\tMedian Income\tEmployment %\tTraffic / hr\tIn-Market Cohort\tYour Fleet %\tRival Fleet %\tSentiment\tSales\tMunicipal Tax");
        foreach (var r in rows)
        {
            sb.Append(r.Name).Append('\t')
              .Append(r.Archetype).Append('\t')
              .Append(r.DistanceKm.ToString("0.0", CultureInfo.InvariantCulture)).Append('\t')
              .Append(r.Population.ToString(CultureInfo.InvariantCulture)).Append('\t')
              .Append(r.MedianIncome.ToString(CultureInfo.InvariantCulture)).Append('\t')
              .Append($"{r.EmploymentPct:0.0}%").Append('\t')
              .Append(r.TrafficPerHour.ToString("0", CultureInfo.InvariantCulture)).Append('\t')
              .Append(r.InMarketCount.ToString(CultureInfo.InvariantCulture)).Append('\t')
              .Append($"{r.DealershipSharePct:0.0}%").Append('\t')
              .Append($"{r.RivalSharePct:0.0}%").Append('\t')
              .Append($"{r.SentimentPct:+0;-0;0}").Append('\t')
              .Append(r.DealerSales.ToString(CultureInfo.InvariantCulture)).Append('\t')
              .Append(r.TaxGenerated.ToString(CultureInfo.InvariantCulture))
              .AppendLine();
        }
        return sb.ToString();
    }

    public static CityDemographicsSummary BuildDemographics(Simulation sim)
    {
        var citizens = sim.State.City.Citizens;
        int total = Math.Max(1, citizens.Count);
        int year = sim.Clock.CurrentDate.Year;

        CityDemographicBucket MakeBucket(string label, Func<CityCitizen, bool> pred, string detail = "")
        {
            int count = citizens.Count(pred);
            return new CityDemographicBucket(label, count, count * 100.0 / total, detail);
        }

        var ages = new[]
        {
            MakeBucket("18–29 yrs", c => c.AgeInYear(year) < 30),
            MakeBucket("30–39 yrs", c => c.AgeInYear(year) is >= 30 and < 40),
            MakeBucket("40–49 yrs", c => c.AgeInYear(year) is >= 40 and < 50),
            MakeBucket("50–59 yrs", c => c.AgeInYear(year) is >= 50 and < 60),
            MakeBucket("60+ yrs", c => c.AgeInYear(year) >= 60),
        };

        var credits = new[]
        {
            MakeBucket("Subprime (<580)", c => c.CreditScore < 580, "High loan risk"),
            MakeBucket("Near-prime (580–659)", c => c.CreditScore is >= 580 and < 660, "Store-loan tier"),
            MakeBucket("Prime (660–739)", c => c.CreditScore is >= 660 and < 740, "Cash / bank loan"),
            MakeBucket("Super-prime (740+)", c => c.CreditScore >= 740, "Top buyers"),
        };

        var incomes = new[]
        {
            MakeBucket("<$30k", c => c.AnnualIncome < 30_000),
            MakeBucket("$30k–50k", c => c.AnnualIncome is >= 30_000 and < 50_000),
            MakeBucket("$50k–75k", c => c.AnnualIncome is >= 50_000 and < 75_000),
            MakeBucket("$75k–100k", c => c.AnnualIncome is >= 75_000 and < 100_000),
            MakeBucket("$100k+", c => c.AnnualIncome >= 100_000),
        };

        BreakdownSlice FleetSlice(string label, CitizenVehicleStatus st, string colorKey)
        {
            int count = citizens.Count(c => c.VehicleStatus == st);
            return new BreakdownSlice(label, count, count * 100.0 / total, colorKey);
        }

        var fleet = new[]
        {
            FleetSlice("Your dealership", CitizenVehicleStatus.DealershipCar, "retail_cash"),
            FleetSlice("Rival dealers", CitizenVehicleStatus.RivalCar, "comebacks"),
            FleetSlice("Private fleet", CitizenVehicleStatus.PrivateCar, "retail_loan"),
            FleetSlice("No car / transit", CitizenVehicleStatus.NoCar, "bank"),
        }.Where(s => s.Amount > 0).ToList();

        return new CityDemographicsSummary
        {
            AgeBrackets = ages,
            CreditBands = credits,
            IncomeTiers = incomes,
            FleetSlices = fleet,
        };
    }
}
