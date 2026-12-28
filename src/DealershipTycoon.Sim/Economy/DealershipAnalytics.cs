using System.Globalization;
using System.Text;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.State;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Economy;

public sealed record AnalyticsKpis
{
    public long Cash { get; init; }
    public long NetWorth { get; init; }
    public long TotalDebt { get; init; }
    public long StoreLoansReceivable { get; init; }
    public int CreditScore { get; init; }
    public string CreditRating { get; init; } = string.Empty;
    public double ReputationPct { get; init; }
    public double FloorplanUtilizationPct { get; init; }
    public long CashDeltaPeriod { get; init; }
    public long NetWorthDeltaPeriod { get; init; }
    public long MonthProfit { get; init; }
    public long PrevMonthProfit { get; init; }
    public int TotalRetailSold { get; init; }
    public int MonthRetailSold { get; init; }
    public long AvgRetailProfit { get; init; }
    public double AvgMarginPct { get; init; }
    public double AvgDaysToSell { get; init; }
    public double ConversionRatePct { get; init; }
    public int RetailSoldWindow { get; init; }
    public int WalkoutsWindow { get; init; }
}

public sealed record MonthlySpreadsheetRow
{
    public string Label { get; init; } = string.Empty;
    public bool IsSummary { get; init; }
    public bool IsCount { get; init; }
    public IReadOnlyList<long> MonthValues { get; init; } = [];
    public long Total { get; init; }
    public double? SharePct { get; init; }
}

public sealed record MonthlySpreadsheet
{
    public bool CashLedgerMode { get; init; }
    public IReadOnlyList<string> MonthHeaders { get; init; } = [];
    public IReadOnlyList<MonthlySpreadsheetRow> Rows { get; init; } = [];

    public string ToTsv()
    {
        var sb = new StringBuilder();
        sb.Append("Category");
        foreach (string h in MonthHeaders)
        {
            sb.Append('\t').Append(h);
        }
        sb.AppendLine("\tTotal\tShare %");

        foreach (var row in Rows)
        {
            sb.Append(row.Label);
            foreach (long val in row.MonthValues)
            {
                sb.Append('\t').Append(val.ToString(CultureInfo.InvariantCulture));
            }
            sb.Append('\t').Append(row.Total.ToString(CultureInfo.InvariantCulture));
            sb.Append('\t').Append(row.SharePct is { } pct ? $"{pct:0.0}%" : string.Empty);
            sb.AppendLine();
        }

        return sb.ToString();
    }
}

public sealed record BreakdownSlice(string Label, long Amount, double SharePct, string ColorKey);

public sealed record MonthlyBarPoint(string Label, long GrossCarProfit, long OperatingCosts, long NetProfit, int RetailCount);

public sealed record FunnelReason(string Reason, int Count, double SharePct);

public sealed record ConversionFunnel
{
    public int RetailSold { get; init; }
    public int Walkouts { get; init; }
    public int TotalShoppers => RetailSold + Walkouts;
    public double ConversionPct => TotalShoppers > 0 ? RetailSold * 100.0 / TotalShoppers : 0.0;
    public IReadOnlyList<FunnelReason> Reasons { get; init; } = [];
}

public sealed record SegmentPerformanceRow
{
    public string Segment { get; init; } = string.Empty;
    public int RetailSold { get; init; }
    public int WholesaleSold { get; init; }
    public long AvgSalePrice { get; init; }
    public long TotalProfit { get; init; }
    public long AvgProfit { get; init; }
    public double AvgMarginPct { get; init; }
    public double AvgDaysInStock { get; init; }
    public int InStockNow { get; init; }
}

public sealed record StaffPerformanceRow
{
    public int StaffId { get; init; }
    public int PersonProfileId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public string RoleLabel { get; init; } = string.Empty;
    public int SkillScore { get; init; }
    public int DaysEmployed { get; init; }
    public long DailyWage { get; init; }
    public long EstWagesPaid { get; init; }
    public int CarsSold { get; init; }
    public int CarsRepaired { get; init; }
    public int CarsMoved { get; init; }
    public int HandledCount { get; init; }
    public long GrossProfit { get; init; }
    public long EstNetContribution { get; init; }
    public double LowestNeed { get; init; }
}

public sealed record LoanPortfolioSummary
{
    public int TotalLoans { get; init; }
    public int OpenOnTime { get; init; }
    public int OpenBehind { get; init; }
    public int Towing { get; init; }
    public int PaidOff { get; init; }
    public int Sold { get; init; }
    public int Repossessed { get; init; }
    public int Lost { get; init; }
    public long TotalReceivable { get; init; }
    public long TotalCollected { get; init; }
    public long TotalWrittenOff { get; init; }
    public double ActiveApr { get; init; }
}

public sealed record BalanceSheetSummary
{
    public long Cash { get; init; }
    public long InventoryCost { get; init; }
    public long InventoryRetailValue { get; init; }
    public long StoreLoansReceivable { get; init; }
    public long FloorplanDebt { get; init; }
    public long BankLoanDebt { get; init; }
    public long TotalAssets => Cash + InventoryCost + StoreLoansReceivable;
    public long TotalLiabilities => FloorplanDebt + BankLoanDebt;
    public long NetWorth => TotalAssets - TotalLiabilities;
}

/// <summary>
/// Pure-C# analytics engine aggregating daily snapshots, multi-month P&amp;L spreadsheets,
/// shopper conversion funnels, segment ROI, loan portfolios, and staff contribution metrics.
/// </summary>
public static class DealershipAnalytics
{
    internal static void RecordSnapshot(Simulation sim)
    {
        var snap = CaptureLiveSnapshot(sim, sim.Today);
        UpsertSnapshot(sim.State.MutableDailyHistory, snap);
    }

