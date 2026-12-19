using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim;

public sealed partial class Simulation
{
    // The preview uses today's costs. Midnight runs after interest posts and checks availability again.
    private IEnumerable<(Car Car, long Reduction)> MarkdownCandidates(int day)
    {
        var rule = State.Rules.Markdowns;
        foreach (var car in Cars.Values)
        {
            if (!rule.Due(car, day) || !IsForSale(car) || HasShopper(car.Id)) continue;
            long room = car.StickerPrice - car.TotalInvested - rule.MinimumGross;
            if (room <= 0) continue;
            long cut = Math.Max(1, (car.StickerPrice * rule.CutPercent + 50) / 100);
            yield return (car, Math.Min(room, cut));
        }
    }

    public (int Count, long Reduction) PreviewMarkdowns(int day)
    {
        int count = 0;
        long total = 0;
        var dealerSales = State.Rules.AutoWholesale.Enabled && day == NextBillingDay
            ? PreviewDealerSales().Select(s => s.CarId).ToHashSet() : null;
        foreach (var entry in MarkdownCandidates(day))
        {
            if (dealerSales?.Contains(entry.Car.Id) == true) continue;
            count++;
            total += entry.Reduction;
        }
        return (count, total);
    }

    internal void ApplyScheduledMarkdowns()
    {
        if (!State.Rules.Markdowns.Enabled) return;
        var cuts = new List<(Car Car, long Before)>();
        long total = 0;
        foreach (var (car, reduction) in MarkdownCandidates(Today))
        {
            cuts.Add((car, car.StickerPrice));
            SetSticker(car, car.StickerPrice - reduction);
            total += reduction;
        }
        if (cuts.Count == 0) return;
        Catalog.WorldHistory.RecordMarkdowns(this, cuts, total);
        Publish(new StockMarkedDown(Clock.Tick, cuts.Count, total));
    }
}
