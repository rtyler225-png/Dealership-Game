using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim;

public sealed partial class Simulation
{
    private IEnumerable<(Car Car, long Reduction)> MarkdownCandidates(int day, bool projectBill = false)
    {
        var rule = State.Rules.Markdowns;
        foreach (var car in Cars.Values)
        {
            if (!rule.Due(car, day) || !IsForSale(car) || HasShopper(car.Id)) continue;
            long room = car.StickerPrice - car.TotalInvested - rule.MinimumGross;
            if (projectBill)
                room -= Systems.DailySystem.ProjectCarLoan(this, car, day, 1).Interest;
            if (room <= 0) continue;
            long cut = Math.Max(1, (car.StickerPrice * rule.CutPercent + 50) / 100);
            yield return (car, Math.Min(room, cut));
        }
    }

    public IReadOnlyDictionary<int, long> PreviewPriceCuts() => PreviewCuts(NextBillingDay)
        .ToDictionary(c => c.Car.Id, c => c.Reduction);

    private IEnumerable<(Car Car, long Reduction)> PreviewCuts(int day)
    {
        var dealerSales = State.Rules.AutoWholesale.Enabled && day == NextBillingDay
            ? PreviewDealerSales().Select(s => s.CarId).ToHashSet() : null;
        return MarkdownCandidates(day, day == NextBillingDay).Where(c => dealerSales?.Contains(c.Car.Id) != true);
    }

    public (int Count, long Reduction) PreviewMarkdowns(int day)
    {
        int count = 0;
        long total = 0;
        foreach (var entry in PreviewCuts(day))
        {
            count++;
            total += entry.Reduction;
        }
        return (count, total);
    }

    internal void ApplyScheduledMarkdowns(IReadOnlySet<int>? specialistReturns = null)
    {
        if (!State.Rules.Markdowns.Enabled) return;
        var cuts = new List<(Car Car, long Before)>();
        long total = 0;
        foreach (var (car, reduction) in MarkdownCandidates(Today))
        {
            if (specialistReturns?.Contains(car.Id) == true) continue;
            cuts.Add((car, car.StickerPrice));
            SetSticker(car, car.StickerPrice - reduction);
            total += reduction;
        }
        if (cuts.Count == 0) return;
        Catalog.WorldHistory.RecordMarkdowns(this, cuts, total);
        Publish(new StockMarkedDown(Clock.Tick, cuts.Count, total));
    }
}