    internal static void FinalizePreviousDayAndRecordToday(Simulation sim)
    {
        if (sim.Today > 0)
        {
            int prevDay = sim.Today - 1;
            var history = sim.State.MutableDailyHistory;
            int idx = history.FindIndex(s => s.DayIndex == prevDay);
            if (idx >= 0)
            {
                var flows = ComputeDayFlows(sim.State, prevDay);
                history[idx] = history[idx] with
                {
                    RetailSoldToday = flows.RetailSold,
                    OtherDisposalsToday = flows.OtherDisposals,
                    RevenueToday = flows.Revenue,
                    GrossCarProfitToday = flows.GrossCarProfit,
                    OperatingCostsToday = flows.OperatingCosts,
                    NetProfitToday = flows.NetProfit,
                    WalkoutsToday = flows.Walkouts,
                };
            }
            else
            {
                // Backfill missing previous day using live state stock/balances as best estimate if skipped.
                var prevSnap = CaptureLiveSnapshot(sim, prevDay);
                UpsertSnapshot(history, prevSnap);
            }
        }

        RecordSnapshot(sim);
    }

    internal static void BackfillLegacy(SimState state)
    {
        state.MutableDailyHistory.Clear();
        int today = Math.Max(0, state.Clock.DayIndex);

        var netCashByDay = new Dictionary<int, long>();
        foreach (var entry in state.Ledger.Entries)
        {
            netCashByDay[entry.DayIndex] = netCashByDay.GetValueOrDefault(entry.DayIndex) + entry.Amount;
        }

        // Walk backward from current cash at end of today to reconstruct cash at end of each day.
        var cashByDay = new long[today + 1];
        long runningCash = state.Ledger.Cash;
        for (int day = today; day >= 0; day--)
        {
            cashByDay[day] = runningCash;
            runningCash -= netCashByDay.GetValueOrDefault(day);
        }

        long currentInvCost = state.Cars.Values.Where(c => !c.IsServiceVehicle).Sum(c => c.TotalInvested);
        long currentInvRetail = state.Cars.Values.Where(c => !c.IsServiceVehicle).Sum(c => c.StickerPrice > 0 ? c.StickerPrice : c.BookValueAtPurchase);
        long currentReceivable = state.Loans.Where(l => l.Status is LoanStatus.Open or LoanStatus.Towing).Sum(l => l.Owed);
        long currentBankDebt = state.BankLoans.Where(l => l.Status == BankLoanStatus.Active).Sum(l => l.RemainingBalance);
        int currentStock = state.Cars.Values.Count(c => !c.IsServiceVehicle);

        for (int day = 0; day <= today; day++)
        {
            var flows = ComputeDayFlows(state, day);
            bool isToday = day == today;
            state.MutableDailyHistory.Add(new DailySnapshot
            {
                DayIndex = day,
                Cash = cashByDay[day],
                InventoryCost = isToday ? currentInvCost : 0,
                InventoryRetailValue = isToday ? currentInvRetail : 0,
                FloorplanBalance = isToday ? state.Ledger.FloorplanBalance : 0,
                FloorplanLimit = state.Ledger.FloorplanLimit,
                BankLoanDebt = isToday ? currentBankDebt : 0,
                StoreLoansReceivable = isToday ? currentReceivable : 0,
                CreditScore = state.Ledger.CreditScore,
                Reputation = state.Reputation,
                CarsInStock = isToday ? currentStock : 0,
                StaffCount = isToday ? state.Staff.Count : 0,
                RetailSoldToday = flows.RetailSold,
                OtherDisposalsToday = flows.OtherDisposals,
                RevenueToday = flows.Revenue,
                GrossCarProfitToday = flows.GrossCarProfit,
                OperatingCostsToday = flows.OperatingCosts,
                NetProfitToday = flows.NetProfit,
                WalkoutsToday = flows.Walkouts,
            });
        }
    }

    private static void UpsertSnapshot(List<DailySnapshot> history, DailySnapshot snap)
    {
        for (int i = history.Count - 1; i >= 0; i--)
        {
            if (history[i].DayIndex == snap.DayIndex)
            {
                history[i] = snap;
                return;
            }
            if (history[i].DayIndex < snap.DayIndex)
            {
                history.Insert(i + 1, snap);
                return;
            }
        }
        history.Insert(0, snap);
    }

    private static DailySnapshot CaptureLiveSnapshot(Simulation sim, int day)
    {
        var state = sim.State;
        var flows = ComputeDayFlows(state, day);
        long invCost = 0;
        long invRetail = 0;
        int stockCount = 0;
        foreach (var car in state.Cars.Values)
        {
            if (car.IsServiceVehicle) continue;
            stockCount++;
            invCost += car.TotalInvested;
            long val = car.StickerPrice > 0 ? car.StickerPrice : sim.Guide.Retail(car);
            invRetail += val;
        }

        long receivables = state.Loans
            .Where(l => l.Status is LoanStatus.Open or LoanStatus.Towing)
            .Sum(l => l.Owed);
        long bankDebt = state.BankLoans
            .Where(l => l.Status == BankLoanStatus.Active)
            .Sum(l => l.RemainingBalance);

        return new DailySnapshot
        {
            DayIndex = day,
            Cash = state.Ledger.Cash,
            InventoryCost = invCost,
            InventoryRetailValue = invRetail,
            FloorplanBalance = state.Ledger.FloorplanBalance,
            FloorplanLimit = state.Ledger.FloorplanLimit,
            BankLoanDebt = bankDebt,
            StoreLoansReceivable = receivables,
            CreditScore = state.Ledger.CreditScore,
            Reputation = state.Reputation,
            CarsInStock = stockCount,
            StaffCount = state.Staff.Count,
            RetailSoldToday = flows.RetailSold,
            OtherDisposalsToday = flows.OtherDisposals,
            RevenueToday = flows.Revenue,
            GrossCarProfitToday = flows.GrossCarProfit,
            OperatingCostsToday = flows.OperatingCosts,
            NetProfitToday = flows.NetProfit,
            WalkoutsToday = flows.Walkouts,
        };
    }

