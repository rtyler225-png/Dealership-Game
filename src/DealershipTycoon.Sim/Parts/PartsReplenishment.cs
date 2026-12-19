using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Events;

namespace DealershipTycoon.Sim.Parts;

public sealed record PartsReplenishment(bool Enabled, long DailyBudget, long CashReserve, IReadOnlyDictionary<string, int> Targets)
{
    public static PartsReplenishment Off { get; } = new(false, 500, 5000, new Dictionary<string, int>().AsReadOnly());

    internal bool Valid(ContentDatabase content) => DailyBudget is >= 1 and <= 1_000_000
        && CashReserve is >= 0 and <= 100_000_000 && Targets is not null && (!Enabled || Targets.Count > 0)
        && Targets.All(t => content.PartCategories.TryGet(t.Key, out _) && t.Value is >= 1 and <= 999);

    internal PartsReplenishment Snapshot() => this with { Targets = new Dictionary<string, int>(Targets).AsReadOnly() };

    /// <summary>Null uses each category's peak demand. No recorded demand leaves its existing target intact.</summary>
    public PartsReplenishment WithTargets(Simulation sim, IEnumerable<string> categories, int? fixedTarget)
    {
        if (Enabled) return this;
        var targets = new Dictionary<string, int>(Targets);
        foreach (string id in categories)
        {
            int units = fixedTarget ?? sim.PartsMarket.RecentUsage(id, sim.Today).PeakRequests;
            if (units > 0) targets[id] = units;
            else if (fixedTarget == 0) targets.Remove(id);
        }
        return this with { Targets = targets.AsReadOnly() };
    }

    public (Dictionary<string, int> Order, long Cost, string Status) Preview(Simulation sim)
    {
        var order = new Dictionary<string, int>();
        if (Targets.Count == 0) return (order, 0, "Set a target for at least one part type.");
        var market = sim.PartsMarket;
        var lines = Targets.Select(t => (Id: t.Key, Have: market.StockCount(t.Key), Target: t.Value,
            Price: OrderPartsStockCommand.UnitPrice(sim, sim.Content.PartCategories.Get(t.Key))))
            .Where(t => t.Have < t.Target && t.Price > 0).OrderBy(t => t.Id, StringComparer.Ordinal).ToArray();
        if (lines.Length == 0) return (order, 0, "All targets met.");
        int free = PartsMarketState.PartsCapacity(sim) - market.TotalStockUnits - PartsMarketState.ReservedKits(sim);
        long available = sim.Ledger.Cash <= CashReserve ? 0 : sim.Ledger.Cash - CashReserve;
        long limit = Math.Min(DailyBudget, available), cost = 0;
        // Fill the lowest available stock first. An expensive category cannot block a cheaper one.
        while (free > 0)
        {
            int lowest = int.MaxValue;
            string? next = null;
            long price = 0;
            foreach (var line in lines)
            {
                int count = line.Have + order.GetValueOrDefault(line.Id);
                if (count >= line.Target || count >= lowest || line.Price > limit - cost) continue;
                lowest = count;
                next = line.Id;
                price = line.Price;
            }
            if (next is null) break;
            order[next] = order.GetValueOrDefault(next) + 1;
            cost += price;
            free--;
        }
        string status = order.Values.Sum() == lines.Sum(l => l.Target - l.Have) ? "All targets covered."
            : free <= 0 ? "No more shelf space." : available < DailyBudget ? "Cash reserve limits purchases." : "Daily budget limits purchases.";
        return (order, cost, status);
    }

    internal void Run(Simulation sim)
    {
        if (!Enabled) return;
        var (order, cost, _) = Preview(sim);
        if (order.Count == 0 || OrderPartsStockCommand.Quote(sim, order).BlockedReason is not null) return;
        OrderPartsStockCommand.Buy(sim, order, cost);
        int units = order.Values.Sum();
        string detail = string.Join("\n", order.Select(t => $"{t.Value} × {sim.Content.PartCategories.Get(t.Key).Name}"));
        sim.State.MutableWorldHistory.Add(new(sim.Today, sim.Clock.Tick, "Inventory automation",
            $"Automatic parts order · {units} kits · ${cost:N0}", detail));
        sim.Publish(new PartsStockOrderPlaced(sim.Clock.Tick, units, order.Count, cost, Automatic: true));
    }
}
