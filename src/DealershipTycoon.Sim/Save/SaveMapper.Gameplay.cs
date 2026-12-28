using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.State;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Save;

/// <summary>Gameplay state beyond the map and money.</summary>
public sealed record GameplaySave
{
    public IReadOnlyList<WorldHistorySave> WorldHistory { get; init; } = [];
    public IReadOnlyList<ShopperDeparture> ShopperDepartures { get; init; } = [];

    /// <summary>Null in saves from before unlocks (v11 and older): those careers load with everything unlocked.</summary>
    public IReadOnlyList<string>? Unlocked { get; init; }

    /// <summary>Null in saves from before goals (v12 and older): those careers load with every goal done.</summary>
    public IReadOnlyList<string>? CompletedGoals { get; init; }

    /// <summary>Recent retail sales that can still come back (v14+).</summary>
    public IReadOnlyList<SoldCarSave> SoldCars { get; init; } = [];

    /// <summary>Sales the store lent on, and the cars still owed on (v25+).</summary>
    public IReadOnlyList<LoanSave> Loans { get; init; } = [];
    public IReadOnlyList<BankLoanSave> BankLoans { get; init; } = [];
    public IReadOnlyList<PersonProfileSave> PeopleRegistry { get; init; } = [];

    public IReadOnlyList<CarSave> LoanCars { get; init; } = [];

    /// <summary>Days consumer complaints were filed (v15+).</summary>
    public IReadOnlyList<int> Complaints { get; init; } = [];

    public int LicenceSuspendedUntilDay { get; init; }
    public IReadOnlyList<CarSave> Cars { get; init; } = [];
    public IReadOnlyList<CarSave> AuctionCars { get; init; } = [];
    public int AuctionListDay { get; init; } = -1;
    public IReadOnlyList<AuctionLotSave> AuctionLots { get; init; } = [];
    public double Reputation { get; init; } = 0.5;
    public IReadOnlyList<StaffSave> Staff { get; init; } = [];
    public IReadOnlyList<StaffSave> Candidates { get; init; } = [];
    public IReadOnlyList<int> ReconQueue { get; init; } = [];
    public IReadOnlyList<RivalRecordSave> RivalRecords { get; init; } = [];
    public IReadOnlyList<KnownIssueSave> KnownIssues { get; init; } = [];
    public IReadOnlyList<ReconPolicySave> ReconPolicies { get; init; } = [];
    public MarketSave? Market { get; init; }
    public PartsMarketSave? PartsMarket { get; init; }
    public CitySave? City { get; init; }
    public IReadOnlyList<DailySnapshotSave> DailyHistory { get; init; } = [];
}

public sealed record CityDistrictSave(
    string Id,
    string Name,
    string Archetype,
    double DistanceKm,
    int BaselinePopulation,
    int Population,
    long MedianIncome,
    double EmploymentRate,
    double CarOwnershipRate,
    double BaseTrafficPerHour,
    double DealershipFleetShare,
    double RivalFleetShare,
    double Sentiment,
    long LocalTaxGenerated,
    int DealerSalesCount,
    int PredatoryIncidents);

public sealed record CityCitizenSave(
    int Id,
    int PersonProfileId,
    string DistrictId,
    string Name,
    int BirthYear,
    string Occupation,
    long AnnualIncome,
    int CreditScore,
    string PreferredSegmentId,
    double CommuteMilesPerDay,
    string VehicleStatus,
    int VehicleYear,
    string VehicleModelId,
    int VehicleMileage,
    int VehicleCondition,
    double DealershipSentiment,
    double InMarketNeed,
    int LastShoppedDay,
    bool HasActiveStoreLoan);