    private readonly record struct DayFlows(
        int RetailSold,
        int OtherDisposals,
        long Revenue,
        long GrossCarProfit,
        long OperatingCosts,
        long NetProfit,
        int Walkouts);

    private static DayFlows ComputeDayFlows(SimState state, int day)
    {
        int retail = 0;
        int other = 0;
        long carProfit = 0;
        foreach (var d in state.Ledger.Disposals)
        {
            if (d.DayIndex != day) continue;
            if (d.Kind == DisposalKind.Retail) retail++;
            else if (!d.IsNoteSale) other++;
            carProfit += d.Profit;
        }

        long revenue = 0;
        long runningSigned = 0;
        foreach (var e in state.Ledger.Entries)
        {
            if (e.DayIndex != day) continue;
            if (e.Amount > 0 && e.Category is LedgerCategory.CarSales or LedgerCategory.Wholesale or LedgerCategory.LoanPayments)
            {
                revenue += e.Amount;
            }
            if (IsOperatingCost(e.Category))
            {
                runningSigned += e.Amount;
            }
        }

        int walkouts = 0;
        foreach (var dep in state.ShopperDepartures)
        {
            if (dep.Day == day) walkouts += dep.Count;
        }

        return new DayFlows(retail, other, revenue, carProfit, -runningSigned, carProfit + runningSigned, walkouts);
    }

    public static IReadOnlyList<DailySnapshot> BuildTimeline(Simulation sim, int? maxDays = null)
    {
        var liveToday = CaptureLiveSnapshot(sim, sim.Today);
        var list = new List<DailySnapshot>(sim.State.DailyHistory.Count + 1);
        bool replacedToday = false;
        foreach (var snap in sim.State.DailyHistory)
        {
            if (snap.DayIndex == sim.Today)
            {
                list.Add(liveToday);
                replacedToday = true;
            }
            else if (snap.DayIndex < sim.Today)
            {
                list.Add(snap);
            }
        }
        if (!replacedToday)
        {
            list.Add(liveToday);
        }

        if (maxDays is { } cap && cap > 0 && list.Count > cap)
        {
            return list.Skip(list.Count - cap).ToList();
        }
        return list;
    }

    public static AnalyticsKpis BuildKpis(Simulation sim, int? windowDays = null)
    {
        var timeline = BuildTimeline(sim, windowDays);
        var latest = timeline.Count > 0 ? timeline[^1] : CaptureLiveSnapshot(sim, sim.Today);
        var first = timeline.Count > 0 ? timeline[0] : latest;

        var calendar = sim.Calendar;
        int thisMonth = calendar.MonthIndexOf(sim.Today);
        int prevMonth = thisMonth - 1;
        long monthProfit = ComputeMonthNetProfit(sim, thisMonth);
        long prevMonthProfit = prevMonth >= 0 ? ComputeMonthNetProfit(sim, prevMonth) : 0;

        var retailAll = sim.Ledger.Disposals.Where(d => d.Kind == DisposalKind.Retail).ToList();
        int monthRetail = retailAll.Count(d => calendar.MonthIndexOf(d.DayIndex) == thisMonth);

        long avgProfit = retailAll.Count > 0 ? retailAll.Sum(d => d.Profit) / retailAll.Count : 0;
        long totalRetailRev = retailAll.Sum(d => d.Price);
        double avgMarginPct = totalRetailRev > 0 ? retailAll.Sum(d => d.Profit) * 100.0 / totalRetailRev : 0;
        double avgDays = retailAll.Count > 0 ? retailAll.Average(d => d.DaysInStock) : 0;

        int minDay = windowDays is { } dCap && dCap > 0 ? Math.Max(0, sim.Today - dCap + 1) : 0;
        int retailWindow = sim.Ledger.Disposals.Count(d => d.Kind == DisposalKind.Retail && d.DayIndex >= minDay);
        int walkoutsWindow = sim.State.ShopperDepartures.Where(dep => dep.Day >= minDay).Sum(dep => dep.Count);
        int shoppers = retailWindow + walkoutsWindow;
        double convPct = shoppers > 0 ? retailWindow * 100.0 / shoppers : 0;

        double utilPct = latest.FloorplanLimit > 0
            ? Math.Clamp(latest.FloorplanBalance * 100.0 / latest.FloorplanLimit, 0, 100)
            : 0;

        return new AnalyticsKpis
        {
            Cash = latest.Cash,
            NetWorth = latest.NetWorth,
            TotalDebt = latest.TotalLiabilities,
            StoreLoansReceivable = latest.StoreLoansReceivable,
            CreditScore = latest.CreditScore,
            CreditRating = BankLoans.CreditRating(latest.CreditScore),
            ReputationPct = latest.Reputation * 100.0,
            FloorplanUtilizationPct = utilPct,
            CashDeltaPeriod = latest.Cash - first.Cash,
            NetWorthDeltaPeriod = latest.NetWorth - first.NetWorth,
            MonthProfit = monthProfit,
            PrevMonthProfit = prevMonthProfit,
            TotalRetailSold = retailAll.Count,
            MonthRetailSold = monthRetail,
            AvgRetailProfit = avgProfit,
            AvgMarginPct = avgMarginPct,
            AvgDaysToSell = avgDays,
            ConversionRatePct = convPct,
            RetailSoldWindow = retailWindow,
            WalkoutsWindow = walkoutsWindow,
        };
    }

