using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class AnalyticsTests
{
    [Fact]
    public void Daily_snapshots_record_on_new_game_and_advance_each_midnight()
    {
        var sim = TestContent.NewGame(seed: 101);
        Assert.Single(sim.State.DailyHistory);
        Assert.Equal(0, sim.State.DailyHistory[0].DayIndex);

        DemoSetup.Build(sim);
        sim.ProcessCommands();

        for (int i = 0; i < SimTime.TicksPerDay * 3; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        Assert.Equal(4, sim.State.DailyHistory.Count);
        Assert.Equal([0, 1, 2, 3], sim.State.DailyHistory.Select(s => s.DayIndex).ToArray());

        var timeline = DealershipAnalytics.BuildTimeline(sim);
        Assert.Equal(4, timeline.Count);
        Assert.Equal(sim.Ledger.Cash, timeline[^1].Cash);
        Assert.Equal(sim.Ledger.CreditScore, timeline[^1].CreditScore);
    }

    [Fact]
    public void Monthly_spreadsheet_matches_profit_accounting_and_exports_tsv()
    {
        var sim = TestContent.NewGame(seed: 202);
        sim.State.Rules.MinSaleCondition = 0;

        var car = StoreLoanTests.AddUsedCar(sim);
        var buyer = CustomerSystem.Spawn(sim, loanBuyer: false)!;
        sim.CompleteSale(buyer, car, car.StickerPrice, 0);

        for (int i = 0; i < SimTime.TicksPerDay; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        int thisMonth = sim.Calendar.MonthIndexOf(sim.Today);
        var kpis = DealershipAnalytics.BuildKpis(sim);
        var trends = DealershipAnalytics.BuildOverviewTrends(sim, DealershipAnalytics.BuildTimeline(sim), kpis);
        Assert.Equal((double)kpis.MonthProfit, trends.MonthProfit[^1]);
        Assert.Equal(kpis.ConversionRatePct, trends.Conversion[^1], 6);
        Assert.Equal((double)kpis.AvgRetailProfit, trends.AverageRetailProfit[^1]);
        Assert.Equal(trends.AverageRetailProfit[0], trends.AverageRetailProfit[1]);

        long expectedProfit = DealershipAnalytics.ComputeMonthNetProfit(sim, thisMonth);
        var sheet = DealershipAnalytics.BuildMonthlySpreadsheet(sim, maxMonths: 6, cashLedgerMode: false);

        var netRow = sheet.Rows.Single(r => r.Label == "Net Operating Profit");
        Assert.Equal(expectedProfit, netRow.MonthValues[^1]);

        string tsv = sheet.ToTsv();
        Assert.Contains("Category\t", tsv);
        Assert.Contains("Net Operating Profit\t", tsv);

        var cashSheet = DealershipAnalytics.BuildMonthlySpreadsheet(sim, maxMonths: 6, cashLedgerMode: true);
        Assert.Contains(cashSheet.Rows, r => r.Label == "Net Change in Cash");
    }

    [Fact]
    public void Regional_profit_views_reconcile_costs_and_show_floorplan_interest_as_cash_paid()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "regional_late", seed: 17);
        var car = sim.Cars.Values.First(sim.IsForSale);
        const long interest = 1_000;
        car.InterestPaid += interest;
        sim.Pay(LedgerCategory.FloorplanInterest, interest, "Inventory carrying cost");
        sim.Pay(LedgerCategory.Wages, 200, "Payroll");
        sim.Pay(LedgerCategory.Advertising, 150, "Campaign");
        sim.Receive(LedgerCategory.Other, 25, "Operating refund");

        const long runningCosts = 325;
        long gross = car.StickerPrice - car.TotalInvested;
        sim.CompleteSale(CustomerSystem.Spawn(sim, loanBuyer: false)!, car, car.StickerPrice, 0);
        var monthly = Assert.Single(DealershipAnalytics.BuildMonthlyComparison(sim));
        Assert.Equal(gross, monthly.GrossCarProfit);
        Assert.Equal(runningCosts, monthly.OperatingCosts);
        Assert.Equal(gross - runningCosts, monthly.NetProfit);

        var pnl = DealershipAnalytics.BuildMonthlySpreadsheet(sim);
        Assert.Equal(-runningCosts, Assert.Single(pnl.Rows, row => row.Label == "Total Running Costs").Total);
        Assert.Equal(monthly.NetProfit, Assert.Single(pnl.Rows, row => row.Label == "Net Operating Profit").Total);
        Assert.Equal(-interest, Assert.Single(pnl.Rows, row => row.Label == "Car loan interest paid (cash)").Total);
        var cash = DealershipAnalytics.BuildMonthlySpreadsheet(sim, cashLedgerMode: true);
        Assert.Equal(-interest, Assert.Single(cash.Rows, row => row.Label == "Car loan interest").Total);

        DealershipAnalytics.RecordSnapshot(sim);
        var saved = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, saved.Version);
        Assert.Equal(runningCosts, Assert.Single(saved.Extra.DailyHistory).OperatingCostsToday);
        var historicalDay = Assert.Single(saved.Extra.DailyHistory) with { OperatingCostsToday = 1_350 };
        var legacy = saved with { Extra = saved.Extra with { DailyHistory = [historicalDay] } };
        var restored = Simulation.FromSave(TestContent.Database, legacy);
        Assert.Equal(runningCosts, Assert.Single(restored.State.DailyHistory).OperatingCostsToday);
    }

    [Fact]
    public void Conversion_funnel_and_segment_breakdown_aggregate_sales_and_walkouts()
    {
        var sim = TestContent.NewGame(seed: 303);
        sim.State.Rules.MinSaleCondition = 0;

        var car = StoreLoanTests.AddUsedCar(sim);
        var buyer = CustomerSystem.Spawn(sim, loanBuyer: false)!;
        sim.CompleteSale(buyer, car, car.StickerPrice, 0);

        sim.State.MutableShopperDepartures.Add(new People.ShopperDeparture(sim.Today, "Too expensive", 4));
        sim.State.MutableShopperDepartures.Add(new People.ShopperDeparture(sim.Today, "No financing", 2));

        var funnel = DealershipAnalytics.BuildConversionFunnel(sim);
        Assert.Equal(1, funnel.RetailSold);
        Assert.Equal(6, funnel.Walkouts);
        Assert.Equal(7, funnel.TotalShoppers);
        Assert.Equal("Too expensive", funnel.Reasons[0].Reason);
        Assert.Equal(4, funnel.Reasons[0].Count);

        var segments = DealershipAnalytics.BuildSegmentBreakdown(sim);
        Assert.NotEmpty(segments);
        Assert.Equal(1, segments.Sum(s => s.RetailSold));

        string dealsTsv = DealershipAnalytics.DealLedgerToTsv(sim, sim.Ledger.Disposals);
        Assert.Contains("Buyer\tStore Loan", dealsTsv);
    }

    [Fact]
    public void Staff_roi_and_loan_portfolio_track_only_hired_staff_and_valid_loan_states()
    {
        var sim = TestContent.NewGame(seed: 404);
        sim.State.Rules.MinSaleCondition = 0;
        InventoryTests.Run(sim, new HireCommand(sim.State.Candidates[0].Id));
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));

        var car = StoreLoanTests.AddUsedCar(sim);
        var borrower = CustomerSystem.Spawn(sim, loanBuyer: true)!;
        sim.CompleteLoanSale(borrower, car, 0);

        var staffRows = DealershipAnalytics.BuildStaffPerformance(sim);
        Assert.Single(staffRows);
        Assert.Equal(sim.Staff[0].Name, staffRows[0].Name);

        var portfolio = DealershipAnalytics.BuildLoanPortfolio(sim);
        Assert.Equal(1, portfolio.TotalLoans);
        Assert.Equal(1, portfolio.OpenOnTime);
        Assert.True(portfolio.TotalReceivable > 0);
        Assert.Contains(DealershipAnalytics.BuildRevenueBreakdown(sim), s => s.ColorKey == "retail_loan");
    }

    [Fact]
    public void Revenue_mix_counts_cash_sales_down_payments_and_note_buyouts_once()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "regional_late", seed: 17);
        var cars = sim.Cars.Values.Where(sim.IsForSale).Take(2).ToArray();
        long cashSalePrice = cars[0].StickerPrice;
        sim.CompleteSale(CustomerSystem.Spawn(sim, loanBuyer: false)!, cars[0], cashSalePrice, 0);

        Assert.True(new SetLendingPolicyCommand(true, CreditGrade.Fair, 35).Execute(sim).Succeeded);
        Assert.True(new SetStoreLoanAprCommand(0.24).Execute(sim).Succeeded);
        var loan = sim.CompleteLoanSale(CustomerSystem.Spawn(sim, loanBuyer: true)!, cars[1], 0);
        Assert.True(loan.Owed > 0);
        long outstanding = loan.Owed;
        long cashBeforeBuyout = sim.Ledger.Cash;
        Assert.True(new SellLoanCommand(loan.Id).Execute(sim).Succeeded);
        long buyout = sim.Ledger.Cash - cashBeforeBuyout;
        Assert.InRange(buyout, 1, outstanding - 1);

        var saved = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, saved.Version);
        var restored = Simulation.FromSave(TestContent.Database, saved);
        foreach (var state in new[] { sim, restored })
        {
            var slices = DealershipAnalytics.BuildRevenueBreakdown(state, lastDays: 1);
            Assert.Equal(cashSalePrice, Assert.Single(slices, slice => slice.ColorKey == "retail_cash").Amount);
            Assert.Equal(loan.DownPayment, Assert.Single(slices, slice => slice.ColorKey == "retail_loan").Amount);
            Assert.Equal(buyout, Assert.Single(slices, slice => slice.ColorKey == "loan_in").Amount);
            Assert.Equal(cashSalePrice + loan.DownPayment + buyout, slices.Sum(slice => slice.Amount));
        }
    }

    [Fact]
    public void Legacy_v35_save_backfills_daily_history_and_v36_roundtrips_exactly()
    {
        var sim = TestContent.NewGame(seed: 505);
        DemoSetup.Build(sim);
        sim.ProcessCommands();

        for (int i = 0; i < SimTime.TicksPerDay * 2; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        var v36Save = sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch };
        Assert.Equal(SaveData.CurrentVersion, v36Save.Version);
        Assert.NotEmpty(v36Save.Extra.DailyHistory);

        // Simulate loading a v35 save that had no persisted DailyHistory.
        var v35Save = v36Save with
        {
            Version = 35,
            Extra = v36Save.Extra with { DailyHistory = [] },
        };
        string v35Json = SaveSerializer.Serialize(v35Save);
        var loadedLegacy = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(v35Json));

        Assert.Equal(sim.Today + 1, loadedLegacy.State.DailyHistory.Count);
        Assert.Equal(sim.Ledger.Cash, loadedLegacy.State.DailyHistory[^1].Cash);
        Assert.Equal(0, loadedLegacy.State.DailyHistory[0].DayIndex);

        // Verify v36 save round-trips identically with zero mutation.
        string v36Json = SaveSerializer.Serialize(v36Save);
        var loadedCurrent = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(v36Json));
        string v36Resave = SaveSerializer.Serialize(loadedCurrent.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        Assert.Equal(v36Json, v36Resave);
    }
}
