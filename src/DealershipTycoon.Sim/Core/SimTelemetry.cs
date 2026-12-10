using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Core;

/// <summary>
/// Live-only diagnostic accumulators that emit structured daily telemetry (<c>[economy]</c>, <c>[funnel]</c>,
/// <c>[loans]</c>, <c>[city]</c>) and policy snapshots (<c>[policy]</c>). Never touches RNG or saved state.
/// </summary>
internal sealed class SimTelemetry
{
    private int _arrivalsPrime;
    private int _arrivalsLoan;
    private int _peakOnLot;
    private int _dealsStarted;
    private int _dealsFellThrough;
    private int _salesCash;
    private int _salesLoan;
    private long _salesPriceSum;
    private long _salesProfitSum;
    private int _noSpaceCount;
    private int _reconCompleted;
    private long? _previousDayCash;
    private readonly Dictionary<string, int> _walkoutReasons = new(StringComparer.Ordinal);

    public void OnEvent(Simulation sim, SimEvent simEvent)
    {
        if (!sim.Log.Enabled)
        {
            return;
        }

        switch (simEvent)
        {
            case CustomerArrived arrived:
                if (sim.FindPerson(arrived.PersonId)?.Customer?.Credit is not null) _arrivalsLoan++;
                else _arrivalsPrime++;
                _peakOnLot = Math.Max(_peakOnLot, sim.CustomersOnLot);
                break;

            case CustomerLeft { Bought: false } left:
                string key = left.Unhappy ? $"{left.Reason}!" : left.Reason;
                _walkoutReasons[key] = _walkoutReasons.GetValueOrDefault(key) + 1;
                break;

            case DealStarted:
                _dealsStarted++;
                break;

            case DealFellThrough:
                _dealsFellThrough++;
                break;

            case CarSold sold:
                if (sold.LoanId > 0) _salesLoan++;
                else _salesCash++;
                _salesPriceSum += sold.Price;
                _salesProfitSum += sold.Profit;
                break;

            case NoSpaceToMoveTo:
                _noSpaceCount++;
                break;

            case ReconFinished:
                _reconCompleted++;
                break;

            case LoanPaymentMissed missed:
                sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Loans, $"MissedPayment LoanId={missed.LoanId} Buyer={missed.BuyerName} Car={missed.Description}");
                break;

            case LoanPaidOff paidOff:
                sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Loans, $"LoanPaidOff LoanId={paidOff.LoanId} Buyer={paidOff.BuyerName}");
                break;

