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

    private StockReason StockBlock(Car car, bool skip)
    {
        if (car.IsServiceVehicle) return StockReason.Service;
        if (car.IsFactoryNew) return StockReason.FactoryNew;
        if (skip) return StockReason.Protected;
        if (car.Status == CarStatus.Sublet) return StockReason.Specialist;
        if (car.Status == CarStatus.InRecon || IsAwaitingRepair(car)) return StockReason.Repairs;
        if (!IsForSale(car)) return StockReason.OffSale;
        return HasShopper(car.Id) ? StockReason.Shopper : StockReason.Eligible;
    }

    private StockDecision DealerCheck(Car car, int day, bool projectBill)
    {
        var rule = State.Rules.AutoWholesale;
        var block = StockBlock(car, car.SkipAutoWholesale);
        if (block != StockReason.Eligible) return new(block);
        int wait = rule.StartDays - car.DaysInStock(day);
        if (wait > 0) return new(StockReason.TooYoung, wait);
        var bill = projectBill ? DailySystem.ProjectCarLoan(this, car, day, 1) : default;
        long offer = Guide.Wholesale(car);
        long profit = offer - car.TotalInvested - bill.Interest;
        long cash = offer - (car.FloorplanOwed - bill.Paydown);
        var reason = cash < 0 ? StockReason.BelowPayoff
            : profit < rule.MinimumGross ? StockReason.GrossFloor : StockReason.Eligible;
        return new(reason, Gross: profit, CashAfterPayoff: cash);
    }

    private IEnumerable<(Car Car, StockDecision Decision)> DealerReviews(int day, bool projectBill,
        IReadOnlySet<int>? specialistReturns = null, bool includeSkipped = false)
    {
        int remaining = State.Rules.AutoWholesale.DailyLimit;
        foreach (var car in Cars.Values.OrderBy(c => c.AcquiredDay).ThenBy(c => c.Id))
        {
            if (specialistReturns?.Contains(car.Id) == true) continue;
            var decision = DealerCheck(car, day, projectBill);
            if (decision.Eligible)
            {
                if (remaining == 0) decision = decision with { Reason = StockReason.DailyLimit };
                else remaining--;
            }
            if (includeSkipped || decision.Eligible) yield return (car, decision);
            if (!includeSkipped && remaining == 0) yield break;
        }
    }

    public IReadOnlyDictionary<int, StockReview> ReviewStock() =>
        DealerReviews(NextBillingDay, true, includeSkipped: true).ToDictionary(x => x.Car.Id, x => ReviewStock(x.Car, x.Decision));

    public StockReview ReviewStock(Car car)
    {
        var dealer = DealerCheck(car, NextBillingDay, true);
        if (dealer.Eligible && !PreviewDealerSales().Any(s => s.CarId == car.Id))
            dealer = dealer with { Reason = StockReason.DailyLimit };
        return ReviewStock(car, dealer);
    }

    private StockReview ReviewStock(Car car, StockDecision dealer) => new(dealer,
        State.Rules.AutoWholesale.Enabled && dealer.Eligible ? new(StockReason.DealerFirst)
            : MarkdownCheck(car, NextBillingDay, true));

    private IEnumerable<CashRecoverySale> DealerSales(int day, bool projectBill, IReadOnlySet<int>? specialistReturns = null)
    {
        foreach (var (car, decision) in DealerReviews(day, projectBill, specialistReturns))
            yield return new CashRecoverySale(car.Id, decision.CashAfterPayoff, decision.Gross);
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