    // Floorplan interest is included in a car's invested cost, which reduces gross profit on disposal.
    private static bool IsOperatingCost(LedgerCategory category) => category is LedgerCategory.Wages
        or LedgerCategory.Utilities or LedgerCategory.Advertising or LedgerCategory.Theft or LedgerCategory.Other
        or LedgerCategory.Comebacks or LedgerCategory.Repossession;

    // Start from the same totals as the cards so a short chart retains earlier sales and month profit.
    public static (double[] MonthProfit, double[] Conversion, double[] AverageRetailProfit) BuildOverviewTrends(
        Simulation sim, IReadOnlyList<DailySnapshot> timeline, AnalyticsKpis kpis)
    {
        var monthly = new List<double>();
        var conversion = new List<double>();
        var average = new List<double>();
        int month = sim.Calendar.MonthIndexOf(sim.Today);
        long profit = kpis.MonthProfit;
        int sold = kpis.RetailSoldWindow, left = kpis.WalkoutsWindow;
        var retail = sim.Ledger.Disposals.Where(d => d.Kind == DisposalKind.Retail).ToLookup(d => d.DayIndex);
        long retailProfit = retail.Sum(day => day.Sum(d => d.Profit));
        int count = kpis.TotalRetailSold;
        for (int i = timeline.Count - 1; i >= 0; i--)
        {
            var day = timeline[i];
            if (sim.Calendar.MonthIndexOf(day.DayIndex) == month)
            {
                monthly.Add(profit);
                profit -= day.NetProfitToday;
            }
            if (sold + left > 0) conversion.Add(100.0 * sold / (sold + left));
            sold -= day.RetailSoldToday;
            left -= day.WalkoutsToday;
            if (count > 0) average.Add(retailProfit / count);
            foreach (var sale in retail[day.DayIndex])
            {
                retailProfit -= sale.Profit;
                count--;
            }
        }
        monthly.Reverse();
        conversion.Reverse();
        average.Reverse();
        return (monthly.ToArray(), conversion.ToArray(), average.ToArray());
    }

    public static long ComputeMonthOperatingCosts(Simulation sim, int monthIdx) => -sim.Ledger.Entries
        .Where(e => IsOperatingCost(e.Category) && sim.Calendar.MonthIndexOf(e.DayIndex) == monthIdx)
        .Sum(e => e.Amount);

    public static long ComputeMonthNetProfit(Simulation sim, int monthIdx)
    {
        var calendar = sim.Calendar;
        long carProfit = sim.Ledger.Disposals
            .Where(d => calendar.MonthIndexOf(d.DayIndex) == monthIdx)
            .Sum(d => d.Profit);
        return carProfit - ComputeMonthOperatingCosts(sim, monthIdx);
    }

