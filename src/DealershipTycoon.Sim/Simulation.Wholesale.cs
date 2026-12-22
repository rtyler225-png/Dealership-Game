using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim;

public sealed partial class Simulation
{
    public int NextBillingDay => Clock.Tick % SimTime.TicksPerDay == 0 ? Today : Today + 1;

    public IReadOnlyList<CashOutlook> UpcomingBills()
    {
        var schedule = new CashOutlook[CashOutlook.Days];
        DailySystem.EstimateCashOutlook(this, schedule);
        return schedule;
    }

    public int? UpcomingPaydownDay(Car car) => DailySystem.UpcomingPaydownDay(this, car);

    public (long Interest, long Paydown) NextWeekCarLoan(Car car) =>
        DailySystem.ProjectCarLoan(this, car, NextBillingDay, CashOutlook.Days);

    internal DealerQuote? ManualDealerQuote(int id)
    {
        if (FindCar(id) is not { Status: CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon } car
            || HasShopper(id)) return null;
        return new(id, Guide.Wholesale(car), car.FloorplanOwed, car.TotalInvested,
            IsAwaitingRepair(car) || car.Status == CarStatus.InRecon, car.IsServiceVehicle);
    }

    public DealerComparison CompareDealerSale(IEnumerable<int> carIds)
    {
        var ids = carIds.Distinct().ToArray();
        var quotes = new List<DealerQuote>();
        long interest = 0, principal = 0;
        foreach (int id in ids)
        {
            if (ManualDealerQuote(id) is not { } quote || (ids.Length > 1 && quote.ServiceVehicle)) continue;
            quotes.Add(quote);
            if (State.Rules.Sandbox) continue;
            var bill = NextWeekCarLoan(Cars[id]);
            interest += bill.Interest;
            principal += bill.Paydown;
        }
        return new(quotes.AsReadOnly(), ids.Length - quotes.Count, interest, principal, GetCashOutlook().CashAfterBills);
    }

    public IReadOnlyList<CashRecoverySale> PreviewDealerSales() =>
        DealerSales(NextBillingDay, projectBill: true).ToArray();

    private IEnumerable<CashRecoverySale> DealerSales(int day, bool projectBill, IReadOnlySet<int>? specialistReturns = null)
    {
        var rule = State.Rules.AutoWholesale;
        int remaining = rule.DailyLimit;
        foreach (var car in Cars.Values.Where(c => c.DaysInStock(day) >= rule.StartDays
                     && !c.IsFactoryNew && !c.SkipAutoWholesale && specialistReturns?.Contains(c.Id) != true
                     && IsForSale(c) && !HasShopper(c.Id))
                 .OrderBy(c => c.AcquiredDay).ThenBy(c => c.Id))
        {
            var bill = projectBill ? DailySystem.ProjectCarLoan(this, car, day, 1) : default;
            long offer = Guide.Wholesale(car);
            long profit = offer - car.TotalInvested - bill.Interest;
            long cash = offer - (car.FloorplanOwed - bill.Paydown);
            if (profit < rule.MinimumGross || cash < 0) continue;
            yield return new CashRecoverySale(car.Id, cash, profit);
            if (--remaining == 0) yield break;
        }
    }

    internal void ApplyScheduledWholesale(IReadOnlySet<int>? specialistReturns = null)
    {
        if (!State.Rules.AutoWholesale.Enabled) return;
        // Midnight interest and principal have already posted. Settle through the ordinary disposal path.
        var ids = DealerSales(Today, projectBill: false, specialistReturns).Select(s => s.CarId).ToArray();
        if (ids.Length == 0) return;
        var sales = new List<(Car Car, long Payoff, long Price, long Gross)>();
        BulkAction.Run(this, BulkAction.AutoWholesale, ids, id =>
        {
            var car = Cars[id];
            long payoff = car.FloorplanOwed;
            var result = new WholesaleCarCommand(id).Execute(this);
            if (result.Succeeded)
            {
                var sale = Ledger.Disposals[^1];
                sales.Add((car, payoff, sale.Price, sale.Profit));
            }
            return result;
        });
        if (sales.Count > 0) Catalog.WorldHistory.RecordDealerSales(this, sales);
    }
}
