using DealershipTycoon.Sim.Catalog;

namespace DealershipTycoon.Sim.Commands;

public sealed record FactoryOrderQuote(int Cars, long Invoice, long Delivery, string? BlockedReason);

/// <summary>Checks the whole order before delivering any of its cars.</summary>
public sealed record PlaceFactoryOrderCommand(IReadOnlyDictionary<string, int> Units, long MaxInvoice) : ISimCommand
{
    public static FactoryOrderQuote Quote(Simulation sim, IReadOnlyDictionary<string, int> units) =>
        Prepare(sim, units, out _);

    public CommandResult Execute(Simulation sim)
    {
        var quote = Prepare(sim, Units, out var cars);
        if (quote.BlockedReason is { } blocked) return CommandResult.Fail(blocked);
        if (quote.Invoice > MaxInvoice) return CommandResult.Fail("The factory price changed. Review the new order total.");
        return BulkAction.Run(sim, BulkAction.FactoryOrder, Enumerable.Range(0, cars.Count).ToList(), index =>
        {
            var (spec, invoice) = cars[index];
            return OrderNewCarCommand.Deliver(sim, spec, invoice);
        });
    }

    private static FactoryOrderQuote Prepare(Simulation sim, IReadOnlyDictionary<string, int> units,
        out List<(ModelYearSpec Spec, long Invoice)> cars)
    {
        cars = [];
        if (units.Count == 0) return new(0, 0, 0, "Add a quantity beside a model to start an order.");
        const int maxCount = OrderNewCarsCommand.MaxCount;
        int count = 0;
        long invoice = 0;
        foreach (var (id, quantity) in units)
        {
            if (quantity < 1 || quantity > maxCount - count)
                return new(0, 0, 0, $"Order between 1 and {maxCount} cars at a time.");
            if (OrderNewCarCommand.FindOrderable(sim, id, out var spec) is { } blocked)
                return new(0, 0, 0, blocked);

            count += quantity;
            long unitPrice = OrderNewCarCommand.InvoiceFor(sim, spec!);
            invoice += unitPrice * quantity;
            for (int i = 0; i < quantity; i++) cars.Add((spec!, unitPrice));
        }

        long delivery = count * OrderNewCarCommand.DeliveryFee;
        int free = sim.FreeFactorySpaces;
        string? why = count > free ? $"This order needs {count} parking spaces. You have {free} free."
            : !sim.State.Rules.Sandbox && invoice > sim.Ledger.FloorplanAvailable
                ? $"This order needs ${invoice:N0} on the car loan. You have ${sim.Ledger.FloorplanAvailable:N0} available."
            : !sim.CanAfford(delivery) ? $"This order needs ${delivery:N0} cash for delivery."
            : null;
        return new(count, invoice, delivery, why);
    }
}
