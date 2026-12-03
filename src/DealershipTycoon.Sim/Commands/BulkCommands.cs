using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Commands;

/// <summary>
/// The things a player does to several cars at once. Each runs the single-car action for every car in the list,
/// keeps going past cars that can't take it, and reports once: <see cref="BulkActionStarted"/>, the usual per-car
/// events, then <see cref="BulkActionFinished"/> with what was done and why the rest were skipped. That summary is
/// the whole report, so the command itself is refused only for an empty list or a bad setting.
/// </summary>
public static class BulkAction
{
    public const string Recon = "recon";
    public const string FullInspection = "full_inspection";
    public const string ApproveRepairs = "approve_repairs";
    public const string PriceAtGuide = "price_at_guide";
    public const string Wholesale = "wholesale";
    public const string Auction = "auction";

    internal static CommandResult Run(Simulation sim, string action, IReadOnlyList<int> carIds, Func<int, CommandResult> each)
    {
        var ids = carIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return CommandResult.Fail("Pick some cars first.");
        }

        sim.Publish(new BulkActionStarted(sim.Clock.Tick, action, ids.Count));
        int done = 0;
        var skipped = new List<BulkSkip>();
        foreach (int id in ids)
        {
            var result = each(id);
            if (result.Succeeded)
            {
                done++;
            }
            else
            {
                skipped.Add(new BulkSkip(id, result.Error ?? "Not allowed."));
            }
        }

        sim.Publish(new BulkActionFinished(sim.Clock.Tick, action, done, skipped));
        return CommandResult.Ok;
    }
}

/// <summary>Queues several cars for inspection and repairs (or a full inspection).</summary>
public sealed record SendCarsToReconCommand(IReadOnlyList<int> CarIds, bool DeepTeardown = false) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, DeepTeardown ? BulkAction.FullInspection : BulkAction.Recon, CarIds, id => sim.QueueRecon(id, DeepTeardown));
}

/// <summary>Approves every repair plan that is waiting for the player's OK on these cars.</summary>
public sealed record ApproveReconPlansCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.ApproveRepairs, CarIds, id =>
            sim.FindCar(id) is { ActiveReconPlan.AwaitingApproval: true }
                ? sim.ApproveReconPlan(id)
                : CommandResult.Fail("No repairs are waiting for your OK."));
}

/// <summary>Sets these cars' asking prices to the guide price plus <see cref="Markup"/> (0.1 = 10% over guide).</summary>
public sealed record PriceCarsAtGuideCommand(IReadOnlyList<int> CarIds, double Markup) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (Markup < -0.5 || Markup > 2)
        {
            return CommandResult.Fail("Pick a markup between -50% and +200%.");
        }

        return BulkAction.Run(sim, BulkAction.PriceAtGuide, CarIds, id =>
        {
            if (sim.FindCar(id) is not { } car)
            {
                return CommandResult.Fail("That car isn't in stock.");
            }

            car.StickerPrice = MarketGuide.StickerFor(sim.Guide.Retail(car), Markup);
            return CommandResult.Ok;
        });
    }
}

/// <summary>Sells several cars to wholesalers on the spot.</summary>
public sealed record WholesaleCarsCommand(IReadOnlyList<int> CarIds) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.Wholesale, CarIds, id => new WholesaleCarCommand(id).Execute(sim));
}

/// <summary>Sends several cars to the next auction sale, each with its auction value as the minimum (or none).</summary>
public sealed record ConsignCarsCommand(IReadOnlyList<int> CarIds, bool NoMinimum = false) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, BulkAction.Auction, CarIds, id => sim.FindCar(id) is { } car
            ? sim.ConsignCar(id, NoMinimum ? 0 : sim.Guide.AuctionWholesale(car))
            : CommandResult.Fail("That car isn't in stock."));
}
