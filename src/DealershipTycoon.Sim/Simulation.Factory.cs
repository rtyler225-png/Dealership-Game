using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim;
public sealed partial class Simulation
{
    public bool CanOrderNewCars => State.Rules.Sandbox || Content.Scenarios.Get(State.ScenarioId).Layout is ScenarioLayout.MixedDealer or ScenarioLayout.Flagship;

    /// <summary>This year's models from makers still in business, cheapest first. Read-only; consumes no randomness.</summary>
    public IReadOnlyList<ModelYearSpec> CurrentFactoryLineup()
    {
        int year = Clock.CurrentDate.Year;
        return State.Catalog.ModelYearSpecs
            .Where(s => s.Year == year && !(State.Catalog.FindManufacturer(s.ManufacturerId)?.DefunctYear <= year))
            .OrderBy(s => s.Msrp).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
    }
}