    public static MonthlySpreadsheet BuildMonthlySpreadsheet(Simulation sim, int maxMonths = 12, bool cashLedgerMode = false)
    {
        var calendar = sim.Calendar;
        int currentMonth = calendar.MonthIndexOf(sim.Today);
        int count = Math.Clamp(maxMonths, 1, currentMonth + 1);
        int startMonth = currentMonth - count + 1;
        var monthIndices = Enumerable.Range(startMonth, count).ToArray();
        var headers = monthIndices.Select(m => calendar.MonthDate(m).FormatMonthYear()).ToList();

        var timeline = BuildTimeline(sim);
        var lastSnapByMonth = new Dictionary<int, DailySnapshot>();
        foreach (var snap in timeline)
        {
            int m = calendar.MonthIndexOf(snap.DayIndex);
            lastSnapByMonth[m] = snap;
        }

        long DisposalSum(int m, Func<CarDisposal, bool> pred) =>
            sim.Ledger.Disposals.Where(d => calendar.MonthIndexOf(d.DayIndex) == m && pred(d)).Sum(d => d.Profit);

        long EntrySum(int m, params LedgerCategory[] cats) =>
            sim.Ledger.Entries.Where(e => cats.Contains(e.Category) && calendar.MonthIndexOf(e.DayIndex) == m).Sum(e => e.Amount);

        var rows = new List<MonthlySpreadsheetRow>();

        MonthlySpreadsheetRow MakeRow(string label, Func<int, long> calc, bool isSummary = false, bool isCount = false, double? shareDenom = null)
        {
            var vals = monthIndices.Select(calc).ToArray();
            long total = isCount ? vals.Sum() : vals.Sum();
            double? pct = shareDenom is { } d && Math.Abs(d) > 0.01 ? Math.Abs(total) * 100.0 / Math.Abs(d) : null;
            return new MonthlySpreadsheetRow
            {
                Label = label,
                IsSummary = isSummary,
                IsCount = isCount,
                MonthValues = vals,
                Total = total,
                SharePct = pct,
            };
        }

        if (!cashLedgerMode)
        {
            long[] retailProfits = monthIndices.Select(m => DisposalSum(m, d => d.Kind == DisposalKind.Retail)).ToArray();
            long[] wholesaleProfits = monthIndices.Select(m => DisposalSum(m, d => d.Kind is DisposalKind.Wholesale or DisposalKind.Auction or DisposalKind.Returned)).ToArray();
            long[] stolenWriteOffs = monthIndices.Select(m => DisposalSum(m, d => d.Kind is DisposalKind.Stolen or DisposalKind.WriteOff)).ToArray();
            long[] grossCarTotal = monthIndices.Select((_, i) => retailProfits[i] + wholesaleProfits[i] + stolenWriteOffs[i]).ToArray();

            long[] operatingCosts = monthIndices.Select(m => -ComputeMonthOperatingCosts(sim, m)).ToArray();
            long[] netProfit = monthIndices.Select((_, i) => grossCarTotal[i] + operatingCosts[i]).ToArray();
            long totalGrossAbs = Math.Max(1, Math.Abs(grossCarTotal.Sum()));
            long totalExpenseAbs = Math.Max(1, Math.Abs(operatingCosts.Sum()));

            rows.Add(MakeRow("Retail car profit", m => DisposalSum(m, d => d.Kind == DisposalKind.Retail), shareDenom: totalGrossAbs));
            rows.Add(MakeRow("Wholesale & auction profit", m => DisposalSum(m, d => d.Kind is DisposalKind.Wholesale or DisposalKind.Auction or DisposalKind.Returned), shareDenom: totalGrossAbs));
            rows.Add(MakeRow("Theft & loan write-offs", m => DisposalSum(m, d => d.Kind is DisposalKind.Stolen or DisposalKind.WriteOff), shareDenom: totalGrossAbs));
            rows.Add(new MonthlySpreadsheetRow { Label = "Total Car Gross Profit", IsSummary = true, MonthValues = grossCarTotal, Total = grossCarTotal.Sum() });

            rows.Add(MakeRow("Staff wages", m => EntrySum(m, LedgerCategory.Wages), shareDenom: totalExpenseAbs));
            rows.Add(MakeRow("Rent & utilities", m => EntrySum(m, LedgerCategory.Utilities), shareDenom: totalExpenseAbs));
            rows.Add(MakeRow("Advertising & marketing", m => EntrySum(m, LedgerCategory.Advertising), shareDenom: totalExpenseAbs));
            rows.Add(MakeRow("Comebacks & goodwill", m => EntrySum(m, LedgerCategory.Comebacks), shareDenom: totalExpenseAbs));
            rows.Add(MakeRow("Repossession fees", m => EntrySum(m, LedgerCategory.Repossession), shareDenom: totalExpenseAbs));
            rows.Add(MakeRow("Theft & misc running", m => EntrySum(m, LedgerCategory.Theft, LedgerCategory.Other), shareDenom: totalExpenseAbs));
            rows.Add(new MonthlySpreadsheetRow { Label = "Total Running Costs", IsSummary = true, MonthValues = operatingCosts, Total = operatingCosts.Sum() });

            rows.Add(new MonthlySpreadsheetRow { Label = "Net Operating Profit", IsSummary = true, MonthValues = netProfit, Total = netProfit.Sum() });

            long[] retailCounts = monthIndices.Select(m => (long)sim.Ledger.Disposals.Count(d => d.Kind == DisposalKind.Retail && calendar.MonthIndexOf(d.DayIndex) == m)).ToArray();
            rows.Add(new MonthlySpreadsheetRow { Label = "Retail cars sold", IsCount = true, MonthValues = retailCounts, Total = retailCounts.Sum() });
            rows.Add(MakeRow("Car loan interest paid (cash)", m => EntrySum(m, LedgerCategory.FloorplanInterest)));

            long[] endingCash = monthIndices.Select(m => lastSnapByMonth.TryGetValue(m, out var s) ? s.Cash : sim.Ledger.Cash).ToArray();
            rows.Add(new MonthlySpreadsheetRow { Label = "Ending cash balance", MonthValues = endingCash, Total = endingCash.Length > 0 ? endingCash[^1] : sim.Ledger.Cash });
            long[] endingNetWorth = monthIndices.Select(m => lastSnapByMonth.TryGetValue(m, out var s) ? s.NetWorth : sim.Ledger.Cash).ToArray();
            rows.Add(new MonthlySpreadsheetRow { Label = "Ending net worth", IsSummary = true, MonthValues = endingNetWorth, Total = endingNetWorth.Length > 0 ? endingNetWorth[^1] : sim.Ledger.Cash });
        }
        else
        {
            long[] netCash = new long[monthIndices.Length];
            var catRows = new List<(string Label, long[] Vals, long Total)>();
            foreach (var cat in Enum.GetValues<LedgerCategory>())
            {
                var vals = monthIndices.Select(m => EntrySum(m, cat)).ToArray();
                long total = vals.Sum();
                if (total == 0 && vals.All(v => v == 0)) continue;
                for (int i = 0; i < vals.Length; i++) netCash[i] += vals[i];
                catRows.Add((LedgerCategoryLabel(cat), vals, total));
            }

            long totalFlowScale = Math.Max(1, catRows.Sum(r => Math.Abs(r.Total)));
            foreach (var (label, vals, total) in catRows)
            {
                rows.Add(new MonthlySpreadsheetRow
                {
                    Label = label,
                    MonthValues = vals,
                    Total = total,
                    SharePct = Math.Abs(total) * 100.0 / totalFlowScale,
                });
            }

            rows.Add(new MonthlySpreadsheetRow
            {
                Label = "Net Change in Cash",
                IsSummary = true,
                MonthValues = netCash,
                Total = netCash.Sum(),
            });
            long[] endingCash = monthIndices.Select(m => lastSnapByMonth.TryGetValue(m, out var s) ? s.Cash : sim.Ledger.Cash).ToArray();
            rows.Add(new MonthlySpreadsheetRow
            {
                Label = "Ending cash balance",
                IsSummary = true,
                MonthValues = endingCash,
                Total = endingCash.Length > 0 ? endingCash[^1] : sim.Ledger.Cash,
            });
        }

        return new MonthlySpreadsheet
        {
            CashLedgerMode = cashLedgerMode,
            MonthHeaders = headers,
            Rows = rows,
        };
    }