public sealed record CityDailySnapshotSave(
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

public sealed record MarketingCampaignSave(
    int Id,
    string Kind,
    string TargetDistrictId,
    long DailyCost,
    int StartDay,
    int EndDay,
    bool Active = true);

public sealed record CitySave(
    IReadOnlyList<ulong> Random,
    string CityName,
    string HomeDistrictId,
    long CumulativeMunicipalTax,
    long CumulativeLocalPayroll,
    int CumulativeDealerSales,
    int CumulativeRivalSales,
    int CumulativePredatoryFallouts,
    IReadOnlyList<CityDistrictSave> Districts,
    IReadOnlyList<CityCitizenSave> Citizens,
    IReadOnlyList<CityDailySnapshotSave> DailyHistory,
    IReadOnlyList<MarketingCampaignSave>? Campaigns = null);

public sealed record DailySnapshotSave(
    int DayIndex,
    long Cash,
    long InventoryCost,
    long InventoryRetailValue,
    long FloorplanBalance,
    long FloorplanLimit,
    long BankLoanDebt,
    long StoreLoansReceivable,
    int CreditScore,
    double Reputation,
    int CarsInStock,
    int StaffCount,
    int RetailSoldToday,
    int OtherDisposalsToday,
    long RevenueToday,
    long GrossCarProfitToday,
    long OperatingCostsToday,
    long NetProfitToday,
    int WalkoutsToday);

public sealed record HiddenProblemSave(string Name, long RepairCost, double Chance = Systems.Comebacks.HiddenChance, bool WarrantyOnly = false,
    bool Concealed = false);

public sealed record SoldCarSave(int CarId, string Description, int SoldDay, long Price, string Guide, IReadOnlyList<HiddenProblemSave> Problems);

public sealed record LoanSave(int Id, string BuyerName, int CarId, string CarDescription, string Credit, int SoldDay,
    long DownPayment, long Financed, int PaymentsDue, long Invested, int PaymentsMade, int PaymentsMissed, bool Stopped,
    int NextDueDay, long Collected, string Status, int PickupDay = 0, int BuyerCreditScore = 0, int BuyerPersonId = 0,
    long? SalePrice = null, double? Apr = null, bool GraceUsed = false);

public sealed record CarOwnershipRecordSave(int CarId, string CarDescription, string ModelId, int AcquiredDay, int? DisposedDay, string How, long Price);

public sealed record PersonProfileSave(int Id, string Name, string Role, int BirthYear, long AnnualIncome,
    string Occupation, string Hometown, int CreditScore, string RivalDealerId,
    IReadOnlyList<CarOwnershipRecordSave> OwnershipHistory);

public sealed record CarTitleEntrySave(int PersonId, string OwnerName, string RoleNote, int FromYear, int? ToYear, string Event, long Price,
    int MilesDriven = 0, int OdometerAtEnd = 0, string IncidentSummary = "", string TitleStatus = "Clean");

public sealed record BankLoanSave(int Id, string Purpose, long Principal, double Apr, int TermPayments, long PaymentAmount,
    long RemainingBalance, int PaymentsMade, int PaymentsMissed, int OriginatedDay, int NextDueDay, string Status);

public sealed record PartCategorySave(string CategoryId, double PriceIndex, int LeadDays, double NoiseState, string? ActiveShockHeadline, int ShockEndsDay);

public sealed record PartsMarketSave(
    IReadOnlyList<ulong> Random,
    IReadOnlyList<PartCategorySave> Categories,
    IReadOnlyDictionary<string, int> StockUnits,
    IReadOnlyList<KitActivity>? Activity = null);

public sealed record SegmentMarketSave(
    string SegmentId,
    double WholesaleIndex,
    double RetailIndex,
    double PublishedBookIndex,
    double PreviousBookIndex,
    double NoiseState,
    string DriverSummary,
    IReadOnlyList<double> MonthlyBookHistory);

public sealed record MarketNewsSave(int DayIndex, int Year, int Month, string Headline, string Summary, string Category);

public sealed record MarketSave
{
    public required IReadOnlyList<ulong> Random { get; init; }
    public required double PrimeRate { get; init; }
    public required double GasPriceIndex { get; init; }
    public required double ConsumerConfidence { get; init; }
    public required double ImportTariffIndex { get; init; }
    public required IReadOnlyList<SegmentMarketSave> Segments { get; init; }
    public IReadOnlyList<MarketNewsSave> News { get; init; } = [];
}

public sealed record ReconPolicySave(string Band, string Preset, bool EnableAutoCutoff, double AutoCutoffMaxPctOfRetail,
    bool ReviewLowAdvantage = false, long MinimumAdvantage = 0);

public sealed record ReconPlanItemSave(
    string PartId,
    string Tier,
    long EstimatedCost,
    double LaborHours,
    long ProjectedRetailGain,
    bool IsMisdiagnosis,
    string? ActualRootPartId,
    bool Completed,
    long StockKitCredit = 0,
    bool ManuallyEdited = false);

public sealed record ReconPlanSave(
    IReadOnlyList<ReconPlanItemSave> Items,
    bool DeepTeardown,
    bool AwaitingApproval,
    long EstimatedTotalCost,
    long ProjectedRetailGain,
    int DiagnosedCount,
    int MisdiagnosedCount);

public sealed record RivalPurchaseSave(int Day, string ModelId, string Description, long Price, bool FromPlayer);
public sealed record RivalRecordSave(string DealerId, int CarsBought, long TotalSpent, int TimesBeatYou, int TimesYouBeatThem, int CarsBoughtFromYou, IReadOnlyList<RivalPurchaseSave> RecentBuys);

public sealed record KnownIssueSave(string QuirkId, string Source, int DiscoveredDay, int ObservedCases);
public sealed record WorldHistorySave(int Day, long Tick, string Category, string Headline, string Detail,
    string ModelId, string ManufacturerId, string RivalId);

public sealed record PartStateSave(
    int Health,
    string FaultState,
    string QualityTier,
    int InstalledMileage,
    int LastServicedMileage,
    string Knowledge,
    bool QuirkCured,
    string PartId = "",
    double ExactHealth = -1,
    int PatchedDay = 0,
    int CheckedHealth = 0);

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
    public string Specialty { get; init; } = nameof(People.StaffSpecialty.None);
    public int SellingSkill { get; init; }
    public int NegotiationSkill { get; init; }
    public int DiagnosticsSkill { get; init; }
    public int RepairSkill { get; init; }
    public int DrivingSkill { get; init; }
    public int ExperienceYears { get; init; }
    public bool Interviewed { get; init; }
    public int ResumeEstimateLow { get; init; }
    public int ResumeEstimateHigh { get; init; }
    public double SkillProgress { get; init; }
    public int CarsRepaired { get; init; }
    public int CarsMoved { get; init; }
}

public sealed record CarDefectSave(string Id, bool Known);

public sealed record CarSave
{
    public bool IsFactoryNew { get; init; }

    /// <summary>As Is or the store's warranty (v14+; older saves load As Is).</summary>
    public string BuyersGuide { get; init; } = "AsIs";

    /// <summary>Tells buyers about known problems (v15+; older saves load true).</summary>
    public bool DiscloseProblems { get; init; } = true;
    public required int Id { get; init; }
    public string Vin { get; init; } = string.Empty;
    public string TitleBrand { get; init; } = "Clean";
    public required string ModelId { get; init; }
    public string ModelYearSpecId { get; init; } = string.Empty;
    public required int Year { get; init; }
    public required int Mileage { get; init; }
    public int ActualMileage { get; init; }
    public required int Condition { get; init; }
    public required string PaintId { get; init; }
    public required IReadOnlyList<CarDefectSave> Defects { get; init; }
    public IReadOnlyList<PartStateSave> Parts { get; init; } = [];
    public IReadOnlyList<string> OwnerHistory { get; init; } = [];
    public IReadOnlyList<CarTitleEntrySave> TitleHistory { get; init; } = [];
    public IReadOnlyList<string> ObservedSymptoms { get; init; } = [];
    public IReadOnlyList<string> ActiveQuirkIds { get; init; } = [];
    public bool BatteryFlat { get; init; }
    public string? LotPuddleType { get; init; }
    public int DaysSinceStarted { get; init; }
    public int PriorLifeCascadesCount { get; init; }
    public long PurchaseCost { get; init; }
    public long AuctionBuyerFee { get; init; }
    public long BookValueAtPurchase { get; init; }
    public long FloorplanOwed { get; init; }
    public long InterestPaid { get; init; }
    public long ReconSpent { get; init; }
    public int ReconDefectsFound { get; init; }
    public int ReconDefectsFixed { get; init; }
    public bool CurtailmentPaid { get; init; }
    public bool ReconInspected { get; init; }

    public bool Detailed { get; init; }

    /// <summary>Null only in saves from before v23.</summary>
    public ShopCheck? ShopChecked { get; init; }

    public string? ReconStep { get; init; }
    public long ReconTicksLeft { get; init; }
    public int? RepairMechanicId { get; init; }
    public bool DeepTeardownRequested { get; init; }
    public int WaitingForPartsUntilDay { get; init; }
    public string? SubletShopType { get; init; }
    public int SubletReturnDay { get; init; }
    public long AuctionReserve { get; init; }
    public int ArbitrationUntilDay { get; init; }
    public IReadOnlyList<string> AnnouncedAtSale { get; init; } = [];
    public ReconPlanSave? ActiveReconPlan { get; init; }
    public int AcquiredDay { get; init; }
    public long StickerPrice { get; init; }
    public long PricedAtValue { get; init; }
    public bool HeldOffSale { get; init; }
    public bool SkipMarkdowns { get; init; }
    public bool SkipAutoWholesale { get; init; }
    public bool HeldForStandard { get; init; }
    public bool IsTradeIn { get; init; }
    public bool IsServiceVehicle { get; init; }
    public string ServiceRole { get; init; } = string.Empty;
    public string Status { get; init; } = nameof(CarStatus.AwaitingStall);
    public int StallId { get; init; }
}

