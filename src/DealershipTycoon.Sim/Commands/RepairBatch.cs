using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Commands;

/// <summary>One pending plan at the time the player reviewed it. Cash excludes prepaid kits and later interest.</summary>
public sealed record RepairBatchQuote(int CarId, long Estimate, long Ceiling, long Advantage, int PartsDays, string Methods)
{
    public static RepairBatchQuote? For(Simulation sim, int id)
    {
        if (sim.FindCar(id) is not { ActiveReconPlan: { AwaitingApproval: true } plan } car ||
            car.Status is CarStatus.Sublet or CarStatus.Consigned) return null;
        var remaining = plan.Items.Where(i => !i.Completed && i.Tier != RepairTier.Skip).ToArray();
        long cleaning = remaining.Length > 0 || !car.Detailed ? (long)sim.Content.Balance.Staff.DetailCost : 0;
        long Cash(double multiplier) => cleaning + remaining.Sum(i => ReconWork.PartsBill(i, multiplier));
        var quote = sim.Guide.EstimateReconRoi(sim, car);
        var methods = string.Join(';', remaining.Select(i => $"{i.PartId}:{i.Tier}:{i.EstimatedCost}:{i.StockKitCredit}"));
        return new(id, Cash(1), Cash(ReconWork.MaxPartsMultiplier), quote.RepairAdvantage, quote.EstLeadDays, methods);
    }

    public static long Available(Simulation sim, long budget, long reserve) =>
        sim.State.Rules.Sandbox ? budget : Math.Min(budget, Math.Max(0, sim.Ledger.Cash - reserve));

    /// <summary>Prefer the largest incremental gain, skipping jobs that no longer fit. Never add a losing repair.</summary>
    public static IEnumerable<RepairBatchQuote> Fit(IEnumerable<RepairBatchQuote> offers, long available)
    {
        foreach (var offer in offers.Where(q => q.Advantage >= 0).OrderByDescending(q => q.Advantage)
                     .ThenBy(q => q.Ceiling).ThenBy(q => q.CarId))
        {
            if (offer.Ceiling > available) continue;
            available -= offer.Ceiling;
            yield return offer;
        }
    }
}

public sealed record ApproveQuotedRepairsCommand(IReadOnlyList<RepairBatchQuote> Quotes, long Budget, long Reserve) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (Budget < 0 || Reserve < 0 || Quotes.Count == 0 || Quotes.DistinctBy(q => q.CarId).Count() != Quotes.Count)
            return CommandResult.Fail("Pick pending plans and enter nonnegative limits.");
        if (Quotes.Any(q => RepairBatchQuote.For(sim, q.CarId) != q))
            return CommandResult.Fail("A repair plan or quote changed. Review the batch again.");
        if (Quotes.Sum(q => q.Ceiling) > RepairBatchQuote.Available(sim, Budget, Reserve))
            return CommandResult.Fail("The selected repairs exceed the budget or available cash.");
        return new ApproveReconPlansCommand(Quotes.Select(q => q.CarId).ToArray()).Execute(sim);
    }
}