    public static string LedgerCategoryLabel(LedgerCategory category) => category switch
    {
        LedgerCategory.Construction => "Building & lot expansion",
        LedgerCategory.DemolitionRefund => "Demolition refunds",
        LedgerCategory.CarSales => "Retail car sales & down payments",
        LedgerCategory.CarPurchases => "Car purchases & trade-ins",
        LedgerCategory.AuctionFees => "Auction fees",
        LedgerCategory.FactoryDelivery => "Factory delivery fees",
        LedgerCategory.Wholesale => "Wholesale & auction sales",
        LedgerCategory.Recon => "Repairs & parts stock",
        LedgerCategory.Wages => "Staff wages",
        LedgerCategory.Utilities => "Rent & utilities",
        LedgerCategory.FloorplanInterest => "Car loan interest",
        LedgerCategory.FloorplanCurtailment => "Car loan paydowns",
        LedgerCategory.FloorplanPayoff => "Car loan payoffs",
        LedgerCategory.Theft => "Theft",
        LedgerCategory.Other => "Other",
        LedgerCategory.Comebacks => "Comebacks & warranty",
        LedgerCategory.LoanPayments => "Store loan payments in",
        LedgerCategory.Repossession => "Repossession towing",
        LedgerCategory.BankLoanProceeds => "Bank loan proceeds",
        LedgerCategory.BankLoanPayments => "Bank loan payments",
        LedgerCategory.Advertising => "Advertising & marketing",
        _ => category.ToString(),
    };

    public static IReadOnlyList<BreakdownSlice> BuildExpenseBreakdown(Simulation sim, int? lastDays = null)
    {
        int minDay = lastDays is { } dCap && dCap > 0 ? Math.Max(0, sim.Today - dCap + 1) : 0;
        long SumNeg(params LedgerCategory[] cats) =>
            sim.Ledger.Entries
                .Where(e => e.DayIndex >= minDay && e.Amount < 0 && cats.Contains(e.Category))
                .Sum(e => -e.Amount);

        var raw = new List<(string Label, long Amount, string Key)>
        {
            ("Wages", SumNeg(LedgerCategory.Wages), "wages"),
            ("Repairs & parts", SumNeg(LedgerCategory.Recon), "recon"),
            ("Rent & utilities", SumNeg(LedgerCategory.Utilities), "upkeep"),
            ("Advertising", SumNeg(LedgerCategory.Advertising), "advertising"),
            ("Car loan interest", SumNeg(LedgerCategory.FloorplanInterest), "interest"),
            ("Bank loan payments", SumNeg(LedgerCategory.BankLoanPayments), "bank"),
            ("Comebacks & repo", SumNeg(LedgerCategory.Comebacks, LedgerCategory.Repossession), "comebacks"),
            ("Factory delivery fees", SumNeg(LedgerCategory.FactoryDelivery), "factory_delivery"),
            ("Auction fees & other", SumNeg(LedgerCategory.AuctionFees, LedgerCategory.Theft, LedgerCategory.Other), "other"),
        }.Where(x => x.Amount > 0).OrderByDescending(x => x.Amount).ToList();

        long total = raw.Sum(x => x.Amount);
        if (total <= 0) return [];
        return raw.Select(x => new BreakdownSlice(x.Label, x.Amount, x.Amount * 100.0 / total, x.Key)).ToList();
    }

    public static IReadOnlyList<BreakdownSlice> BuildRevenueBreakdown(Simulation sim, int? lastDays = null)
    {
        int minDay = lastDays is { } dCap && dCap > 0 ? Math.Max(0, sim.Today - dCap + 1) : 0;
        long retailReceipts = sim.Ledger.Entries
            .Where(e => e.DayIndex >= minDay && e.Amount > 0 && e.Category == LedgerCategory.CarSales)
            .Sum(e => e.Amount);
        // Loan disposals book the full contract. Only the down payment is received at the sale.
        long storeLoanDowns = sim.Loans.Where(loan => loan.SoldDay >= minDay).Sum(loan => loan.DownPayment);
        long loanPaymentsIn = sim.Ledger.Entries
            .Where(e => e.DayIndex >= minDay && e.Amount > 0 && e.Category == LedgerCategory.LoanPayments)
            .Sum(e => e.Amount);
        long wholesaleAuction = sim.Ledger.Entries
            .Where(e => e.DayIndex >= minDay && e.Amount > 0 && e.Category == LedgerCategory.Wholesale)
            .Sum(e => e.Amount);

        var raw = new List<(string Label, long Amount, string Key)>
        {
            ("Retail cash sales", retailReceipts - storeLoanDowns, "retail_cash"),
            ("Store loan down payments", storeLoanDowns, "retail_loan"),
            ("Loan collections & note sales", loanPaymentsIn, "loan_in"),
            ("Wholesale & auction", wholesaleAuction, "wholesale"),
        }.Where(x => x.Amount > 0).OrderByDescending(x => x.Amount).ToList();

        long total = raw.Sum(x => x.Amount);
        if (total <= 0) return [];
        return raw.Select(x => new BreakdownSlice(x.Label, x.Amount, x.Amount * 100.0 / total, x.Key)).ToList();
    }

