using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

/// <summary>
/// A scripted owner bids at auction, prices at guide, sends cars to the shop, and hires who is missing. The report
/// checks six months on the premade lots and compares pricing, stock sourcing, and lending at Regional.
/// It only runs when PLAYTHROUGH=1:
/// <c>$env:PLAYTHROUGH=1; dotnet test --filter PlaythroughReport --logger "console;verbosity=detailed"</c>.
/// </summary>
public class PlaythroughReport(ITestOutputHelper output)
{
    private const int Days = 48;
    private const int RegionalCareerMonths = 72;
    private const double DefaultBidPct = 1.10;
    private const double TestMarkup = 0.08;
    private static readonly double BidPct = Environment.GetEnvironmentVariable("BID_PCT") is { } bid
        ? double.Parse(bid, System.Globalization.CultureInfo.InvariantCulture)
        : DefaultBidPct;

    [Theory]
    [InlineData("used_lot_1985", 5UL)]
    [InlineData("route9_early", 5UL)]
    [InlineData("crossroads_mid", 5UL)]
    [InlineData("regional_late", 5UL)]
    [InlineData("regional_late", 3UL)]
    [InlineData("regional_late", 11UL)]
    public void An_owner_plays_six_months(string scenario, ulong seed)
    {
        RunPlaythrough(scenario, seed, months: 6, budgetAware: false);
    }