public sealed record AuctionLotSave(int Id, int CarId, double Grade, long RivalTopBid, string Status, long SoldFor)
{
    public IReadOnlyList<AuctionRivalSave>? Rivals { get; init; }

    public long OpeningBid { get; init; }

    public bool Inspected { get; init; }

    public string? SoldTo { get; init; }

    public string House { get; init; } = nameof(AuctionHouseKind.Local);
}

public sealed record AuctionRivalSave(string Name, long MaxBid, double Nerve);

internal static partial class SaveMapper
{
    private static GameplaySave SaveExtra(SimState state, ContentDatabase content) => new()
    {
        WorldHistory = state.WorldHistory.Select(e => new WorldHistorySave(e.Day, e.Tick, e.Category, e.Headline, e.Detail, e.ModelId, e.ManufacturerId, e.RivalId)).ToList(),
        ShopperDepartures = state.ShopperDepartures.ToArray(),
        Unlocked = state.Unlocked.Order(StringComparer.Ordinal).ToList(),
        CompletedGoals = state.CompletedGoals.Order(StringComparer.Ordinal).ToList(),
        SoldCars = state.SoldCars.Select(c => new SoldCarSave(c.CarId, c.Description, c.SoldDay, c.Price, c.Guide.ToString(),
            c.Problems.Select(p => new HiddenProblemSave(p.Name, p.RepairCost, p.Chance, p.WarrantyOnly, p.Concealed)).ToList())).ToList(),
        Loans = state.Loans.Select(l => new LoanSave(l.Id, l.BuyerName, l.CarId, l.CarDescription, l.Credit.ToString(), l.SoldDay,
            l.DownPayment, l.Financed, l.PaymentsDue, l.Invested, l.PaymentsMade, l.PaymentsMissed, l.Stopped,
            l.NextDueDay, l.Collected, l.Status.ToString(), l.PickupDay, l.BuyerCreditScore, l.BuyerPersonId, l.SalePrice, l.Apr, l.GraceUsed)).ToList(),
        BankLoans = state.BankLoans.Select(l => new BankLoanSave(l.Id, l.Purpose.ToString(), l.Principal, l.Apr, l.TermPayments,
            l.PaymentAmount, l.RemainingBalance, l.PaymentsMade, l.PaymentsMissed, l.OriginatedDay, l.NextDueDay, l.Status.ToString())).ToList(),
        PeopleRegistry = state.PeopleRegistry.Values.OrderBy(p => p.Id)
            .Select(p => new PersonProfileSave(
                p.Id, p.Name, p.Role.ToString(), p.BirthYear, p.AnnualIncome, p.Occupation, p.Hometown,
                p.CreditScore, p.RivalDealerId,
                p.OwnershipHistory.Select(h => new CarOwnershipRecordSave(h.CarId, h.CarDescription, h.ModelId, h.AcquiredDay, h.DisposedDay, h.How, h.Price)).ToList()))
            .ToList(),
        LoanCars = state.LoanCars.Values.OrderBy(c => c.Id).Select(SaveCar).ToList(),
        Complaints = state.Complaints.ToList(),
        LicenceSuspendedUntilDay = state.LicenceSuspendedUntilDay,
        Cars = state.Cars.Values.OrderBy(c => c.Id).Select(SaveCar).ToList(),
        AuctionCars = state.AuctionCars.Values.OrderBy(c => c.Id).Select(SaveCar).ToList(),
        AuctionListDay = state.Auction.ListDay,
        Reputation = state.Reputation,
        Staff = state.Staff.Select(SaveStaff).ToList(),
        Candidates = state.Candidates.Select(SaveStaff).ToList(),
        ReconQueue = state.ReconQueue.ToList(),
        RivalRecords = state.RivalRecords.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new RivalRecordSave(p.Key, p.Value.CarsBought, p.Value.TotalSpent,
                p.Value.TimesBeatYou, p.Value.TimesYouBeatThem, p.Value.CarsBoughtFromYou,
                p.Value.RecentBuys.Select(b => new RivalPurchaseSave(b.Day, b.ModelId, b.Description, b.Price, b.FromPlayer)).ToList())).ToList(),
        KnownIssues = state.Catalog.KnownIssues.Values
            .OrderBy(k => k.QuirkId, StringComparer.Ordinal)
            .Select(k => new KnownIssueSave(k.QuirkId, k.Source.ToString(), k.DiscoveredDay, k.ObservedCases))
            .ToList(),
        ReconPolicies = state.ReconPolicies.Rules
            .Select(r => new ReconPolicySave(r.Band.ToString(), r.Preset.ToString(), r.EnableAutoCutoff, r.AutoCutoffMaxPctOfRetail,
                r.ReviewLowAdvantage, r.MinimumAdvantage))
            .ToList(),
        Market = new MarketSave
        {
            Random = state.Market.MarketRandom.GetState(),
            PrimeRate = state.Market.PrimeRate,
            GasPriceIndex = state.Market.GasPriceIndex,
            ConsumerConfidence = state.Market.ConsumerConfidence,
            ImportTariffIndex = state.Market.ImportTariffIndex,
            Segments = state.Market.Segments.Values
                .OrderBy(s => s.SegmentId, StringComparer.Ordinal)
                .Select(s => new SegmentMarketSave(
                    s.SegmentId,
                    s.WholesaleIndex,
                    s.RetailIndex,
                    s.PublishedBookIndex,
                    s.PreviousBookIndex,
                    s.NoiseState,
                    s.DriverSummary,
                    s.MonthlyBookHistory.ToList()))
                .ToList(),
            News = state.Market.News
                .Select(n => new MarketNewsSave(n.DayIndex, n.Year, n.Month, n.Headline, n.Summary, n.Category))
                .ToList(),
        },
        PartsMarket = new PartsMarketSave(
            state.PartsMarket.PartsRandom.GetState(),
            state.PartsMarket.Categories.Values
                .OrderBy(c => c.CategoryId, StringComparer.Ordinal)
                .Select(c => new PartCategorySave(c.CategoryId, c.PriceIndex, c.LeadDays, c.NoiseState, c.ActiveShockHeadline, c.ShockEndsDay))
                .ToList(),
            state.PartsMarket.StockUnits
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal),
            state.PartsMarket.Activity.ToArray()),
        City = new CitySave(
            state.City.CityRandom.GetState(),
            state.City.CityName,
            state.City.HomeDistrictId,
            state.City.CumulativeMunicipalTax,
            state.City.CumulativeLocalPayroll,
            state.City.CumulativeDealerSales,
            state.City.CumulativeRivalSales,
            state.City.CumulativePredatoryFallouts,
            state.City.Districts
                .Select(d => new CityDistrictSave(
                    d.Id, d.Name, d.Archetype, d.DistanceKm, d.BaselinePopulation, d.Population,
                    d.MedianIncome, d.EmploymentRate, d.CarOwnershipRate, d.BaseTrafficPerHour,
                    d.DealershipFleetShare, d.RivalFleetShare, d.Sentiment,
                    d.LocalTaxGenerated, d.DealerSalesCount, d.PredatoryIncidents))
                .ToList(),
            state.City.Citizens
                .Select(c => new CityCitizenSave(
                    c.Id, c.PersonProfileId, c.DistrictId, c.Name, c.BirthYear, c.Occupation,
                    c.AnnualIncome, c.CreditScore, c.PreferredSegmentId, c.CommuteMilesPerDay,
                    c.VehicleStatus.ToString(), c.VehicleYear, c.VehicleModelId, c.VehicleMileage,
                    c.VehicleCondition, c.DealershipSentiment, c.InMarketNeed, c.LastShoppedDay,
                    c.HasActiveStoreLoan))
                .ToList(),
            state.City.DailyHistory
                .OrderBy(s => s.DayIndex)
                .Select(s => new CityDailySnapshotSave(
                    s.DayIndex, s.TotalPopulation, s.InMarketCitizens, s.DailyRoadTraffic,
                    s.DealershipFleetSharePct, s.RivalFleetSharePct, s.AvgCreditScore,
                    s.AvgSentimentPct, s.MunicipalTaxTotal, s.LocalPayrollTotal,
                    s.JobsSupported, s.DealerSalesCumulative))
                .ToList(),
            state.City.Campaigns
                .Select(c => new MarketingCampaignSave(c.Id, c.Kind.ToString(), c.TargetDistrictId, c.DailyCost, c.StartDay, c.EndDay, c.Active))
                .ToList()),
        AuctionLots = state.Auction.Lots
            .Select(l => new AuctionLotSave(l.Id, l.CarId, l.Grade, l.RivalTopBid, l.Status.ToString(), l.SoldFor)
            {
                Rivals = l.Rivals.Select(r => new AuctionRivalSave(r.Name, r.MaxBid, r.Nerve)).ToList(),
                OpeningBid = l.OpeningBid,
                Inspected = l.Inspected,
                SoldTo = l.SoldTo,
                House = l.House.ToString(),
            })
            .ToList(),
        DailyHistory = state.DailyHistory
            .OrderBy(s => s.DayIndex)
            .Select(s => new DailySnapshotSave(
                s.DayIndex, s.Cash, s.InventoryCost, s.InventoryRetailValue,
                s.FloorplanBalance, s.FloorplanLimit, s.BankLoanDebt, s.StoreLoansReceivable,
                s.CreditScore, s.Reputation, s.CarsInStock, s.StaffCount,
                s.RetailSoldToday, s.OtherDisposalsToday, s.RevenueToday,
                s.GrossCarProfitToday, s.OperatingCostsToday, s.NetProfitToday, s.WalkoutsToday))
            .ToList(),
    };

    private static void LoadExtra(SimState state, ContentDatabase content, GameplaySave save)
    {
        state.MutableWorldHistory.AddRange(save.WorldHistory.Select(e => new WorldHistoryEntry(e.Day, e.Tick,
            e.Category, e.Headline, e.Detail, e.ModelId, e.ManufacturerId, e.RivalId)));
        state.MutableDailyHistory.AddRange(save.DailyHistory
            .OrderBy(s => s.DayIndex)
            .Select(s => new DailySnapshot
            {
                DayIndex = s.DayIndex,
                Cash = s.Cash,
                InventoryCost = s.InventoryCost,
                InventoryRetailValue = s.InventoryRetailValue,
                FloorplanBalance = s.FloorplanBalance,
                FloorplanLimit = s.FloorplanLimit,
                BankLoanDebt = s.BankLoanDebt,
                StoreLoansReceivable = s.StoreLoansReceivable,
                CreditScore = s.CreditScore,
                Reputation = s.Reputation,
                CarsInStock = s.CarsInStock,
                StaffCount = s.StaffCount,
                RetailSoldToday = s.RetailSoldToday,
                OtherDisposalsToday = s.OtherDisposalsToday,
                RevenueToday = s.RevenueToday,
                GrossCarProfitToday = s.GrossCarProfitToday,
                // Older snapshots also included floorplan interest in this subtotal.
                OperatingCostsToday = s.GrossCarProfitToday - s.NetProfitToday,
                NetProfitToday = s.NetProfitToday,
                WalkoutsToday = s.WalkoutsToday,
            }));
        state.MutableShopperDepartures.AddRange(save.ShopperDepartures);
        foreach (string id in save.Unlocked ?? Systems.Unlocks.All)
        {
            state.MutableUnlocked.Add(id);
        }

        foreach (string id in save.CompletedGoals ?? Systems.Goals.All)
        {
            state.MutableCompletedGoals.Add(id);
        }

        if (Systems.Goals.LegacyAll.All(id => state.MutableCompletedGoals.Contains(id)))
        {
            foreach (string id in Systems.Goals.All)
            {
                state.MutableCompletedGoals.Add(id);
            }
        }

        state.MutableSoldCars.AddRange(save.SoldCars.Select(c => new SoldCar(c.CarId, c.Description, c.SoldDay, c.Price,
            Enum.TryParse<BuyersGuide>(c.Guide, out var guide) ? guide : BuyersGuide.AsIs,
            c.Problems.Select(p => new HiddenProblem(p.Name, p.RepairCost, p.Chance, p.WarrantyOnly, p.Concealed)))));
        state.MutableLoans.AddRange(save.Loans.Select(l =>
        {
            var credit = Enum.TryParse<CreditGrade>(l.Credit, out var parsed) ? parsed : CreditGrade.Fair;
            return new StoreLoan
            {
                Id = l.Id,
                BuyerName = l.BuyerName,
                BuyerPersonId = l.BuyerPersonId,
                CarId = l.CarId,
                CarDescription = l.CarDescription,
                Credit = credit,
                BuyerCreditScore = l.BuyerCreditScore >= Ledger.MinCreditScore ? l.BuyerCreditScore : Systems.StoreLoans.DefaultScoreFor(credit),
                SoldDay = l.SoldDay,
                DownPayment = l.DownPayment,
                SalePrice = l.SalePrice,
                Apr = l.Apr,
                Financed = l.Financed,
                PaymentsDue = l.PaymentsDue,
                Invested = l.Invested,
                PaymentsMade = l.PaymentsMade,
                PaymentsMissed = l.PaymentsMissed,
                Stopped = l.Stopped,
                GraceUsed = l.GraceUsed,
                NextDueDay = l.NextDueDay,
                Collected = l.Collected,
                Status = Enum.TryParse<LoanStatus>(l.Status, out var loanStatus) ? loanStatus : LoanStatus.Open,
                PickupDay = l.PickupDay,
            };
        }));
        state.MutableBankLoans.AddRange(save.BankLoans.Select(l => new BankLoan
        {
            Id = l.Id,
            Purpose = Enum.TryParse<BankLoanPurpose>(l.Purpose, out var purpose) ? purpose : BankLoanPurpose.WorkingCapital,
            Principal = l.Principal,
            Apr = l.Apr,
            TermPayments = l.TermPayments,
            PaymentAmount = l.PaymentAmount,
            RemainingBalance = l.RemainingBalance,
            PaymentsMade = l.PaymentsMade,
            PaymentsMissed = l.PaymentsMissed,
            OriginatedDay = l.OriginatedDay,
            NextDueDay = l.NextDueDay,
            Status = Enum.TryParse<BankLoanStatus>(l.Status, out var bStatus) ? bStatus : BankLoanStatus.Active,
        }));
        foreach (var ps in save.PeopleRegistry)
        {
            var profile = new PersonProfile
            {
                Id = ps.Id,
                Name = ps.Name,
                Role = Enum.TryParse<PersonRoleTag>(ps.Role, out var tag) ? tag : PersonRoleTag.Customer,
                BirthYear = ps.BirthYear,
                AnnualIncome = ps.AnnualIncome,
                Occupation = ps.Occupation,
                Hometown = ps.Hometown,
                CreditScore = ps.CreditScore,
                RivalDealerId = ps.RivalDealerId,
            };
            profile.MutableOwnershipHistory.AddRange(ps.OwnershipHistory
                .Select(h => new CarOwnershipRecord(h.CarId, h.CarDescription, h.ModelId, h.AcquiredDay, h.DisposedDay, h.How, h.Price)));
            state.MutablePeopleRegistry[profile.Id] = profile;
        }
        foreach (var carSave in save.LoanCars)
        {
            var car = LoadCar(content, state.Catalog, carSave);
            state.MutableLoanCars.Add(car.Id, car);
        }

        state.MutableComplaints.AddRange(save.Complaints);
        state.LicenceSuspendedUntilDay = save.LicenceSuspendedUntilDay;

        foreach (var carSave in save.Cars)
        {
            var car = LoadCar(content, state.Catalog, carSave);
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
            var car = LoadCar(content, state.Catalog, carSave);
            state.MutableAuctionCars.Add(car.Id, car);
        }

        foreach (var saved in save.RivalRecords)
        {
            if (!state.MutableRivalRecords.TryGetValue(saved.DealerId, out var record)) continue;
            record.CarsBought = saved.CarsBought;
            record.TotalSpent = saved.TotalSpent;
            record.TimesBeatYou = saved.TimesBeatYou;
            record.TimesYouBeatThem = saved.TimesYouBeatThem;
            record.CarsBoughtFromYou = saved.CarsBoughtFromYou;
            record.MutableRecentBuys.AddRange(saved.RecentBuys.Take(8)
                .Select(b => new RivalPurchase(b.Day, b.ModelId, b.Description, b.Price, b.FromPlayer)));
        }

        foreach (var issue in save.KnownIssues)
        {
            var source = Enum.TryParse<IssueDiscoverySource>(issue.Source, out var parsedSource)
                ? parsedSource
                : IssueDiscoverySource.ShopExperience;
            state.Catalog.RestoreKnownIssue(issue.QuirkId, source, issue.DiscoveredDay, issue.ObservedCases);
        }

        foreach (var ruleSave in save.ReconPolicies)
        {
            if (Enum.TryParse<ReconPolicyBand>(ruleSave.Band, out var band))
            {
                var rule = state.ReconPolicies.ForBand(band);
                if (Enum.TryParse<ReconPreset>(ruleSave.Preset, out var preset))
                {
                    rule.Preset = preset;
                }

                rule.EnableAutoCutoff = ruleSave.EnableAutoCutoff;
                rule.ReviewLowAdvantage = ruleSave.ReviewLowAdvantage;
                rule.MinimumAdvantage = Math.Clamp(ruleSave.MinimumAdvantage, 0, ReconPolicyRule.MaxAdvantage);
                rule.AutoCutoffMaxPctOfRetail = Math.Clamp(ruleSave.AutoCutoffMaxPctOfRetail, 0.05, 1.0);
            }
        }

        if (save.Market is { } mSave)
        {
            state.Market.PrimeRate = mSave.PrimeRate;
            state.Market.GasPriceIndex = mSave.GasPriceIndex;
            state.Market.ConsumerConfidence = mSave.ConsumerConfidence;
            state.Market.ImportTariffIndex = mSave.ImportTariffIndex;
            state.Market.MutableSegments.Clear();
            // Saves from before v24 hold the old body-and-price segments; their histories mean nothing now.
            foreach (var segSave in mSave.Segments.Where(s => content.Segments.Contains(s.SegmentId)))
            {
                var seg = new SegmentMarketState(segSave.SegmentId)
                {
                    WholesaleIndex = segSave.WholesaleIndex,
                    RetailIndex = segSave.RetailIndex,
                    PublishedBookIndex = segSave.PublishedBookIndex,
                    PreviousBookIndex = segSave.PreviousBookIndex,
                    NoiseState = segSave.NoiseState,
                    DriverSummary = segSave.DriverSummary,
                };
                seg.MutableMonthlyBookHistory.AddRange(segSave.MonthlyBookHistory);
                state.Market.MutableSegments[segSave.SegmentId] = seg;
            }

            foreach (var segDef in content.Segments.Where(s => !state.Market.MutableSegments.ContainsKey(s.Id)))
            {
                state.Market.MutableSegments[segDef.Id] = MarketSystem.Neutral(segDef.Id);
            }

            state.Market.MutableNews.Clear();
            state.Market.MutableNews.AddRange(mSave.News.Select(n => new MarketNewsItem(n.DayIndex, n.Year, n.Month, n.Headline, n.Summary, n.Category)));
        }

        if (save.PartsMarket is { } pmSave)
        {
            state.PartsMarket.MutableCategories.Clear();
            foreach (var cs in pmSave.Categories)
            {
                state.PartsMarket.MutableCategories[cs.CategoryId] = new PartCategoryState(cs.CategoryId)
                {
                    PriceIndex = cs.PriceIndex,
                    LeadDays = cs.LeadDays,
                    NoiseState = cs.NoiseState,
                    ActiveShockHeadline = cs.ActiveShockHeadline,
                    ShockEndsDay = cs.ShockEndsDay,
                };
            }

            state.PartsMarket.RestoreActivity(pmSave.Activity ?? [], state.Clock.DayIndex);
            state.PartsMarket.MutableStockUnits.Clear();
            foreach (var kv in pmSave.StockUnits)
            {
                state.PartsMarket.MutableStockUnits[kv.Key] = Math.Max(0, kv.Value);
            }
        }

        if (save.City is { } citySave)
        {
            state.City.CityName = string.IsNullOrEmpty(citySave.CityName) ? "Crossroads Metro" : citySave.CityName;
            state.City.HomeDistrictId = string.IsNullOrEmpty(citySave.HomeDistrictId) ? "crossroads" : citySave.HomeDistrictId;
            state.City.CumulativeMunicipalTax = citySave.CumulativeMunicipalTax;
            state.City.CumulativeLocalPayroll = citySave.CumulativeLocalPayroll;
            state.City.CumulativeDealerSales = citySave.CumulativeDealerSales;
            state.City.CumulativeRivalSales = citySave.CumulativeRivalSales;
            state.City.CumulativePredatoryFallouts = citySave.CumulativePredatoryFallouts;

            state.City.MutableDistricts.Clear();
            foreach (var ds in citySave.Districts)
            {
                state.City.MutableDistricts.Add(new CityDistrict(
                    ds.Id, ds.Name, ds.Archetype, ds.DistanceKm, ds.BaselinePopulation,
                    ds.MedianIncome, ds.EmploymentRate, ds.CarOwnershipRate, ds.BaseTrafficPerHour)
                {
                    Population = ds.Population,
                    DealershipFleetShare = ds.DealershipFleetShare,
                    RivalFleetShare = ds.RivalFleetShare,
                    Sentiment = ds.Sentiment,
                    LocalTaxGenerated = ds.LocalTaxGenerated,
                    DealerSalesCount = ds.DealerSalesCount,
                    PredatoryIncidents = ds.PredatoryIncidents,
                });
            }

            state.City.MutableCitizens.Clear();
            foreach (var cs in citySave.Citizens)
            {
                state.City.MutableCitizens.Add(new CityCitizen(cs.Id, cs.DistrictId, cs.Name, cs.BirthYear, cs.Occupation)
                {
                    PersonProfileId = cs.PersonProfileId,
                    AnnualIncome = cs.AnnualIncome,
                    CreditScore = cs.CreditScore,
                    PreferredSegmentId = cs.PreferredSegmentId,
                    CommuteMilesPerDay = cs.CommuteMilesPerDay,
                    VehicleStatus = Enum.TryParse<CitizenVehicleStatus>(cs.VehicleStatus, out var vs) ? vs : CitizenVehicleStatus.PrivateCar,
                    VehicleYear = cs.VehicleYear,
                    VehicleModelId = cs.VehicleModelId,
                    VehicleMileage = cs.VehicleMileage,
                    VehicleCondition = cs.VehicleCondition,
                    DealershipSentiment = cs.DealershipSentiment,
                    InMarketNeed = cs.InMarketNeed,
                    LastShoppedDay = cs.LastShoppedDay,
                    HasActiveStoreLoan = cs.HasActiveStoreLoan,
                });
            }

            state.City.MutableDailyHistory.Clear();
            state.City.MutableDailyHistory.AddRange(citySave.DailyHistory
                .OrderBy(s => s.DayIndex)
                .Select(s => new CityDailySnapshot(
                    s.DayIndex, s.TotalPopulation, s.InMarketCitizens, s.DailyRoadTraffic,
                    s.DealershipFleetSharePct, s.RivalFleetSharePct, s.AvgCreditScore,
                    s.AvgSentimentPct, s.MunicipalTaxTotal, s.LocalPayrollTotal,
                    s.JobsSupported, s.DealerSalesCumulative)));
            state.City.MutableCampaigns.Clear();
            if (citySave.Campaigns is { } savedCampaigns)
            {
                foreach (var cs in savedCampaigns)
                {
                    var kind = Enum.TryParse<MarketingCampaignKind>(cs.Kind, out var parsed)
                        ? parsed : MarketingCampaignKind.HighwayBillboard;
                    state.City.MutableCampaigns.Add(new MarketingCampaign(
                        cs.Id, kind, cs.TargetDistrictId, cs.DailyCost, cs.StartDay, cs.EndDay) { Active = cs.Active });
                }
            }
            CitySystem.WarmDerivedCaches(state);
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
        state.MutableStaff.AddRange(save.Staff.Where(s => content.Roles.Contains(s.Role)).Select(s => LoadStaff(s, isCandidate: false)));
        state.MutableCandidates.AddRange(save.Candidates.Where(s => content.Roles.Contains(s.Role)).Select(s => LoadStaff(s, isCandidate: true)));

        // The line is kept. A half-done car stays in the shop; one nobody has started on waits parked
        // (older saves marked those as in the shop), as does a car marked in recon but not queued.
        state.MutableReconQueue.AddRange(save.ReconQueue.Where(id => state.Cars.TryGetValue(id, out var c)
            && c.Status is CarStatus.InRecon or CarStatus.OnStall or CarStatus.AwaitingStall));
        foreach (var car in state.Cars.Values)
        {
            if (car.RepairMechanicId is { } id && (!state.Staff.Any(s => s.Id == id && s.Role == "recon_tech")
                || car.ActiveReconPlan is null && !state.ReconQueue.Contains(car.Id)))
                car.RepairMechanicId = null;
        }
        foreach (var car in state.Cars.Values.Where(c => c.Status == CarStatus.InRecon
            && (c.ReconStep is null || !state.ReconQueue.Contains(c.Id))))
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
            var house = Enum.TryParse<AuctionHouseKind>(lot.House, out var parsedHouse) ? parsedHouse : AuctionHouseKind.Local;
            state.Auction.MutableLots.Add(new AuctionLot(lot.Id, lot.CarId, lot.Grade, rivals, opening, house)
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
        Specialty = s.Specialty.ToString(),
        SellingSkill = s.SellingSkill,
        NegotiationSkill = s.NegotiationSkill,
        DiagnosticsSkill = s.DiagnosticsSkill,
        RepairSkill = s.RepairSkill,
        DrivingSkill = s.DrivingSkill,
        ExperienceYears = s.ExperienceYears,
        Interviewed = s.Interviewed,
        ResumeEstimateLow = s.ResumeEstimateLow,
        ResumeEstimateHigh = s.ResumeEstimateHigh,
        SkillProgress = s.SkillProgress,
        CarsRepaired = s.CarsRepaired,
        CarsMoved = s.CarsMoved,
    };

    private static People.StaffMember LoadStaff(StaffSave s, bool isCandidate)
    {
        int fallbackScore = Math.Clamp((int)Math.Round(s.Skill * 100), 1, 100);
        int low = s.ResumeEstimateLow > 0 ? s.ResumeEstimateLow : Math.Max(1, fallbackScore - 10);
        int high = s.ResumeEstimateHigh > 0 ? s.ResumeEstimateHigh : Math.Min(100, fallbackScore + 10);
        return new People.StaffMember(s.Id, s.Name, s.Role, s.Skill, s.Traits, s.DailyWage)
        {
            HiredDay = s.HiredDay,
            Energy = s.Energy,
            Hunger = s.Hunger,
            Bladder = s.Bladder,
            BadDays = s.BadDays,
            CarsSold = s.CarsSold,
            GrossProfit = s.GrossProfit,
            Specialty = Enum.TryParse<People.StaffSpecialty>(s.Specialty, out var spec) ? spec : People.StaffSpecialty.None,
            SellingSkill = s.SellingSkill > 0 ? s.SellingSkill : fallbackScore,
            NegotiationSkill = s.NegotiationSkill > 0 ? s.NegotiationSkill : fallbackScore,
            DiagnosticsSkill = s.DiagnosticsSkill > 0 ? s.DiagnosticsSkill : fallbackScore,
            RepairSkill = s.RepairSkill > 0 ? s.RepairSkill : fallbackScore,
            DrivingSkill = s.DrivingSkill > 0 ? s.DrivingSkill : fallbackScore,
            ExperienceYears = s.ExperienceYears,
            Interviewed = !isCandidate || s.Interviewed,
            ResumeEstimateLow = low,
            ResumeEstimateHigh = high,
            SkillProgress = s.SkillProgress,
            CarsRepaired = s.CarsRepaired,
            CarsMoved = s.CarsMoved,
        };
    }

    private static CarSave SaveCar(Car car) => new()
    {
        IsFactoryNew = car.IsFactoryNew,
        BuyersGuide = car.BuyersGuide.ToString(),
        DiscloseProblems = car.DiscloseProblems,
        Id = car.Id,
        Vin = car.Vin,
        TitleBrand = car.TitleBrand,
        ModelId = car.ModelId,
        ModelYearSpecId = car.ModelYearSpecId,
        Year = car.Year,
        Mileage = car.Mileage,
        ActualMileage = car.ActualMileage,
        Condition = car.Condition,
        PaintId = car.PaintId,
        Defects = car.Defects.Select(d => new CarDefectSave(d.DefectId, d.Known)).ToList(),
        Parts = car.Parts.Select(p => new PartStateSave(
            p.Health,
            p.FaultState.ToString(),
            p.QualityTier.ToString(),
            p.InstalledMileage,
            p.LastServicedMileage,
            p.Knowledge.ToString(),
            p.QuirkCured,
            VehicleComponentCatalog.ToContentId(p.PartId),
            p.ExactHealth,
            p.PatchedDay,
            p.CheckedHealth)).ToList(),
        OwnerHistory = car.OwnerHistory.Select(o => o.ToString()).ToList(),
        TitleHistory = car.TitleHistory.Select(t => new CarTitleEntrySave(t.PersonId, t.OwnerName, t.RoleNote, t.FromYear, t.ToYear, t.Event, t.Price,
            t.MilesDriven, t.OdometerAtEnd, t.IncidentSummary, t.TitleStatus)).ToList(),
        ObservedSymptoms = car.ObservedSymptoms.ToList(),
        ActiveQuirkIds = car.ActiveQuirkIds.ToList(),
        BatteryFlat = car.BatteryFlat,
        LotPuddleType = car.LotPuddleType,
        DaysSinceStarted = car.DaysSinceStarted,
        PriorLifeCascadesCount = car.PriorLifeCascadesCount,
        PurchaseCost = car.PurchaseCost,
        AuctionBuyerFee = car.AuctionBuyerFee,
        BookValueAtPurchase = car.BookValueAtPurchase,
        FloorplanOwed = car.FloorplanOwed,
        InterestPaid = car.InterestPaid,
        ReconSpent = car.ReconSpent,
        ReconDefectsFound = car.ReconDefectsFound,
        ReconDefectsFixed = car.ReconDefectsFixed,
        CurtailmentPaid = car.CurtailmentPaid,
        ReconInspected = car.ReconInspected,
        Detailed = car.Detailed,
        ShopChecked = car.ShopChecked,
        ReconStep = car.ReconStep,
        ReconTicksLeft = car.ReconTicksLeft,
        RepairMechanicId = car.RepairMechanicId,
        DeepTeardownRequested = car.DeepTeardownRequested,
        WaitingForPartsUntilDay = car.WaitingForPartsUntilDay,
        SubletShopType = car.SubletShopType,
        SubletReturnDay = car.SubletReturnDay,
        AuctionReserve = car.AuctionReserve,
        ArbitrationUntilDay = car.ArbitrationUntilDay,
        AnnouncedAtSale = car.AnnouncedAtSale.ToList(),
        ActiveReconPlan = car.ActiveReconPlan is { } plan
            ? new ReconPlanSave(
                plan.Items.Select(i => new ReconPlanItemSave(
                    VehicleComponentCatalog.ToContentId(i.PartId),
                    i.Tier.ToString(),
                    i.EstimatedCost,
                    i.LaborHours,
                    i.ProjectedRetailGain,
                    i.IsMisdiagnosis,
                    i.ActualRootPartId is { } arp ? VehicleComponentCatalog.ToContentId(arp) : null,
                    i.Completed,
                    i.StockKitCredit,
                    i.ManuallyEdited)).ToList(),
                plan.DeepTeardown,
                plan.AwaitingApproval,
                plan.EstimatedTotalCost,
                plan.ProjectedRetailGain,
                plan.DiagnosedCount,
                plan.MisdiagnosedCount)
            : null,
        AcquiredDay = car.AcquiredDay,
        StickerPrice = car.StickerPrice,
        PricedAtValue = car.PricedAtValue,
        HeldOffSale = car.HeldOffSale,
        SkipMarkdowns = car.SkipMarkdowns,
        SkipAutoWholesale = car.SkipAutoWholesale,
        HeldForStandard = car.HeldForStandard,
        IsTradeIn = car.IsTradeIn,
        IsServiceVehicle = car.IsServiceVehicle,
        ServiceRole = car.ServiceRole,
        Status = car.Status.ToString(),
        StallId = car.StallId,
    };

    private static Car LoadCar(ContentDatabase content, WorldCatalog catalog, CarSave save)
    {
        if (catalog.FindModel(save.ModelId) is null && !content.CarModels.Contains(save.ModelId))
        {
            throw new SaveLoadException($"The save has a car model '{save.ModelId}' this game doesn't have.");
        }

        int miles = save.ActualMileage > 0 ? save.ActualMileage : save.Mileage;
        var defects = save.Defects
            .Where(d => content.Defects.Contains(d.Id))
            .Select(d => new CarDefect(d.Id, d.Known));
        var car = new Car(save.Id, save.ModelId, save.Year, miles, save.Condition, save.PaintId, defects)
        {
            IsFactoryNew = save.IsFactoryNew,
            BuyersGuide = Enum.TryParse<BuyersGuide>(save.BuyersGuide, out var buyersGuide) ? buyersGuide : BuyersGuide.AsIs,
            DiscloseProblems = save.DiscloseProblems,
            ModelYearSpecId = save.ModelYearSpecId,
            Vin = save.Vin,
            TitleBrand = string.IsNullOrEmpty(save.TitleBrand) ? "Clean" : save.TitleBrand,
            BatteryFlat = save.BatteryFlat,
            LotPuddleType = save.LotPuddleType,
            DaysSinceStarted = save.DaysSinceStarted,
            PriorLifeCascadesCount = save.PriorLifeCascadesCount,
            PurchaseCost = save.PurchaseCost,
            AuctionBuyerFee = save.AuctionBuyerFee,
            BookValueAtPurchase = save.BookValueAtPurchase,
            FloorplanOwed = save.FloorplanOwed,
            InterestPaid = save.InterestPaid,
            ReconSpent = save.ReconSpent,
            ReconDefectsFound = save.ReconDefectsFound,
            ReconDefectsFixed = save.ReconDefectsFixed,
            CurtailmentPaid = save.CurtailmentPaid,
            ReconInspected = save.ReconInspected,
            Detailed = save.Detailed,
            // Older saves: a finished inspection with no work in progress counts as one standard visit.
            ShopChecked = save.ShopChecked
                ?? (save.ReconInspected && save.ReconStep is null ? ShopCheck.Standard : ShopCheck.None),
            ReconStep = save.ReconStep,
            ReconTicksLeft = Math.Max(0, save.ReconTicksLeft),
            RepairMechanicId = save.RepairMechanicId,
            DeepTeardownRequested = save.DeepTeardownRequested,
            WaitingForPartsUntilDay = save.WaitingForPartsUntilDay,
            SubletShopType = save.SubletShopType,
            SubletReturnDay = save.SubletReturnDay,
            AuctionReserve = save.AuctionReserve,
            ArbitrationUntilDay = save.ArbitrationUntilDay,
            AcquiredDay = save.AcquiredDay,
            StickerPrice = save.StickerPrice,
            PricedAtValue = Math.Max(0, save.PricedAtValue),
            HeldOffSale = save.HeldOffSale,
            SkipMarkdowns = save.SkipMarkdowns,
            SkipAutoWholesale = save.SkipAutoWholesale,
            HeldForStandard = save.HeldForStandard,
            IsTradeIn = save.IsTradeIn,
            IsServiceVehicle = save.IsServiceVehicle,
            ServiceRole = save.ServiceRole,
            Status = Enum.TryParse<CarStatus>(save.Status, out var status) ? status : CarStatus.AwaitingStall,
            StallId = save.StallId,
        };
        car.MutableAnnouncedAtSale.AddRange(save.AnnouncedAtSale);

        for (int i = 0; i < save.Parts.Count; i++)
        {
            var ps = save.Parts[i];
            int idx = !string.IsNullOrEmpty(ps.PartId) && VehicleComponentCatalog.TryFromContentId(ps.PartId, out var parsedId)
                ? (int)parsedId
                : i;
            if ((uint)idx >= VehicleComponentCatalog.PartCount)
            {
                continue;
            }

            var part = car.Parts[idx];
            part.ExactHealth = ps.ExactHealth >= 0 ? Math.Clamp(ps.ExactHealth, 0, 100) : Math.Clamp(ps.Health, 0, 100);
            part.FaultState = Enum.TryParse<PartFaultState>(ps.FaultState, out var fs) ? fs : PartState.FaultForHealth(part.Health);
            part.QualityTier = Enum.TryParse<PartQualityTier>(ps.QualityTier, out var qt) ? qt : PartQualityTier.Factory;
            part.InstalledMileage = ps.InstalledMileage;
            part.LastServicedMileage = ps.LastServicedMileage;
            part.Knowledge = Enum.TryParse<PartKnowledge>(ps.Knowledge, out var kn) ? kn : PartKnowledge.Unknown;
            part.QuirkCured = ps.QuirkCured;
            part.PatchedDay = ps.PatchedDay;
            part.CheckedHealth = ps.CheckedHealth;
        }

        if (save.ActiveReconPlan is { } planSave)
        {
            var plan = new ReconPlan
            {
                DeepTeardown = planSave.DeepTeardown,
                AwaitingApproval = planSave.AwaitingApproval,
                EstimatedTotalCost = planSave.EstimatedTotalCost,
                ProjectedRetailGain = planSave.ProjectedRetailGain,
                DiagnosedCount = planSave.DiagnosedCount,
                MisdiagnosedCount = planSave.MisdiagnosedCount,
            };
            foreach (var itemSave in planSave.Items)
            {
                if (!VehicleComponentCatalog.TryFromContentId(itemSave.PartId, out var pid))
                {
                    continue;
                }

                PartId? actualRoot = itemSave.ActualRootPartId is not null
                                     && VehicleComponentCatalog.TryFromContentId(itemSave.ActualRootPartId, out var parsedActual)
                    ? parsedActual
                    : null;
                var tier = Enum.TryParse<RepairTier>(itemSave.Tier, out var parsedTier) ? parsedTier : RepairTier.Oem;
                plan.MutableItems.Add(new ReconPlanItem(
                    pid,
                    tier,
                    itemSave.EstimatedCost,
                    itemSave.LaborHours,
                    itemSave.ProjectedRetailGain,
                    itemSave.IsMisdiagnosis,
                    actualRoot,
                    itemSave.Completed) { StockKitCredit = itemSave.StockKitCredit, ManuallyEdited = itemSave.ManuallyEdited });
            }

            car.ActiveReconPlan = plan;
        }

        foreach (string owner in save.OwnerHistory)
        {
            if (Enum.TryParse<OwnerArchetype>(owner, out var parsedOwner))
            {
                car.MutableOwnerHistory.Add(parsedOwner);
            }
        }

        foreach (var title in save.TitleHistory)
        {
            car.MutableTitleHistory.Add(new CarTitleEntry(
                title.PersonId, title.OwnerName, title.RoleNote, title.FromYear, title.ToYear, title.Event, title.Price,
                title.MilesDriven, title.OdometerAtEnd, title.IncidentSummary,
                string.IsNullOrEmpty(title.TitleStatus) ? "Clean" : title.TitleStatus));
        }

        foreach (string sym in save.ObservedSymptoms)
        {
            car.AddObservedSymptom(sym);
        }

        foreach (string q in save.ActiveQuirkIds)
        {
            car.MutableActiveQuirkIds.Add(q);
        }

        return car;
    }
}