    public static IReadOnlyList<MonthlyBarPoint> BuildMonthlyComparison(Simulation sim, int maxMonths = 6)
    {
        var calendar = sim.Calendar;
        int currentMonth = calendar.MonthIndexOf(sim.Today);
        int count = Math.Clamp(maxMonths, 1, currentMonth + 1);
        int startMonth = currentMonth - count + 1;
        var list = new List<MonthlyBarPoint>(count);

        for (int m = startMonth; m <= currentMonth; m++)
        {
            long gross = sim.Ledger.Disposals.Where(d => calendar.MonthIndexOf(d.DayIndex) == m).Sum(d => d.Profit);
            long costs = ComputeMonthOperatingCosts(sim, m);
            long net = gross - costs;
            int sold = sim.Ledger.Disposals.Count(d => calendar.MonthIndexOf(d.DayIndex) == m && d.Kind == DisposalKind.Retail);
            list.Add(new MonthlyBarPoint(calendar.MonthDate(m).FormatMonthYear(), gross, costs, net, sold));
        }
        return list;
    }

    public static ConversionFunnel BuildConversionFunnel(Simulation sim, int? lastDays = null)
    {
        int minDay = lastDays is { } dCap && dCap > 0 ? Math.Max(0, sim.Today - dCap + 1) : 0;
        int retail = sim.Ledger.Disposals.Count(d => d.Kind == DisposalKind.Retail && d.DayIndex >= minDay);
        var byReason = new Dictionary<string, int>(StringComparer.Ordinal);
        int walkouts = 0;
        foreach (var dep in sim.State.ShopperDepartures)
        {
            if (dep.Day < minDay) continue;
            walkouts += dep.Count;
            string reason = string.IsNullOrWhiteSpace(dep.Reason) ? "Left without buying" : dep.Reason;
            byReason[reason] = byReason.GetValueOrDefault(reason) + dep.Count;
        }

        var sorted = byReason.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
        var reasons = new List<FunnelReason>();
        const int maxShown = 6;
        int otherCount = 0;
        for (int i = 0; i < sorted.Count; i++)
        {
            if (i < maxShown)
            {
                reasons.Add(new FunnelReason(sorted[i].Key, sorted[i].Value, walkouts > 0 ? sorted[i].Value * 100.0 / walkouts : 0));
            }
            else
            {
                otherCount += sorted[i].Value;
            }
        }
        if (otherCount > 0)
        {
            reasons.Add(new FunnelReason("Other walkout reasons", otherCount, walkouts > 0 ? otherCount * 100.0 / walkouts : 0));
        }

        return new ConversionFunnel
        {
            RetailSold = retail,
            Walkouts = walkouts,
            Reasons = reasons,
        };
    }

    public static IReadOnlyList<SegmentPerformanceRow> BuildSegmentBreakdown(Simulation sim)
    {
        string SegmentLabel(string modelId)
        {
            if (string.IsNullOrWhiteSpace(modelId)) return "Other / Legacy";
            string? body = sim.State.Catalog.FindModel(modelId)?.BodyType
                ?? (sim.Content.CarModels.TryGet(modelId, out var fixedModel) ? fixedModel.BodyType : null);
            if (string.IsNullOrWhiteSpace(body)) return "Other / Legacy";
            if (sim.Content.BodyArchetypes.TryGet(body, out var arch) && !string.IsNullOrWhiteSpace(arch.Name))
            {
                return arch.Name;
            }
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(body.Replace('_', ' '));
        }

        var map = new Dictionary<string, (int Retail, int Wholesale, long RetailRev, long TotalRev, long TotalProfit, int DaysSum, int DisposalsCount, int InStock)>(StringComparer.Ordinal);

        foreach (var d in sim.Ledger.Disposals)
        {
            string seg = SegmentLabel(d.ModelId);
            var cur = map.GetValueOrDefault(seg);
            if (d.Kind == DisposalKind.Retail) cur.Retail++;
            else if (d.Kind is DisposalKind.Wholesale or DisposalKind.Auction) cur.Wholesale++;
            if (d.Kind == DisposalKind.Retail) cur.RetailRev += d.Price;
            cur.TotalRev += d.Price;
            cur.TotalProfit += d.Profit;
            cur.DaysSum += d.DaysInStock;
            cur.DisposalsCount++;
            map[seg] = cur;
        }

        foreach (var car in sim.Cars.Values)
        {
            if (car.IsServiceVehicle) continue;
            string seg = SegmentLabel(car.ModelId);
            var cur = map.GetValueOrDefault(seg);
            cur.InStock++;
            map[seg] = cur;
        }

        return map
            .Select(kv =>
            {
                var v = kv.Value;
                int soldCount = v.Retail + v.Wholesale;
                return new SegmentPerformanceRow
                {
                    Segment = kv.Key,
                    RetailSold = v.Retail,
                    WholesaleSold = v.Wholesale,
                    AvgSalePrice = v.Retail > 0 ? v.RetailRev / v.Retail : 0,
                    TotalProfit = v.TotalProfit,
                    AvgProfit = soldCount > 0 ? v.TotalProfit / soldCount : 0,
                    AvgMarginPct = v.TotalRev > 0 ? v.TotalProfit * 100.0 / v.TotalRev : 0,
                    AvgDaysInStock = v.DisposalsCount > 0 ? (double)v.DaysSum / v.DisposalsCount : 0,
                    InStockNow = v.InStock,
                };
            })
            .OrderByDescending(r => r.TotalProfit)
            .ThenByDescending(r => r.RetailSold)
            .ThenBy(r => r.Segment, StringComparer.Ordinal)
            .ToList();
    }

