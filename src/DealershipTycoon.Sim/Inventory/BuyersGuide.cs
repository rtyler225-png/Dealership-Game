namespace DealershipTycoon.Sim.Inventory;

/// <summary>
/// The Buyers Guide on a used car's window (the FTC Used Car Rule took effect in 1985): sold As Is, or with the
/// store's 30-day warranty. Factory-new cars carry the maker's warranty instead and ignore this.
/// </summary>
public enum BuyersGuide
{
    AsIs,
    Warranty30,
}

/// <summary>
/// Something on a sold car that can bring the buyer back, and what fixing it costs. <paramref name="Chance"/> is the
/// chance it shows up within the comeback window. <paramref name="WarrantyOnly"/>: ordinary wear, which only a warranty
/// buyer brings back (an As Is buyer fixes wear themselves). <paramref name="Concealed"/>: the store knew and didn't tell
/// the buyer, so As Is doesn't cover it.
/// </summary>
public sealed record HiddenProblem(string Name, long RepairCost, double Chance = Systems.Comebacks.HiddenChance, bool WarrantyOnly = false,
    bool Concealed = false);

/// <summary>
/// A car sold to a retail customer that still had hidden problems. For <see cref="Systems.Comebacks.WindowDays"/>
/// days any of them can show up and bring the buyer back (a comeback).
/// </summary>
public sealed class SoldCar
{
    private readonly List<HiddenProblem> _problems;

    public SoldCar(int carId, string description, int soldDay, long price, BuyersGuide guide, IEnumerable<HiddenProblem> problems)
    {
        CarId = carId;
        Description = description;
        SoldDay = soldDay;
        Price = price;
        Guide = guide;
        _problems = problems.ToList();
    }

    public int CarId { get; }

    public string Description { get; }

    public int SoldDay { get; }

    public long Price { get; }

    public BuyersGuide Guide { get; }

    /// <summary>Hidden problems that haven't shown up yet.</summary>
    public IReadOnlyList<HiddenProblem> Problems => _problems;

    internal List<HiddenProblem> MutableProblems => _problems;
}
