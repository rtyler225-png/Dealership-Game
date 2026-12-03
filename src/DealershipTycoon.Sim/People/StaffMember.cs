using DealershipTycoon.Sim.Content;

namespace DealershipTycoon.Sim.People;

public enum StaffSpecialty
{
    None = 0,
    Engine = 1,
    Transmission = 2,
    Electrical = 3,
    Import = 4,
    BodyPaint = 5,
}

/// <summary>Someone on the payroll (or a candidate for it). Saved. Their body on the map is a <see cref="Person"/>.</summary>
public sealed class StaffMember
{
    private readonly List<string> _traits;

    public StaffMember(int id, string name, string role, double skill, IEnumerable<string> traits, long dailyWage)
    {
        Id = id;
        Name = name;
        Role = role;
        Skill = skill;
        _traits = traits.ToList();
        DailyWage = dailyWage;
    }

    public int Id { get; }

    public string Name { get; }

    /// <summary>Role id from roles.json: salesperson, porter or recon_tech.</summary>
    public string Role { get; }

    /// <summary>0 to 1.</summary>
    public double Skill { get; }

    public IReadOnlyList<string> Traits => _traits;

    public long DailyWage { get; }

    public StaffSpecialty Specialty { get; internal set; }

    public int HiredDay { get; internal set; }

    // Needs, 0 (desperate) to 100 (fine).
    public double Energy { get; internal set; } = 100;

    public double Hunger { get; internal set; } = 100;

    public double Bladder { get; internal set; } = 100;

    /// <summary>Days in a row that ended with a need near zero. Too many and they quit.</summary>
    public int BadDays { get; internal set; }

    public int CarsSold { get; internal set; }

    public long GrossProfit { get; internal set; }

    /// <summary>The person on the map while at work, or 0. Not saved.</summary>
    public int PersonId { get; internal set; }

    public double LowestNeed => Math.Min(Energy, Math.Min(Hunger, Bladder));

    /// <summary>Sum of a stat across this person's traits (see <see cref="TraitModifiers"/>).</summary>
    public double Modifier(ContentDatabase content, string stat) =>
        _traits.Sum(t => content.Traits.TryGet(t, out var def) ? def.Modifiers.GetValueOrDefault(stat) : 0);

    /// <summary>How fast they walk and work: traits, then worn down by unmet needs.</summary>
    public double WorkSpeed(ContentDatabase content) =>
        Math.Max(0.3, 1 + Modifier(content, TraitModifiers.WorkSpeed)) * NeedFactor;

    /// <summary>1 when needs are met, down to 0.6 when one is empty.</summary>
    public double NeedFactor => 0.6 + 0.4 * LowestNeed / 100.0;

    internal void StartShift()
    {
        Energy = 100;
        Hunger = Math.Max(Hunger, 85);
        Bladder = 100;
    }
}