    public static string SegmentRowsToTsv(IEnumerable<SegmentPerformanceRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Segment\tRetail Sold\tWholesale/Auction\tAvg Retail Price\tTotal Profit\tAvg Profit\tMargin %\tAvg Days\tIn Stock");
        foreach (var r in rows)
        {
            sb.AppendLine($"{r.Segment}\t{r.RetailSold}\t{r.WholesaleSold}\t{r.AvgSalePrice}\t{r.TotalProfit}\t{r.AvgProfit}\t{r.AvgMarginPct:0.0}%\t{r.AvgDaysInStock:0.0}\t{r.InStockNow}");
        }
        return sb.ToString();
    }

    public static IReadOnlyList<StaffPerformanceRow> BuildStaffPerformance(Simulation sim)
    {
        var staffProfiles = sim.State.PeopleRegistry.Values
            .Where(p => p.Role == PersonRoleTag.Staff)
            .GroupBy(p => p.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.Ordinal);

        return sim.Staff
            .Select(s =>
            {
                int days = Math.Max(1, sim.Today - s.HiredDay + 1);
                long estWages = days * s.DailyWage;
                int handled = s.Role switch
                {
                    "salesperson" => s.CarsSold,
                    "recon_tech" => s.CarsRepaired,
                    _ => s.CarsMoved,
                };
                string roleLabel = s.Role switch
                {
                    "salesperson" => "Sales",
                    "recon_tech" => "Tech",
                    "porter" => "Porter",
                    _ => s.Role,
                };
                long netContrib = s.Role == "salesperson" ? s.GrossProfit - estWages : -estWages;
                staffProfiles.TryGetValue(s.Name, out int profileId);
                return new StaffPerformanceRow
                {
                    StaffId = s.Id,
                    PersonProfileId = profileId,
                    Name = s.Name,
                    Role = s.Role,
                    RoleLabel = roleLabel,
                    SkillScore = s.SkillScore,
                    DaysEmployed = days,
                    DailyWage = s.DailyWage,
                    EstWagesPaid = estWages,
                    CarsSold = s.CarsSold,
                    CarsRepaired = s.CarsRepaired,
                    CarsMoved = s.CarsMoved,
                    HandledCount = handled,
                    GrossProfit = s.GrossProfit,
                    EstNetContribution = netContrib,
                    LowestNeed = s.LowestNeed,
                };
            })
            .OrderByDescending(r => r.EstNetContribution)
            .ThenByDescending(r => r.HandledCount)
            .ThenBy(r => r.Name, StringComparer.Ordinal)
            .ToList();
    }

    public static string StaffRowsToTsv(IEnumerable<StaffPerformanceRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Name\tRole\tSkill\tDays\tWage/day\tEst. Wages\tHandled\tGross Profit\tEst. Net\tLowest Need %");
        foreach (var r in rows)
        {
            sb.AppendLine($"{r.Name}\t{r.RoleLabel}\t{r.SkillScore}\t{r.DaysEmployed}\t{r.DailyWage}\t{r.EstWagesPaid}\t{r.HandledCount}\t{r.GrossProfit}\t{r.EstNetContribution}\t{r.LowestNeed:0}");
        }
        return sb.ToString();
    }

    public static LoanPortfolioSummary BuildLoanPortfolio(Simulation sim)
    {
        var loans = sim.Loans;
        int onTime = 0, behind = 0, towing = 0, paid = 0, sold = 0, repo = 0, lost = 0;
        long receivable = 0, collected = 0;

        foreach (var l in loans)
        {
            collected += l.DownPayment + l.Collected;
            receivable += l.Owed;
            switch (l.Status)
            {
                case LoanStatus.Open when l.PaymentsMissed > 0: behind++; break;
                case LoanStatus.Open: onTime++; break;
                case LoanStatus.Towing: towing++; break;
                case LoanStatus.PaidOff: paid++; break;
                case LoanStatus.Sold: sold++; break;
                case LoanStatus.Repossessed: repo++; break;
                case LoanStatus.Lost: lost++; break;
            }
        }

        long writtenOff = sim.Ledger.Disposals
            .Where(d => d.Kind == DisposalKind.WriteOff)
            .Sum(d => Math.Max(0, d.Invested - d.Price));

        return new LoanPortfolioSummary
        {
            TotalLoans = loans.Count,
            OpenOnTime = onTime,
            OpenBehind = behind,
            Towing = towing,
            PaidOff = paid,
            Sold = sold,
            Repossessed = repo,
            Lost = lost,
            TotalReceivable = receivable,
            TotalCollected = collected,
            TotalWrittenOff = writtenOff,
            ActiveApr = StoreLoans.CurrentApr(sim),
        };
    }

    public static BalanceSheetSummary BuildBalanceSheet(Simulation sim)
    {
        var snap = CaptureLiveSnapshot(sim, sim.Today);
        return new BalanceSheetSummary
        {
            Cash = snap.Cash,
            InventoryCost = snap.InventoryCost,
            InventoryRetailValue = snap.InventoryRetailValue,
            StoreLoansReceivable = snap.StoreLoansReceivable,
            FloorplanDebt = snap.FloorplanBalance,
            BankLoanDebt = snap.BankLoanDebt,
        };
    }

    public static string DealLedgerToTsv(Simulation sim, IEnumerable<CarDisposal> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Day\tDate\tType\tCar\tBuyer\tStore Loan\tDays in Stock\tPrice\tCost\tProfit");
        foreach (var d in rows)
        {
            string date = sim.Calendar.DateOf(d.DayIndex).FormatCompact(sim.Calendar.DaysPerMonth);
            sb.AppendLine($"{d.DayIndex + 1}\t{date}\t{d.Kind}\t{d.Description}\t{d.BuyerName}\t{(d.OnStoreLoan ? "Yes" : "No")}\t{d.DaysInStock}\t{d.Price}\t{d.Invested}\t{d.Profit}");
        }
        return sb.ToString();
    }
}
