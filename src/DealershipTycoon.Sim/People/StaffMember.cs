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
        Skill = Math.Clamp(skill, 0.01, 1.0);
        _traits = traits.ToList();
        DailyWage = dailyWage;

        int score = SkillScore;
        SellingSkill = score;
        NegotiationSkill = score;
        DiagnosticsSkill = score;
        RepairSkill = score;
        DrivingSkill = score;
        ResumeEstimateLow = Math.Max(1, score - 10);
        ResumeEstimateHigh = Math.Min(100, score + 10);
    }

    public int Id { get; }

    public string Name { get; }

    /// <summary>Role id from roles.json: salesperson, porter or recon_tech.</summary>
    public string Role { get; }

    /// <summary>Primary skill normalized 0 to 1 (drives 0–100 <see cref="SkillScore"/>).</summary>
    public double Skill { get; internal set; }

    /// <summary>Whole-number 1–100 rating derived from <see cref="Skill"/>.</summary>
    public int SkillScore => Math.Clamp((int)Math.Round(Skill * 100), 1, 100);

    public int SellingSkill { get; internal set; }

    public int NegotiationSkill { get; internal set; }

    public int DiagnosticsSkill { get; internal set; }

    public int RepairSkill { get; internal set; }

    public int DrivingSkill { get; internal set; }

    public int ExperienceYears { get; internal set; }

    public bool Interviewed { get; internal set; }

    public int ResumeEstimateLow { get; internal set; }

    public int ResumeEstimateHigh { get; internal set; }

    public double SkillProgress { get; internal set; }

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

    public int CarsRepaired { get; internal set; }

    public int CarsMoved { get; internal set; }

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

    internal void RecalculatePrimarySkill()
    {
        double avg = Role switch
        {
            "salesperson" => (SellingSkill + NegotiationSkill) / 200.0,
            "recon_tech" => (DiagnosticsSkill + RepairSkill) / 200.0,
            "porter" => DrivingSkill / 100.0,
            _ => Skill,
        };
        Skill = Math.Round(Math.Clamp(avg, 0.01, 1.0), 2);
    }

    internal bool GainExperience(double amount)
    {
        if (amount <= 0 || SkillScore >= 100) return false;
        SkillProgress += amount * Math.Max(0.25, 1.2 - Skill);
        if (SkillProgress < 1.0) return false;

        int previousScore = SkillScore;
        while (SkillProgress >= 1.0)
        {
            SkillProgress -= 1.0;
            bool raised = Role switch
            {
                "salesperson" => IncrementLowest(SellingSkill, v => SellingSkill = v, NegotiationSkill, v => NegotiationSkill = v),
                "recon_tech" => IncrementLowest(DiagnosticsSkill, v => DiagnosticsSkill = v, RepairSkill, v => RepairSkill = v),
                "porter" => IncrementSingle(DrivingSkill, v => DrivingSkill = v),
                _ => false,
            };
            if (!raised)
            {
                SkillProgress = 0;
                break;
            }

            RecalculatePrimarySkill();
        }

        return SkillScore > previousScore;
    }

    private static bool IncrementSingle(int value, Action<int> set)
    {
        if (value >= 100) return false;
        set(value + 1);
        return true;
    }

    private static bool IncrementLowest(int a, Action<int> setA, int b, Action<int> setB)
    {
        if (a >= 100 && b >= 100) return false;
        if (a <= b && a < 100) setA(a + 1);
        else setB(b + 1);
        return true;
    }
}