    [Theory]
    [InlineData(3UL, false)]
    [InlineData(3UL, true)]
    [InlineData(5UL, false)]
    [InlineData(5UL, true)]
    [InlineData(11UL, false)]
    [InlineData(11UL, true)]
    public void Regional_one_year_restocking_comparison(ulong seed, bool budgetAware)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware);
    }

    [Theory]
    [InlineData(3UL, false)]
    [InlineData(3UL, true)]
    [InlineData(5UL, false)]
    [InlineData(5UL, true)]
    [InlineData(11UL, false)]
    [InlineData(11UL, true)]
    public void Regional_one_year_store_loan_comparison(ulong seed, bool lending)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false, storeLoanApr: lending ? 0.24 : null);
    }

    [Theory]
    [InlineData(3UL, 30)]
    [InlineData(3UL, 35)]
    [InlineData(5UL, 30)]
    [InlineData(5UL, 35)]
    [InlineData(11UL, 30)]
    [InlineData(11UL, 35)]
    public void Regional_one_year_store_loan_down_payment(ulong seed, int downPercent)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false, storeLoanApr: 0.24, downPercent: downPercent);
    }

    [Theory]
    [InlineData(3UL)]
    [InlineData(5UL)]
    [InlineData(11UL)]
    public void Regional_one_year_selling_store_loan_notes(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, sellNotes: true);
    }

    [Theory]
    [InlineData(3UL, false)]
    [InlineData(3UL, true)]
    [InlineData(5UL, false)]
    [InlineData(5UL, true)]
    [InlineData(11UL, false)]
    [InlineData(11UL, true)]
    public void Regional_one_year_factory_restocking(ulong seed, bool factoryOrders)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false, factoryOrders: factoryOrders);
    }

    [Theory]
    [InlineData(3UL)]
    [InlineData(5UL)]
    [InlineData(11UL)]
    public void Regional_one_year_factory_restocking_with_store_loans(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true);
    }

    [Theory]
    [InlineData(3UL, 0)]
    [InlineData(3UL, 8)]
    [InlineData(3UL, 16)]
    [InlineData(5UL, 0)]
    [InlineData(5UL, 8)]
    [InlineData(5UL, 16)]
    [InlineData(11UL, 0)]
    [InlineData(11UL, 8)]
    [InlineData(11UL, 16)]
    public void Regional_one_year_pricing_comparison(ulong seed, int markupPercent)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false, markup: markupPercent / 100.0);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_six_year_growth_validation(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_held_stock_inspection_priority(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            auctionBid: DefaultBidPct, inspections: InspectionPolicy.Filter | InspectionPolicy.HeldFirst);
    }

    [Flags]
    public enum InspectionPolicy { Original = 0, Filter = 1, HeldFirst = 2 }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_held_stock_factory_only(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct,
            inspections: InspectionPolicy.Filter | InspectionPolicy.HeldFirst);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_held_stock_lending_only(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, auctionBid: DefaultBidPct,
            inspections: InspectionPolicy.Filter | InspectionPolicy.HeldFirst);
    }

    [Theory]
    [InlineData(17UL, InspectionPolicy.Filter)]
    [InlineData(29UL, InspectionPolicy.Filter)]
    [InlineData(47UL, InspectionPolicy.Filter)]
    [InlineData(17UL, InspectionPolicy.HeldFirst)]
    [InlineData(29UL, InspectionPolicy.HeldFirst)]
    [InlineData(47UL, InspectionPolicy.HeldFirst)]
    public void Regional_inspection_selection_comparison(ulong seed, InspectionPolicy policy)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            auctionBid: DefaultBidPct, inspections: policy);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_six_year_factory_restocking_with_store_loans(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_six_year_factory_restocking_without_store_loans(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_six_year_store_loans_with_auction_only(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, auctionBid: DefaultBidPct);
    }

    [Theory]
    [InlineData(3UL, 105)]
    [InlineData(3UL, 110)]
    [InlineData(3UL, 120)]
    [InlineData(5UL, 105)]
    [InlineData(5UL, 110)]
    [InlineData(5UL, 120)]
    [InlineData(11UL, 105)]
    [InlineData(11UL, 110)]
    [InlineData(11UL, 120)]
    public void Regional_one_year_auction_bid_comparison(ulong seed, int bidPercent)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false, auctionBid: bidPercent / 100.0);
    }

    [Theory]
    [InlineData(17UL, 12)]
    [InlineData(17UL, 24)]
    [InlineData(17UL, 48)]
    [InlineData(29UL, 12)]
    [InlineData(29UL, 24)]
    [InlineData(29UL, 48)]
    [InlineData(47UL, 12)]
    [InlineData(47UL, 24)]
    [InlineData(47UL, 48)]
    public void Regional_two_year_factory_stock_target_comparison(ulong seed, int target)
    {
        RunPlaythrough("regional_late", seed, months: 24, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct, factoryStockTarget: target);
    }

    [Theory]
    [InlineData(17UL, 12)]
    [InlineData(17UL, 24)]
    [InlineData(17UL, 36)]
    [InlineData(29UL, 12)]
    [InlineData(29UL, 24)]
    [InlineData(29UL, 36)]
    [InlineData(47UL, 12)]
    [InlineData(47UL, 24)]
    [InlineData(47UL, 36)]
    public void Regional_two_year_store_loan_apr_comparison(ulong seed, int aprPercent)
    {
        RunPlaythrough("regional_late", seed, months: 24, budgetAware: false,
            storeLoanApr: aprPercent / 100.0, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct);
    }

    [Theory]
    [InlineData(17UL, null)]
    [InlineData(17UL, MarketingCampaignKind.HighwayBillboard)]
    [InlineData(17UL, MarketingCampaignKind.RadioNewspaper)]
    [InlineData(29UL, null)]
    [InlineData(29UL, MarketingCampaignKind.HighwayBillboard)]
    [InlineData(29UL, MarketingCampaignKind.RadioNewspaper)]
    [InlineData(47UL, null)]
    [InlineData(47UL, MarketingCampaignKind.HighwayBillboard)]
    [InlineData(47UL, MarketingCampaignKind.RadioNewspaper)]
    public void Regional_one_year_continuous_advertising_comparison(ulong seed, MarketingCampaignKind? campaign)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct, campaigns: campaign is { } kind ? [kind] : []);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_one_year_both_ads_without_lending(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct,
            campaigns: [MarketingCampaignKind.HighwayBillboard, MarketingCampaignKind.RadioNewspaper]);
    }

    [Theory]
    [InlineData(17UL, MarketingCampaignKind.HighwayBillboard)]
    [InlineData(17UL, MarketingCampaignKind.RadioNewspaper)]
    [InlineData(29UL, MarketingCampaignKind.HighwayBillboard)]
    [InlineData(29UL, MarketingCampaignKind.RadioNewspaper)]
    [InlineData(47UL, MarketingCampaignKind.HighwayBillboard)]
    [InlineData(47UL, MarketingCampaignKind.RadioNewspaper)]
    public void Regional_one_year_single_ad_with_lending(ulong seed, MarketingCampaignKind campaign)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct,
            campaigns: [campaign]);
    }

    [Theory]
    [InlineData(17UL, null)]
    [InlineData(17UL, 0)]
    [InlineData(17UL, 6)]
    [InlineData(29UL, null)]
    [InlineData(29UL, 0)]
    [InlineData(29UL, 6)]
    [InlineData(47UL, null)]
    [InlineData(47UL, 0)]
    [InlineData(47UL, 6)]
    public void Regional_one_year_advertising_with_factory_and_lending(ulong seed, int? monthsBeforeAdvertising)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct,
            monthsBeforeAdvertising: monthsBeforeAdvertising ?? 0,
            campaigns: monthsBeforeAdvertising is not null ? [MarketingCampaignKind.HighwayBillboard, MarketingCampaignKind.RadioNewspaper] : []);
    }

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_six_year_delayed_advertising_with_factory_and_lending(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct,
            monthsBeforeAdvertising: 6, campaigns: [MarketingCampaignKind.HighwayBillboard, MarketingCampaignKind.RadioNewspaper]);
    }

    [Theory]
    [InlineData(17UL, null)]
    [InlineData(17UL, 0)]
    [InlineData(17UL, 6)]
    [InlineData(29UL, null)]
    [InlineData(29UL, 0)]
    [InlineData(29UL, 6)]
    [InlineData(47UL, null)]
    [InlineData(47UL, 0)]
    [InlineData(47UL, 6)]
    public void Regional_held_stock_ad_timing(ulong seed, int? monthsBeforeAdvertising)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct,
            inspections: InspectionPolicy.Filter | InspectionPolicy.HeldFirst,
            monthsBeforeAdvertising: monthsBeforeAdvertising ?? 0,
            campaigns: monthsBeforeAdvertising is null ? [] : [MarketingCampaignKind.HighwayBillboard, MarketingCampaignKind.RadioNewspaper]);
    }

    [Theory]
    [InlineData(17UL, null)]
    [InlineData(17UL, ReconPreset.QuickFlip)]
    [InlineData(17UL, ReconPreset.QualityBulletproof)]
    [InlineData(29UL, null)]
    [InlineData(29UL, ReconPreset.QuickFlip)]
    [InlineData(29UL, ReconPreset.QualityBulletproof)]
    [InlineData(47UL, null)]
    [InlineData(47UL, ReconPreset.QuickFlip)]
    [InlineData(47UL, ReconPreset.QualityBulletproof)]
    public void Regional_one_year_recon_policy_comparison(ulong seed, ReconPreset? preset)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct, reconPreset: preset);
    }

    [Theory]
    [InlineData(17UL, null)]
    [InlineData(17UL, 10)]
    [InlineData(17UL, 25)]
    [InlineData(29UL, null)]
    [InlineData(29UL, 10)]
    [InlineData(29UL, 25)]
    [InlineData(47UL, null)]
    [InlineData(47UL, 10)]
    [InlineData(47UL, 25)]
    public void Regional_one_year_recon_cutoff_comparison(ulong seed, int? skipOverPercent)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct, skipReconOverPercent: skipOverPercent);
    }

    [Theory]
    [InlineData(17UL, 0)]
    [InlineData(17UL, 25)]
    [InlineData(29UL, 0)]
    [InlineData(29UL, 25)]
    [InlineData(47UL, 0)]
    [InlineData(47UL, 25)]
    public void Regional_one_year_selective_recon(ulong seed, int minReturnPercent)
    {
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct, minFlaggedRepairReturnPercent: minReturnPercent);
    }

    [Theory]
    [InlineData(17UL, 0)]
    [InlineData(17UL, 50)]
    [InlineData(29UL, 0)]
    [InlineData(29UL, 50)]
    [InlineData(47UL, 0)]
    [InlineData(47UL, 50)]
    public void Regional_one_year_ad_overlap(ulong seed, int overlapPercent)
    {
        var billboard = MarketingCampaignKind.HighwayBillboard;
        var radio = MarketingCampaignKind.RadioNewspaper;
        double boost = CitySystem.CampaignSpec(billboard).ArrivalBoost * (1 - overlapPercent / 100.0)
            + CitySystem.CampaignSpec(radio).ArrivalBoost;
        RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct,
            experimentalAdMultiplier: 1 + boost, campaigns: [billboard, radio]);
    }

    [Theory]
    [InlineData(101UL)]
    [InlineData(102UL)]
    [InlineData(103UL)]
    [InlineData(104UL)]
    [InlineData(105UL)]
    [InlineData(106UL)]
    [InlineData(107UL)]
    [InlineData(108UL)]
    public void Regional_six_month_opening_comparison(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: 6, budgetAware: false, auctionBid: DefaultBidPct);
        RunPlaythrough("regional_late", seed, months: 6, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct,
            campaigns: [MarketingCampaignKind.HighwayBillboard, MarketingCampaignKind.RadioNewspaper]);
    }

    // Replay the fastest combined openings with one decision removed at a time.
    [Theory]
    [InlineData(105UL)]
    [InlineData(106UL)]
    [InlineData(107UL)]
    public void Regional_six_month_opening_without_each_strategy(ulong seed)
    {
        MarketingCampaignKind[] ads = [MarketingCampaignKind.HighwayBillboard, MarketingCampaignKind.RadioNewspaper];
        RunPlaythrough("regional_late", seed, months: 6, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, auctionBid: DefaultBidPct, campaigns: ads);
        RunPlaythrough("regional_late", seed, months: 6, budgetAware: false,
            factoryOrders: true, auctionBid: DefaultBidPct, campaigns: ads);
        RunPlaythrough("regional_late", seed, months: 6, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct);
    }

    public static TheoryData<ulong> AdvertisingSeeds => new()
        { 101UL, 102UL, 103UL, 104UL, 105UL, 106UL, 107UL, 108UL, 17UL, 29UL, 47UL };

    [Theory]
    [MemberData(nameof(AdvertisingSeeds))]
    public void Regional_ad_ramp(ulong seed) =>
        CompareAdReach(seed, InspectionPolicy.Original, 0, 3);

    [Theory]
    [MemberData(nameof(AdvertisingSeeds))]
    public void Regional_held_stock_ad_ramp(ulong seed) =>
        CompareAdReach(seed, InspectionPolicy.Filter | InspectionPolicy.HeldFirst, 0, 3);

    [Theory]
    [MemberData(nameof(AdvertisingSeeds))]
    public void Regional_held_stock_six_month_reach(ulong seed) =>
        CompareAdReach(seed, InspectionPolicy.Filter | InspectionPolicy.HeldFirst, 6);

    [Theory]
    [InlineData(17UL)]
    [InlineData(29UL)]
    [InlineData(47UL)]
    public void Regional_six_year_gradual_reach(ulong seed)
    {
        RunPlaythrough("regional_late", seed, months: RegionalCareerMonths, budgetAware: false,
            storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct,
            inspections: InspectionPolicy.Filter | InspectionPolicy.HeldFirst, adRampMonths: 6,
            campaigns: [MarketingCampaignKind.HighwayBillboard, MarketingCampaignKind.RadioNewspaper]);
    }

    // Separate from the seeds used to choose the six-month schedule.
    public static TheoryData<ulong> AdvertisingHoldoutSeeds => new()
        { 201UL, 202UL, 203UL, 204UL, 205UL, 206UL, 207UL, 208UL, 209UL, 210UL, 211UL, 212UL };

    [Theory]
    [MemberData(nameof(AdvertisingHoldoutSeeds))]
    public void Regional_advertising_holdout(ulong seed) =>
        CompareAdReach(seed, InspectionPolicy.Filter | InspectionPolicy.HeldFirst, 0, 6);

    private void CompareAdReach(ulong seed, InspectionPolicy inspections, params int[] schedules)
    {
        foreach (int rampMonths in schedules)
            RunPlaythrough("regional_late", seed, months: 12, budgetAware: false,
                storeLoanApr: 0.24, downPercent: 35, factoryOrders: true, auctionBid: DefaultBidPct,
                inspections: inspections, adRampMonths: rampMonths,
                campaigns: [MarketingCampaignKind.HighwayBillboard, MarketingCampaignKind.RadioNewspaper]);
    }

    private void RunPlaythrough(string scenario, ulong seed, int months, bool budgetAware,
        double? storeLoanApr = null, int downPercent = 20, bool sellNotes = false, bool factoryOrders = false,
        double? markup = null, double? auctionBid = null, int? factoryStockTarget = null, int monthsBeforeAdvertising = 0,
        ReconPreset? reconPreset = null, int? skipReconOverPercent = null, int? minFlaggedRepairReturnPercent = null,
        double? experimentalAdMultiplier = null, int adRampMonths = 0, InspectionPolicy inspections = InspectionPolicy.Original,
        params MarketingCampaignKind[] campaigns)
    {
        if (Environment.GetEnvironmentVariable("PLAYTHROUGH") != "1") return;
        var sim = PlayableScenarios.Create(TestContent.Database, scenario, seed);
        int daysPerMonth = sim.Calendar.DaysPerMonth;
        if (markup is double pricePolicy)
            Assert.True(new SetDefaultMarkupCommand(pricePolicy).Execute(sim).Succeeded);
        if (reconPreset is not null || skipReconOverPercent is not null)
        {
            foreach (var rule in sim.State.ReconPolicies.Rules)
            {
                double cutoff = skipReconOverPercent is int percent ? percent / 100.0 : rule.AutoCutoffMaxPctOfRetail;
                Assert.True(new SetReconPolicyCommand(rule.Band, reconPreset ?? rule.Preset,
                    skipReconOverPercent is not null || rule.EnableAutoCutoff, cutoff).Execute(sim).Succeeded);
            }
        }
        if (storeLoanApr is double apr)
        {
            Assert.True(new SetLendingPolicyCommand(true, CreditGrade.Fair, downPercent).Execute(sim).Succeeded);
            Assert.True(new SetStoreLoanAprCommand(apr).Execute(sim).Succeeded);
        }
        var refused = new SortedDictionary<string, int>();
        var firstReason = new Dictionary<string, string>();
        // Starting stock and the initial auction already exist at the opening balance.
        sim.DrainEvents([]);
        var events = new List<SimEvent>();
        var leftReasons = new SortedDictionary<string, int>();
        int sold = 0, bought = 0, ordered = 0, quits = 0, reconditioned = 0, skippedRepairs = 0;
        int approvedFlaggedRepairs = 0, removedRepairItems = 0;
        int factoryTarget = factoryStockTarget ?? (factoryOrders ? sim.Cars.Values.Count(car => car.IsFactoryNew) : 0);
        int factorySaleDayTotal = 0, peakFactorySaleStock = 0;
        long soldProfit = 0, startEquity = Equity(sim);
        long previousYearEquity = startEquity;
        long previousYearNetWorth = DealershipAnalytics.BuildBalanceSheet(sim).NetWorth;
        int previousYearSales = 0;
        int yearArrivals = 0, yearStock = 0, yearTrades = 0, previousYearPurchases = 0;
        var inventory = months == RegionalCareerMonths ? new InventoryReport() : null;
        long previousYearProfit = 0;
        double yearConfidence = 0;
        long lowestClosingCash = sim.Ledger.Cash;
        long peakClosingFloorplan = sim.Ledger.FloorplanBalance;
        double bid = auctionBid ?? BidPct;
        string strategy = $"auction bid {bid:P0} of wholesale";
        if (budgetAware) strategy += ", buy within shopper budgets";
        if (inspections.HasFlag(InspectionPolicy.Filter)) strategy += ", skip queued or unhelpful inspections";
        if (inspections.HasFlag(InspectionPolicy.HeldFirst)) strategy += ", inspect oldest held cars first";
        if (factoryOrders) strategy += $", replenish up to {factoryTarget} new cars";
        strategy += reconPreset is { } repairPolicy ? $", recon {repairPolicy} in all bands" : ", default recon by price band";
        if (skipReconOverPercent is int limit) strategy += $", skip repair estimates above {limit}% of retail guide";
        if (minFlaggedRepairReturnPercent is int minReturn) strategy += $", trim flagged plans below {minReturn}% projected return";
        if (experimentalAdMultiplier is double factor) strategy += $", experimental ad lift {factor - 1:P1}";
        if (adRampMonths > 0) strategy += $", experimental linear ad ramp over {adRampMonths} months";
        foreach (var advertising in campaigns)
            strategy += $", {CitySystem.CampaignSpec(advertising).Name} from month {monthsBeforeAdvertising + 1}";
        string lendingPolicy = storeLoanApr is double rate ? $"Fair credit or better, {downPercent}% down, {rate:P0} APR" : "store lending off";
        if (sellNotes) lendingPolicy += ", sell open notes the next morning";
        output.WriteLine($"== {scenario} seed {seed}, {months} months, {strategy}, {lendingPolicy}, {(markup ?? TestMarkup):P0} markup: cash {sim.Ledger.Cash:N0}, {sim.Cars.Count} cars, {sim.Staff.Count} staff, {sim.SaleSpaces} sale spaces");
        output.WriteLine($"  opening: equity {startEquity:N0}, Analytics net worth {previousYearNetWorth:N0}");

        void Do(ISimCommand command)
        {
            var result = command.Execute(sim);
            if (result.Succeeded && command is SetReconPartTierCommand { Tier: RepairTier.Skip }) removedRepairItems++;
            if (result.Succeeded && command is ApproveReconPlanCommand) approvedFlaggedRepairs++;
            if (!result.Succeeded)
            {
                string name = command.GetType().Name;
                refused[name] = refused.GetValueOrDefault(name) + 1;
                firstReason.TryAdd(name, result.Error ?? "?");
            }
        }

        for (int day = 0; day < months * daysPerMonth; day++)
        {
            if (day == monthsBeforeAdvertising * daysPerMonth)
            {
                foreach (var advertising in campaigns)
                    Assert.True(new StartCampaignCommand(advertising).Execute(sim).Succeeded);
            }
            if (sellNotes)
            {
                foreach (var loan in sim.Loans.Where(l => l.Status == LoanStatus.Open && l.Owed > 0))
                    Assert.True(new SellLoanCommand(loan.Id).Execute(sim).Succeeded);
            }
            if (factoryOrders && sim.Calendar.IsAuctionDay(sim.Today))
                OrderFactoryStock(sim, factoryTarget, Do);
            OwnerTurn(sim, Do, AllRoles, budgetAware, bidPct: bid, markup: markup ?? TestMarkup,
                skipFlaggedRepairs: skipReconOverPercent is not null, minFlaggedRepairReturnPercent: minFlaggedRepairReturnPercent,
                inventory: inventory, inspections: inspections);
            double? dailyAdMultiplier = experimentalAdMultiplier;
            int campaignDay = day - monthsBeforeAdvertising * daysPerMonth + 1;
            if (adRampMonths > 0 && campaignDay > 0)
            {
                double reach = Math.Min(1.0, campaignDay / (double)(adRampMonths * daysPerMonth));
                dailyAdMultiplier = 1 + reach * campaigns.Sum(kind => CitySystem.CampaignSpec(kind).ArrivalBoost);
            }
            events.Clear();
            for (int tick = 0; tick < SimTime.TicksPerDay; tick++)
            {
                // The city rebuilds its cache after sales and at day boundaries. Only the
                // ad experiments replace the arrival factor, leaving fees and mood intact.
                if (dailyAdMultiplier is double multiplier)
                    sim.State.City.CachedCampaignArrivalBoost = multiplier;
                if (inventory is not null && sim.Clock.Tick % SimTime.TicksPerHour == 0 && sim.IsStoreOpen)
                    inventory.Sample(sim);
                sim.Tick();
                sim.DrainEvents(events);
            }

            foreach (var e in events)
            {
                switch (e)
                {
                    case CustomerArrived: yearArrivals++; break;
                    case CarAcquired { How: "trade-in" }: yearTrades++; break;
                    case CarSold s: sold++; soldProfit += s.Profit; break;
                    case AuctionWon: bought++; break;
                    case CarAcquired { How: "factory delivery" }: ordered++; break;
                    case ReconFinished: reconditioned++; break;
                    case BulkActionFinished { Action: BulkAction.SkipRepairs } skip: skippedRepairs += skip.Done; break;
                    case StaffLeft { Quit: true }: quits++; break;
                    case CustomerLeft { Bought: false } left: leftReasons[left.Reason] = leftReasons.GetValueOrDefault(left.Reason) + 1; break;
                    case WentBankrupt: output.WriteLine($"  Day {sim.Today}: BANKRUPT"); break;
                }
            }

            AssertSane(sim, scenario, day);
            lowestClosingCash = Math.Min(lowestClosingCash, sim.Ledger.Cash);
            peakClosingFloorplan = Math.Max(peakClosingFloorplan, sim.Ledger.FloorplanBalance);
            if (factoryStockTarget is not null)
            {
                int newCarsForSale = sim.Cars.Values.Count(car => car.IsFactoryNew && sim.IsForSale(car));
                factorySaleDayTotal += newCarsForSale;
                peakFactorySaleStock = Math.Max(peakFactorySaleStock, newCarsForSale);
            }
            int daysPlayed = day + 1;
            int daysPerYear = 12 * daysPerMonth;
            if (months == RegionalCareerMonths)
            {
                yearStock += sim.Cars.Values.Count(car => sim.IsForSale(car));
                yearConfidence += sim.State.Market.ConsumerConfidence;
            }
            if (months == RegionalCareerMonths && daysPlayed % daysPerYear == 0)
            {
                long equity = Equity(sim);
                long gain = equity - previousYearEquity;
                long netWorth = DealershipAnalytics.BuildBalanceSheet(sim).NetWorth;
                long netWorthGain = netWorth - previousYearNetWorth;
                string financing = storeLoanApr is null ? "" : $", {sim.Loans.Sum(loan => loan.Owed):N0} receivable";
                output.WriteLine($"  year {daysPlayed / (12 * daysPerMonth)}: equity {equity:N0}, gain {gain:N0} ({gain / (double)previousYearEquity:P1}), {sold - previousYearSales} sold, cash {sim.Ledger.Cash:N0}{financing}");
                output.WriteLine($"    Analytics net worth {netWorth:N0}, gain {netWorthGain:N0} ({netWorthGain / (double)previousYearNetWorth:P1})");
                int yearSales = sold - previousYearSales;
                output.WriteLine($"    {yearArrivals} arrivals, {yearSales / (double)Math.Max(1, yearArrivals):P2} sales per arrival, "
                    + $"{yearStock / (double)daysPerYear:F1} cars for sale at close on average, "
                    + $"{bought - previousYearPurchases} auction wins, {yearTrades} trade-ins, "
                    + $"{(soldProfit - previousYearProfit) / Math.Max(1, yearSales):N0} average sale profit, "
                    + $"{yearConfidence / daysPerYear:F3} average consumer confidence");
                yearArrivals = yearStock = yearTrades = 0;
                output.WriteLine(inventory!.Summary());
                inventory = new InventoryReport();
                yearConfidence = 0;
                previousYearPurchases = bought;
                previousYearProfit = soldProfit;
                previousYearEquity = equity;
                previousYearNetWorth = netWorth;
                previousYearSales = sold;
            }

            if (daysPlayed % daysPerMonth == 0 && (months != RegionalCareerMonths || daysPlayed == 6 * daysPerMonth))
            {
                int onSale = sim.Cars.Values.Count(c => c.Status == CarStatus.OnStall);
                output.WriteLine($"  day {day + 1,2}: cash {sim.Ledger.Cash,9:N0}  equity {Equity(sim),9:N0}  cars {sim.Cars.Count,3} ({onSale} on sale)  staff {sim.Staff.Count}  sold {sold}  bought {bought}");
                output.WriteLine($"    Analytics net worth {DealershipAnalytics.BuildBalanceSheet(sim).NetWorth:N0}");
            }

            if (sim.State.Rules.Bankrupt) break;
        }

        long endEquity = Equity(sim);
        double growth = (endEquity - startEquity) / (double)startEquity;
        output.WriteLine($"  result: equity {startEquity:N0} -> {endEquity:N0} ({growth:P1} growth), {sold} sold (avg profit {(sold == 0 ? 0 : soldProfit / sold):N0}), {bought} bought, {quits} quits");
        output.WriteLine($"  cash: ending {sim.Ledger.Cash:N0}, lowest close {lowestClosingCash:N0}");
        output.WriteLine($"  sourcing: {bought} auction wins, {ordered} factory deliveries, peak closing floorplan {peakClosingFloorplan:N0}");
        long reconSpend = -sim.Ledger.Entries.Where(entry => entry.Category == LedgerCategory.Recon).Sum(entry => entry.Amount);
        long comebackSpend = -sim.Ledger.Entries.Where(entry => entry.Category == LedgerCategory.Comebacks).Sum(entry => entry.Amount);
        output.WriteLine($"  repairs: {reconditioned} recon jobs completed, {reconSpend:N0} net recon cash cost, {comebackSpend:N0} comeback cash cost");
        if (skipReconOverPercent is not null || minFlaggedRepairReturnPercent is not null)
            output.WriteLine($"  repairs skipped at approval: {skippedRepairs}");
        if (minFlaggedRepairReturnPercent is not null)
        {
            Assert.True(approvedFlaggedRepairs + skippedRepairs > 0);
            output.WriteLine($"  flagged plans approved: {approvedFlaggedRepairs}, parts removed from flagged plans: {removedRepairItems}");
        }
        if (factoryStockTarget is not null)
            output.WriteLine($"  new cars for sale: average {factorySaleDayTotal / (double)(months * daysPerMonth):F1}, peak {peakFactorySaleStock}");
        if (factoryOrders) Assert.True(ordered > 0);
        if (campaigns.Length > 0)
        {
            long spend = -sim.Ledger.Entries.Where(entry => entry.Category == LedgerCategory.Advertising).Sum(entry => entry.Amount);
            Assert.Equal((months - monthsBeforeAdvertising) * daysPerMonth * campaigns.Sum(kind => CitySystem.CampaignSpec(kind).DailyCost), spend);
        }
        if (storeLoanApr is not null)
        {
            var loans = sim.Loans;
            Assert.NotEmpty(loans);
            output.WriteLine($"  store loans: {loans.Count} written, {loans.Count(l => l.Status == LoanStatus.PaidOff)} paid off, "
                + $"{loans.Count(l => l.Status == LoanStatus.Repossessed)} repossessed, {loans.Count(l => l.Status == LoanStatus.Lost)} lost, "
                + $"{loans.Count(l => l.Status == LoanStatus.Sold)} notes sold, {loans.Sum(l => l.Owed):N0} receivable after {months} months");
            long defaultWriteOffs = -sim.Ledger.Disposals.Where(d => d.Kind == DisposalKind.WriteOff && !d.IsNoteSale).Sum(d => d.Profit);
            output.WriteLine($"  store loan default write-offs: {defaultWriteOffs:N0} net of recovered cars");
            if (sellNotes)
            {
                var sales = sim.Ledger.Disposals.Where(d => d.IsNoteSale).ToList();
                Assert.NotEmpty(sales);
                Assert.Equal(loans.Count(l => l.Status == LoanStatus.Sold), sales.Count);
                output.WriteLine($"  note sales: {sales.Sum(s => s.Price):N0} cash received, {-sales.Sum(s => s.Profit):N0} charged against book profit");
            }
        }
        int walked = leftReasons.Values.Sum();
        output.WriteLine($"  {sold} bought, {walked} left without buying ({(sold + walked == 0 ? 0 : 100.0 * sold / (sold + walked)):0}% bought). Why the rest left: " + (leftReasons.Count == 0 ? "none recorded" : string.Join(", ", leftReasons.OrderByDescending(p => p.Value).Take(6).Select(p => $"{p.Key} {100.0 * p.Value / walked:0}%"))));
        output.WriteLine("  idle staff: " + string.Join(", ", sim.Staff.GroupBy(s => s.Role).Select(g => $"{g.Key} x{g.Count()} (sold {g.Sum(s => s.CarsSold)}, repaired {g.Sum(s => s.CarsRepaired)}, moved {g.Sum(s => s.CarsMoved)})")));
        output.WriteLine("  money by category: " + string.Join(", ", sim.Ledger.Entries.GroupBy(e => e.Category)
            .Select(g => (g.Key, Sum: g.Sum(e => e.Amount))).OrderBy(p => p.Sum).Select(p => $"{p.Key} {p.Sum:N0}")));
        foreach (var (name, count) in refused)
        {
            output.WriteLine($"  refused {name} x{count}: {firstReason[name]}");
        }

        // The opening growth range is calibrated for the auction-only owner.
        if (scenario == "regional_late" && months == 6 && bid == DefaultBidPct
            && !factoryOrders && storeLoanApr is null && campaigns.Length == 0)
        {
            Assert.False(sim.State.Rules.Bankrupt);
            Assert.InRange(growth, 0.25, 0.65);
        }

        if (months == RegionalCareerMonths || auctionBid is not null)
            Assert.False(sim.State.Rules.Bankrupt);
    }

    private static void OrderFactoryStock(Simulation sim, int target, Action<ISimCommand> issue)
    {
        var stock = sim.Cars.Values.Where(car => !car.IsServiceVehicle).ToList();
        var newStock = stock.Where(car => car.IsFactoryNew).ToLookup(car => sim.Guide.SegmentIdFor(car));
        int room = Math.Min(sim.FreeFactorySpaces, sim.SaleSpaces - stock.Count);
        int quantity = Math.Min(room, target - newStock.Sum(group => group.Count()));
        if (quantity <= 0) return;

        // Order one model per buyer segment at a time, starting with those least represented in new stock.
        var units = sim.CurrentFactoryLineup().GroupBy(spec => spec.MarketSegmentId)
            .OrderBy(group => newStock[group.Key].Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.First()).Take(quantity).ToDictionary(spec => spec.Id, _ => 1);
        if (units.Count == 0) return;

        var quote = PlaceFactoryOrderCommand.Quote(sim, units);
        issue(new PlaceFactoryOrderCommand(units, quote.Invoice));
    }

    /// <summary>
    /// Always on: a new owner who lays a few more parking spaces (about $90 each) and hires a salesperson finishes
    /// ahead after six months, and clearly better than one who stays alone on the same lot. Hiring a mechanic or
    /// porter before the lot has a repair bay or room to move cars loses money (see
    /// Starter_lot_payrolls_with_more_parking); the Staff window warns about it.
    /// </summary>
    [Fact]
    public void A_starter_owner_who_grows_the_lot_and_hires_a_salesperson_finishes_ahead()
    {
        long Career(string[] roles, out int ahead)
        {
            ahead = 0;
            long total = 0;
            for (ulong seed = 1; seed <= 4; seed++)
            {
                var sim = PlayableScenarios.Create(TestContent.Database, TestContent.Scenario, seed);
                long start = Equity(sim);
                for (int day = 0; day < Days; day++)
                {
                    OwnerTurn(sim, c => c.Execute(sim), roles, expand: true);
                    for (int tick = 0; tick < SimTime.TicksPerDay; tick++) sim.Tick();
                }

                long change = Equity(sim) - start;
                total += change;
                if (change > 0) ahead++;
            }

            return total / 4;
        }

        long alone = Career([], out int aloneAhead);
        long withSales = Career(["salesperson"], out int salesAhead);
        output.WriteLine($"  starter lot with more parking: alone {alone:N0} ({aloneAhead} of 4 ahead), with a salesperson {withSales:N0} ({salesAhead} of 4 ahead)");
        Assert.True(salesAhead >= 3, $"only {salesAhead} of 4 starter careers with a salesperson finished ahead");
        Assert.True(withSales > alone, $"a salesperson should pay for himself on a lot with more parking: {withSales:N0} against {alone:N0} alone");
    }

    /// <summary>What the auction supplies against what shoppers can spend: price of each lot at guide +8% over the median budget for its buyer kind.</summary>
    [Theory]
    [InlineData("used_lot_1985")]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Auction_prices_against_shopper_budgets(string scenario)
    {
        if (Environment.GetEnvironmentVariable("PLAYTHROUGH") != "1") return;
        var ratios = new SortedDictionary<string, List<double>>();
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var sim = PlayableScenarios.Create(TestContent.Database, scenario, seed);
            var events = new List<SimEvent>();
            for (int day = 0; day < 24; day++)
            {
                foreach (var lot in sim.State.Auction.Lots.Where(l => l.Status == LotStatus.Open))
                {
                    var car = sim.FindAnyCar(lot.CarId)!;
                    string kind = sim.Guide.SegmentIdFor(car) ?? "?";
                    double price = sim.Guide.BuyerValue(car) * 1.08;
                    if (!ratios.TryGetValue(kind, out var list)) ratios[kind] = list = [];
                    list.Add(price / sim.TypicalBudgetFor(kind));
                }

                for (int tick = 0; tick < SimTime.TicksPerDay; tick++) { sim.Tick(); sim.DrainEvents(events); events.Clear(); }
            }
        }

        output.WriteLine($"== {scenario}: auction car price (guide +8%) / the median shopper's budget for that kind; a shopper balks above 1.1");
        foreach (var (kind, list) in ratios)
        {
            list.Sort();
            double Pct(double q) => list[(int)(q * (list.Count - 1))];
            output.WriteLine($"  {kind,-10} n={list.Count,4}  p10 {Pct(.1):0.00}  median {Pct(.5):0.00}  p90 {Pct(.9):0.00}  share within a median budget x1.1: {100.0 * list.Count(r => r <= 1.1) / list.Count:0}%");
        }
    }

    private static readonly string[] AllRoles = ["salesperson", "porter", "recon_tech"];

    /// <summary>
    /// The same owner on the starter lot with different payrolls, over several careers: the owner alone (who sells at
    /// sticker, though half the shoppers walk out), a salesperson, or the full crew the first-week goals point towards.
    /// </summary>
    [Fact]
    public void Starter_lot_payrolls_compared()
    {
        if (Environment.GetEnvironmentVariable("PLAYTHROUGH") != "1") return;
        var plans = new (string Name, string[] Roles)[]
        {
            ("owner alone", []), ("+ salesperson", ["salesperson"]),
            ("+ salesperson, mechanic", ["salesperson", "recon_tech"]), ("+ all three", AllRoles),
        };
        foreach (var (name, roles) in plans)
        {
            long total = 0; int sold = 0, ahead = 0, careers = 0;
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var sim = PlayableScenarios.Create(TestContent.Database, TestContent.Scenario, seed);
                long start = Equity(sim);
                var events = new List<SimEvent>();
                for (int day = 0; day < Days; day++)
                {
                    OwnerTurn(sim, c => c.Execute(sim), roles);
                    events.Clear();
                    for (int tick = 0; tick < SimTime.TicksPerDay; tick++) { sim.Tick(); sim.DrainEvents(events); }
                    sold += events.OfType<CarSold>().Count();
                }

                long change = Equity(sim) - start;
                total += change; careers++;
                if (change > 0) ahead++;
            }

            output.WriteLine($"  {name,-26} avg equity change {total / careers,7:N0} over {Days} days, {sold / (double)careers:0.0} sold, {ahead} of {careers} ahead");
        }
    }

    /// <summary>Random buying against buying only what the shoppers for that kind of car can afford.</summary>
    [Theory]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    public void Buying_to_the_shoppers_budgets_beats_buying_at_random(string scenario)
    {
        if (Environment.GetEnvironmentVariable("PLAYTHROUGH") != "1") return;
        foreach (bool aware in new[] { false, true })
        {
            long total = 0; int sold = 0, ahead = 0, careers = 0, budgetWalks = 0, walks = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var sim = PlayableScenarios.Create(TestContent.Database, scenario, seed);
                long start = Equity(sim);
                var events = new List<SimEvent>();
                for (int day = 0; day < Days; day++)
                {
                    OwnerTurn(sim, c => c.Execute(sim), AllRoles, aware);
                    events.Clear();
                    for (int tick = 0; tick < SimTime.TicksPerDay; tick++) { sim.Tick(); sim.DrainEvents(events); }
                    sold += events.OfType<CarSold>().Count();
                    foreach (var left in events.OfType<CustomerLeft>().Where(l => !l.Bought)) { walks++; if (left.Reason == "Over their budget") budgetWalks++; }
                }

                long change = Equity(sim) - start;
                total += change; careers++;
                if (change > 0) ahead++;
            }

            output.WriteLine($"  {scenario} {(aware ? "buys to budgets" : "buys at random "),-16} avg equity change {total / careers,8:N0}, {sold / (double)careers:0.0} sold, {ahead} of {careers} ahead, {100.0 * budgetWalks / Math.Max(1, walks):0}% of walkouts over budget");
        }
    }

    /// <summary>The starter lot's growth path: the same crews, but the owner also lays more parking spaces (about $90 each) with spare cash.</summary>
    [Fact]
    public void Starter_lot_payrolls_with_more_parking()
    {
        if (Environment.GetEnvironmentVariable("PLAYTHROUGH") != "1") return;
        var plans = new (string Name, string[] Roles)[]
        {
            ("owner alone", []), ("+ salesperson", ["salesperson"]), ("+ salesperson, porter", ["salesperson", "porter"]), ("+ all three", AllRoles),
        };
        var refusals = new Dictionary<string, int>();
        foreach (var (name, roles) in plans)
        {
            long total = 0; int sold = 0, ahead = 0, careers = 0, spaces = 0;
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var sim = PlayableScenarios.Create(TestContent.Database, TestContent.Scenario, seed);
                long start = Equity(sim);
                for (int day = 0; day < Days; day++)
                {
                    OwnerTurn(sim, c => { var r = c.Execute(sim); if (!r.Succeeded && c is PlaceStallCommand) refusals.TryAdd(r.Error ?? "?", 0); }, roles, expand: true);
                    var events = new List<SimEvent>();
                    for (int tick = 0; tick < SimTime.TicksPerDay; tick++) { sim.Tick(); sim.DrainEvents(events); }
                    sold += events.OfType<CarSold>().Count();
                }

                long change = Equity(sim) - start;
                total += change; careers++; spaces += sim.SaleSpaces;
                if (change > 0) ahead++;
            }

            output.WriteLine($"  {name,-26} avg equity change {total / careers,7:N0} over {Days} days, {sold / (double)careers:0.0} sold, {spaces / (double)careers:0.0} sale spaces at the end, {ahead} of {careers} ahead");
        }

        foreach (var reason in refusals.Keys) output.WriteLine("  parking refused: " + reason);
    }

    private sealed class InventoryReport
    {
        public int Offers, Selected, NoRoom, OverBudget, AboveShopperBudget;
        private int samples, available, empty, repair, held, agedHeld, inspectedHeld, other;

        public void Sample(Simulation sim)
        {
            samples++;
            int before = available;
            foreach (var car in sim.Cars.Values)
            {
                if (car.IsServiceVehicle) continue;
                if (sim.IsForSale(car)) available++;
                else if (sim.IsAwaitingRepair(car) || car.Status is CarStatus.InRecon or CarStatus.Sublet) repair++;
                else if (car.HeldOffSale)
                {
                    held++;
                    if (car.DaysInStock(sim.Today) >= sim.Calendar.DaysPerMonth * 12) agedHeld++;
                    if (car.ReconInspected) inspectedHeld++;
                }
                else other++;
            }
            if (before == available) empty++;
        }

        public string Summary()
        {
            Assert.True(samples > 0);
            Assert.Equal(Offers, Selected + NoRoom + OverBudget + AboveShopperBudget);
            double Avg(int total) => total / (double)samples;
            return $"    {samples} open-hour samples, {empty} empty, averages: {Avg(available):F1} for sale, "
                + $"{Avg(repair):F1} in repair or queue, {Avg(held):F1} held outside repair "
                + $"({Avg(agedHeld):F1} aged a year, {Avg(inspectedHeld):F1} inspected), {Avg(other):F1} other; "
                + $"auction lots: {Offers} open, {Selected} selected, {NoRoom} no room, {OverBudget} over budget, "
                + $"{AboveShopperBudget} above shopper budget";
        }
    }

    private static void OwnerTurn(Simulation sim, Action<ISimCommand> issue, string[] roles, bool budgetAware = false,
        double? bidPct = null, bool expand = false, double markup = TestMarkup, bool skipFlaggedRepairs = false,
        int? minFlaggedRepairReturnPercent = null, InventoryReport? inventory = null,
        InspectionPolicy inspections = InspectionPolicy.Original)
    {
        var rules = sim.State.Rules;
        if (rules.Bankrupt) return;

        // Hire whoever is missing: the best candidate for each role that has nobody (interview first).
        foreach (string role in roles)
        {
            if (sim.Staff.Any(s => s.Role == role)) continue;
            var best = sim.State.Candidates.Where(c => c.Role == role).OrderByDescending(c => c.Skill).FirstOrDefault();
            if (best is null) continue;
            issue(new InterviewCandidateCommand(best.Id));
            issue(new HireCommand(best.Id));
        }

        // Auction days: bid on what a dealer would pay for, a little over, while there is room and cash.
        if (sim.Calendar.IsAuctionDay(sim.Today))
        {
            var lots = sim.State.Auction.Lots.Where(l => l.Status == LotStatus.Open).ToList();
            int room = Math.Max(0, sim.SaleSpaces - sim.Cars.Values.Count(c => !c.IsServiceVehicle));
            long budget = sim.Ledger.Cash / 3;
            var pick = new List<int>();
            foreach (var lot in lots)
            {
                long price = sim.Guide.AuctionWholesale(sim.FindAnyCar(lot.CarId)!);
                if (inventory is not null) inventory.Offers++;
                if (pick.Count >= room)
                {
                    if (inventory is not null) inventory.NoRoom++;
                    continue;
                }
                if (price > budget)
                {
                    if (inventory is not null) inventory.OverBudget++;
                    continue;
                }
                if (budgetAware)
                {
                    var lotCar = sim.FindAnyCar(lot.CarId)!;
                    if (sim.Guide.BuyerValue(lotCar) * (1 + markup) > sim.TypicalBudgetFor(sim.Guide.SegmentIdFor(lotCar)))
                    {
                        if (inventory is not null) inventory.AboveShopperBudget++;
                        continue;
                    }
                }

                pick.Add(lot.Id);
                budget -= price;
            }

            if (inventory is not null) inventory.Selected += pick.Count;
            if (pick.Count > 0) issue(new PlaceBidsCommand(pick, bidPct ?? BidPct));
        }

        if (expand && sim.Ledger.Cash > 6_000 && sim.SaleSpaces < 12)
        {
            int slot = sim.SaleSpaces - 3;
            int x = 29 + (slot % 8) * 3, y = slot < 8 ? 28 : 31;
            issue(new PlaceStallCommand(0, new TileCoord(x, y), GridRotation.R180));
        }

        var stock = sim.Cars.Values.Where(c => !c.IsServiceVehicle).ToList();
        if (sim.Today % 3 == 0 && stock.Count > 0)
        {
            issue(new PriceCarsAtGuideCommand(stock.Where(c => c.Status == CarStatus.OnStall).Select(c => c.Id).ToList(), markup));
        }

        if (sim.CanRecon)
        {
            var candidates = stock.Where(c => c.Status == CarStatus.OnStall && !c.ReconInspected);
            if (inspections.HasFlag(InspectionPolicy.Filter))
                candidates = candidates.Where(c => !sim.IsAwaitingRepair(c) && sim.ShopCouldHelp(c));
            if (inspections.HasFlag(InspectionPolicy.HeldFirst))
                candidates = candidates.OrderByDescending(c => c.HeldOffSale).ThenBy(c => c.AcquiredDay);
            var unchecked_ = candidates.Take(2).Select(c => c.Id).ToList();
            if (unchecked_.Count > 0) issue(new SendCarsToReconCommand(unchecked_));
            if (minFlaggedRepairReturnPercent is int minReturn)
            {
                foreach (var car in stock.Where(c => c.ActiveReconPlan is { AwaitingApproval: true } && sim.CanSkipRepairs(c)))
                    TrimRepairPlan(sim, car, issue, minReturn);
            }
            else if (skipFlaggedRepairs)
            {
                var flagged = stock.Where(c => c.ActiveReconPlan is { AwaitingApproval: true } && sim.CanSkipRepairs(c))
                    .Select(c => c.Id).ToList();
                if (flagged.Count > 0) issue(new SkipRepairsOnCarsCommand(flagged));
            }
            else
            {
                issue(new ApproveReconPlansCommand(stock.Where(c => c.ActiveReconPlan is not null).Select(c => c.Id).ToList()));
            }
        }
    }

    private static void TrimRepairPlan(Simulation sim, Car car, Action<ISimCommand> issue, int minReturnPercent)
    {
        var plan = car.ActiveReconPlan!;
        foreach (var item in plan.Items.Where(item => !item.Completed && item.Tier != RepairTier.Skip)
                     .OrderByDescending(item => item.EstimatedCost))
        {
            if (plan.EstimatedTotalCost * (100L + minReturnPercent) <= sim.Guide.ProjectedGain(car, plan) * 100L) break;
            issue(new SetReconPartTierCommand(car.Id, item.PartId, RepairTier.Skip));
        }

        if (plan.Items.All(item => item.Completed || item.Tier == RepairTier.Skip))
            issue(new SkipRepairsOnCarsCommand([car.Id]));
        else
            issue(new ApproveReconPlanCommand(car.Id));
    }

    private static void AssertSane(Simulation sim, string scenario, int day)
    {
        string where = $"{scenario} day {day}";
        Assert.True(sim.Ledger.Cash > -50_000_000 && sim.Ledger.Cash < 5_000_000_000, $"{where}: cash {sim.Ledger.Cash} is not believable");
        foreach (var car in sim.Cars.Values)
        {
            Assert.True(car.Condition is >= 0 and <= 100, $"{where}: car {car.Id} condition {car.Condition}");
            Assert.True(car.StickerPrice >= 0, $"{where}: car {car.Id} price {car.StickerPrice}");
            Assert.True(car.ActualMileage >= 0, $"{where}: car {car.Id} miles {car.ActualMileage}");
        }

        foreach (var staff in sim.Staff)
        {
            Assert.True(staff.Energy is >= 0 and <= 100 && staff.Hunger is >= 0 and <= 100 && staff.Bladder is >= 0 and <= 100,
                $"{where}: {staff.Name} needs {staff.Energy:0}/{staff.Hunger:0}/{staff.Bladder:0}");
        }
    }

    // Uses acquisition cost. Analytics includes interest and recon in the invested cost of unsold stock.
    private static long Equity(Simulation sim) =>
        sim.Ledger.Cash + sim.Cars.Values.Sum(car => car.PurchaseCost) + sim.Loans.Sum(loan => loan.Owed)
        - sim.Ledger.FloorplanBalance - sim.State.BankLoans.Where(loan => loan.Status == BankLoanStatus.Active).Sum(loan => loan.RemainingBalance);
}
