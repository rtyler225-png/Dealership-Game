using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim;
public sealed partial class Simulation
{
    public const int FranchiseYears = 2;
    public const int FranchiseDiscountPercent = 4;
    public int NewFranchiseEndsDay => Today + FranchiseYears * 12 * Calendar.DaysPerMonth;
    public int FreeFactorySpaces => World.Floors.SelectMany(f => f.Stalls).Count(stall => stall.IsFree);

    public Manufacturer? FranchiseMaker => Today < State.Rules.FranchiseEndsDay
        && State.Rules.FranchiseMakerId is { } id && State.Catalog.FindManufacturer(id) is { } maker
        && IsOpenMaker(maker) ? maker : null;

    public bool CanOrderNewCars => FranchiseMaker is not null || State.Rules.Sandbox
        || Content.Scenarios.Get(State.ScenarioId).Layout is ScenarioLayout.MixedDealer or ScenarioLayout.Flagship;

    public IReadOnlyList<Manufacturer> FranchiseOffers()
    {
        var makers = UnrestrictedFactoryLineup().Select(s => s.ManufacturerId).ToHashSet(StringComparer.Ordinal);
        return State.Catalog.Manufacturers.Where(m => makers.Contains(m.Id)).OrderBy(m => m.Name, StringComparer.Ordinal).ToList();
    }

    public string? FranchiseSigningBlock(string makerId)
    {
        if (State.Rules.Bankrupt) return "A bankrupt dealership cannot sign a franchise.";
        if (FranchiseMaker is { } active)
            return $"Your {active.Name} agreement runs until {Calendar.DateOf(State.Rules.FranchiseEndsDay).FormatMonthYear()}.";
        if (!UnrestrictedFactoryLineup().Any(s => s.ManufacturerId == makerId))
            return "This maker has no models available to order this year.";
        return null;
    }

    /// <summary>This year's models from makers still in business, cheapest first. Read-only; consumes no randomness.</summary>
    public IReadOnlyList<ModelYearSpec> CurrentFactoryLineup()
    {
        string? franchiseId = FranchiseMaker?.Id;
        return UnrestrictedFactoryLineup().Where(s => franchiseId is null || s.ManufacturerId == franchiseId)
            .OrderBy(s => s.Msrp).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
    }

    internal bool IsCurrentFactorySpec(ModelYearSpec spec) => spec.Year == Clock.CurrentDate.Year
        && State.Catalog.FindManufacturer(spec.ManufacturerId) is { } maker && IsOpenMaker(maker);

    private bool IsOpenMaker(Manufacturer maker)
    {
        int year = Clock.CurrentDate.Year;
        return maker.FoundedYear <= year && !(maker.DefunctYear <= year);
    }

    private IEnumerable<ModelYearSpec> UnrestrictedFactoryLineup() => State.Catalog.ModelYearSpecs.Where(IsCurrentFactorySpec);
}
