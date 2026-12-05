using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim.Market;

/// <summary>
/// Which buyer a car suits, decided from how it left the factory: body, drive wheels, power for its weight, price
/// when new and fuel economy. A car shows exactly one, and it never changes as the car ages. The ids are the entries
/// of segments.json.
/// </summary>
public static class Demographics
{
    public const string Commuter = "commuter";
    public const string Family = "family";
    public const string Premium = "premium";
    public const string Sport = "sport";
    public const string Utility = "utility";
    public const string Offroad = "offroad";

    public static IReadOnlyList<string> All { get; } = [Commuter, Family, Premium, Sport, Utility, Offroad];

    /// <summary>Share of shoppers who came for one kind of car; the rest are open to anything.</summary>
    public const double ShoppersWithAWant = 0.7;

    /// <summary>How strongly today's demand changes who walks in: a 10% hotter market brings about a third more of them.</summary>
    private const double TrafficPerDemand = 3;

    /// <summary>How likely a shopper who wants something is to want this, against the other demographics.</summary>
    public static double BuyerWeight(MarketSegmentDef demographic, MarketState market) =>
        demographic.BuyerShare * Math.Pow(market.FindSegment(demographic.Id)?.RetailIndex ?? 1.0, TrafficPerDemand);

    /// <summary>The share of all shoppers walking in today who came for this kind of car.</summary>
    public static double ShareOfShoppers(ContentDatabase content, MarketState market, string demographicId)
    {
        double total = content.Segments.Sum(d => BuyerWeight(d, market));
        return content.Segments.TryGet(demographicId, out var demographic) && total > 0
            ? ShoppersWithAWant * BuyerWeight(demographic, market) / total
            : 0;
    }

    /// <summary>Horsepower per 1,000 lb of car from which a sedan or hatchback is a sports car.</summary>
    public const double SportPowerPerThousandLbs = 42;

    /// <summary>Sedans costing this much new are premium cars.</summary>
    public const int PremiumSedanMsrp = 15_500;

    /// <summary>A sedan under this price new, with at least <see cref="CommuterSedanMpg"/>, is a commuter's car.</summary>
    public const int CommuterSedanMsrp = 11_000;

    public const double CommuterSedanMpg = 22;

    /// <summary>A hatchback this expensive new is roomy enough to be bought as a family car.</summary>
    public const int FamilyHatchbackMsrp = 12_000;

    public static string Classify(string bodyType, DrivetrainKind drivetrain, int msrp, int horsepower, int curbWeightLbs, double mpg)
    {
        if (bodyType == "pickup")
        {
            return drivetrain == DrivetrainKind.FourWd ? Offroad : Utility;
        }

        if (horsepower * 1000.0 >= SportPowerPerThousandLbs * Math.Max(1, curbWeightLbs))
        {
            return Sport;
        }

        if (bodyType == "hatchback")
        {
            return msrp >= FamilyHatchbackMsrp ? Family : Commuter;
        }

        if (msrp >= PremiumSedanMsrp)
        {
            return Premium;
        }

        return msrp < CommuterSedanMsrp && mpg >= CommuterSedanMpg ? Commuter : Family;
    }

    /// <summary>For a car with no generated specification (hand-made content cars): body and price are all that's known.</summary>
    public static string ClassifyByPrice(string bodyType, int msrp) => bodyType switch
    {
        "pickup" => Utility,
        "hatchback" => Commuter,
        _ => msrp >= PremiumSedanMsrp ? Premium : msrp < CommuterSedanMsrp ? Commuter : Family,
    };

    public static string Of(ContentDatabase content, WorldCatalog? catalog, string modelId, int year, string modelYearSpecId)
    {
        if (catalog is not null)
        {
            var spec = !string.IsNullOrEmpty(modelYearSpecId)
                ? catalog.FindSpec(modelYearSpecId)
                : catalog.FindSpec(modelId, year);
            if (spec is not null && !string.IsNullOrEmpty(spec.MarketSegmentId))
            {
                return spec.MarketSegmentId;
            }
        }

        return content.CarModels.TryGet(modelId, out var legacy) ? ClassifyByPrice(legacy.BodyType, legacy.Msrp) : Commuter;
    }
}