            case CarRepossessed repo:
                sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Loans, $"Repossessed LoanId={repo.LoanId} CarId={repo.CarId} Buyer={repo.BuyerName}");
                break;

            case LoanCarLost lost:
                sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Loans, $"LoanCarLost LoanId={lost.LoanId} Buyer={lost.BuyerName} Unpaid={lost.Unpaid}");
                break;

            case CarStolen stolen:
                sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Diag, $"Stolen CarId={stolen.CarId} Desc={stolen.Description} Invested={stolen.Invested}");
                break;

            case LicenceSuspended susp:
                sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Diag, $"LicenceSuspended UntilDay={susp.UntilDay}");
                break;
        }
    }

    public void LogPolicySnapshot(Simulation sim, string trigger)
    {
        if (!sim.Log.Enabled)
        {
            return;
        }

        sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Policy, $"Trigger={trigger} {SimLogFormatter.FormatPolicies(sim)}");
    }

    public void WriteDailySummaries(Simulation sim, int endedDay, long interest, long upkeep, long wages, long curtailments)
    {
        if (!sim.Log.Enabled)
        {
            return;
        }

        long tick = sim.Clock.Tick;
        var ledger = sim.Ledger;

        // 1. Economy & reconciled cashflow waterfall for endedDay
        var inflows = new Dictionary<LedgerCategory, long>();
        var outflows = new Dictionary<LedgerCategory, long>();
        long dayNet = 0;
        long loanPaymentsCollected = 0;
        for (int i = ledger.Entries.Count - 1; i >= 0; i--)
        {
            var entry = ledger.Entries[i];
            if (entry.DayIndex < endedDay) break;
            if (entry.DayIndex != endedDay) continue;

            dayNet += entry.Amount;
            if (entry.Category == LedgerCategory.LoanPayments && entry.Amount > 0)
            {
                loanPaymentsCollected += entry.Amount;
            }
            var bucket = entry.Amount >= 0 ? inflows : outflows;
            bucket[entry.Category] = bucket.GetValueOrDefault(entry.Category) + Math.Abs(entry.Amount);
        }

        long delta = _previousDayCash is { } prev ? ledger.Cash - prev : dayNet;
        long stockWholesale = 0;
        foreach (var c in sim.Cars.Values)
        {
            if (!c.IsServiceVehicle) stockWholesale += sim.Guide.Wholesale(c);
        }
        long bankDebt = 0;
        int openBankLoans = 0;
        foreach (var b in sim.State.BankLoans)
        {
            if (b.Status == BankLoanStatus.Active)
            {
                openBankLoans++;
                bankDebt += b.RemainingBalance;
            }
        }
        long loansReceivable = 0;
        foreach (var l in sim.Loans)
        {
            if (l.Status is LoanStatus.Open or LoanStatus.Towing)
            {
                loansReceivable += Math.Max(0, l.Financed - l.Collected);
            }
        }
        long equity = ledger.Cash + stockWholesale + loansReceivable - ledger.FloorplanBalance - bankDebt;
        double fpUtil = ledger.FloorplanLimit > 0 ? ledger.FloorplanBalance * 100.0 / ledger.FloorplanLimit : 0;

        sim.Log.Write(tick, SimLog.Categories.Economy,
            $"Day={endedDay} Cash={ledger.Cash} Delta={delta:+#;-#;0} Equity={equity} "
            + $"Floorplan={ledger.FloorplanBalance}/{ledger.FloorplanLimit} ({fpUtil:0}%) "
            + $"BankDebt={bankDebt} Credit={ledger.CreditScore} | "
            + $"In=[{FormatBuckets(inflows)}] | Out=[{FormatBuckets(outflows)}]");

        // 2. Sales funnel, stock utilization & walkouts
        int totalCars = sim.Cars.Count;
        int forSale = 0, offSale = 0, heldStd = 0, inShop = 0, awaiting = 0;
        double ratioSum = 0;
        int ratioCount = 0;
        int ageSum = 0;
        foreach (var car in sim.Cars.Values)
        {
            if (car.IsServiceVehicle) continue;
            if (sim.IsForSale(car)) forSale++;
            if (car.HeldOffSale) offSale++;
            if (car.HeldForStandard) heldStd++;
            if (car.Status == CarStatus.InRecon || sim.State.ReconQueue.Contains(car.Id)) inShop++;
            if (car.Status == CarStatus.AwaitingStall) awaiting++;
            long guide = sim.Guide.Retail(car);
            if (guide > 0 && car.StickerPrice > 0)
            {
                ratioSum += car.StickerPrice / (double)guide;
                ratioCount++;
            }
            ageSum += car.DaysInStock(sim.Today);
        }

        int freeDisp = 0, freeOff = 0;
        foreach (var floor in sim.World.Floors)
        {
            foreach (var stall in floor.Stalls)
            {
                if (!stall.IsFree) continue;
                if (stall.Role == StallRole.Display) freeDisp++;
                else if (stall.Role == StallRole.OffSale) freeOff++;
            }
        }

        int totalArrivals = _arrivalsPrime + _arrivalsLoan;
        int totalSold = _salesCash + _salesLoan;
        long avgPrice = totalSold > 0 ? _salesPriceSum / totalSold : 0;
        long avgProfit = totalSold > 0 ? _salesProfitSum / totalSold : 0;
        int totalWalkouts = _walkoutReasons.Values.Sum();
        double avgRatio = ratioCount > 0 ? ratioSum / ratioCount : 1.0;
        double avgAge = totalCars > 0 ? ageSum / (double)totalCars : 0;
        string topWalkouts = string.Join(", ", _walkoutReasons
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(6)
            .Select(kv => $"{kv.Key}={kv.Value}"));

        sim.Log.Write(tick, SimLog.Categories.Funnel,
            $"Day={endedDay} Arrivals={totalArrivals} (Prime={_arrivalsPrime} Loan={_arrivalsLoan} PeakOnLot={_peakOnLot} ExpectedHr={sim.ExpectedArrivalsPerHour:0.0}) "
            + $"Sold={totalSold} (Cash={_salesCash} Loan={_salesLoan} AvgPrice={avgPrice} AvgProfit={avgProfit}) "
            + $"Deals={_dealsStarted} (Fell={_dealsFellThrough}) ReconDone={_reconCompleted} Walkouts={totalWalkouts} TopWalkouts=[{topWalkouts}] | "
            + $"Stock={totalCars} (ForSale={forSale} OffSale={offSale} HeldStd={heldStd} InShop={inShop} Awaiting={awaiting} FreeDisp={freeDisp} FreeOff={freeOff} AvgSticker={avgRatio:0.00}x AvgAge={avgAge:0.0}d) NoSpace={_noSpaceCount}");

        // 3. Store & bank loan portfolio
        var rules = sim.State.Rules;
        if (rules.LendingEnabled || sim.Loans.Count > 0 || openBankLoans > 0)
        {
            int open = 0, behind = 0, stopped = 0, paid = 0, repo = 0, soldNotes = 0, lost = 0;
            long unpaid = 0;
            foreach (var loan in sim.Loans)
            {
                switch (loan.Status)
                {
                    case LoanStatus.Open:
                        open++;
                        unpaid += Math.Max(0, loan.Financed - loan.Collected);
                        if (loan.PaymentsMissed > 0) behind++;
                        if (loan.Stopped) stopped++;
                        break;
                    case LoanStatus.Towing:
                        behind++;
                        break;
                    case LoanStatus.PaidOff:
                        paid++;
                        break;
                    case LoanStatus.Repossessed:
                        repo++;
                        break;
                    case LoanStatus.Sold:
                        soldNotes++;
                        break;
                    case LoanStatus.Lost:
                        lost++;
                        break;
                }
            }

            sim.Log.Write(tick, SimLog.Categories.Loans,
                $"Day={endedDay} Open={open} (Behind={behind} Stopped={stopped}) Paid={paid} Repo={repo} Sold={soldNotes} Lost={lost} "
                + $"Receivable={unpaid} CollectedDay={loanPaymentsCollected} Apr={StoreLoans.CurrentApr(sim) * 100:0.0}% MinDown={rules.MinDownPercent}% Weakest={rules.WeakestCredit} "
                + $"BankOpen={openBankLoans} BankDebt={bankDebt}");
        }

        // 4. City, traffic & advertising telemetry
        var city = sim.City;
        if (city.Districts.Count > 0)
        {
            long pop = city.Districts.Sum(d => d.Population);
            int ads = city.Campaigns.Count(c => c.Active);
            long adCost = CitySystem.DailyAdvertisingCost(sim);
            double traffic = CitySystem.CurrentRoadTrafficPerHour(sim);
            double mult = CitySystem.TrafficArrivalMultiplier(sim);
            double fleet = CitySystem.OverallDealershipFleetShare(sim);
            sim.Log.Write(tick, SimLog.Categories.City,
                $"Day={endedDay} Pop={pop} InMarket={city.CachedInMarketShare:P0} Sentiment={city.CachedAvgSentiment:+0.00;-0.00;0.00} "
                + $"FleetShare={fleet:P1} RoadTraffic={traffic:0}/hr Mult={mult:0.00}x "
                + $"Ads={ads} (Cost={adCost}/d, Boost=+{Math.Min(0.65, city.CachedCampaignArrivalBoost - 1.0):P0}) "
                + $"CumTax={city.CumulativeMunicipalTax} CumPayroll={city.CumulativeLocalPayroll}");
        }

        // Reset daily counters
        _arrivalsPrime = 0;
        _arrivalsLoan = 0;
        _peakOnLot = sim.CustomersOnLot;
        _dealsStarted = 0;
        _dealsFellThrough = 0;
        _salesCash = 0;
        _salesLoan = 0;
        _salesPriceSum = 0;
        _salesProfitSum = 0;
        _noSpaceCount = 0;
        _reconCompleted = 0;
        _walkoutReasons.Clear();
        _previousDayCash = ledger.Cash;
    }

    private static string FormatBuckets(Dictionary<LedgerCategory, long> buckets)
    {
        if (buckets.Count == 0) return string.Empty;
        return string.Join(", ", buckets
            .Where(kv => kv.Value > 0)
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key.ToString(), StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={kv.Value}"));
    }
}
