namespace DealershipTycoon.Sim.Catalog;

/// <summary>Rebuildable display metadata. Never consumes the catalog RNG or changes IDs.</summary>
public static class GenerationLabels
{
    internal static void Refresh(WorldCatalog catalog)
    {
        foreach (var maker in catalog.Manufacturers)
        {
            var models = catalog.Models.Where(m => m.ManufacturerId == maker.Id).ToList();
            var names = models.Select(m => Letters(m.Name)).Distinct().ToList();
            foreach (var group in models.GroupBy(m => (m.BodyType, m.Name)))
            {
                int generation = 0;
                foreach (var model in group.OrderBy(m => m.FirstYear))
                {
                    model.Generation = ++generation;
                    string name = Letters(model.Name);
                    int length = 1;
                    // Usually one letter; use two (or more for e.g. Trailhand/Trailblazer) on collision.
                    while (length < name.Length && names.Any(n => n != name && n.StartsWith(name[..length], StringComparison.Ordinal)))
                        length++;
                    model.ChassisCode = Letters(maker.Name)[..1] + name[..length] + (generation * 10);
                    if (catalog.FindChassis(model.ChassisId) is { } chassis)
                        chassis.Name = model.ChassisCode + " platform";
                }
            }
        }
    }

    private static string Letters(string name)
    {
        string result = new(name.Where(char.IsLetter).Select(char.ToUpperInvariant).ToArray());
        return result.Length > 0 ? result : "X";
    }

    public static string Label(VehicleModel model, int year, int? defunctYear = null)
    {
        bool current = model.FirstYear <= year && model.LastYear >= year && !(defunctYear <= year);
        string end = current ? "present" : Math.Min(model.LastYear, defunctYear ?? model.LastYear).ToString();
        return $"{OrdinalWords(model.Generation)} generation ({model.ChassisCode}; {model.FirstYear}–{end})";
    }

    public static string OrdinalNumber(int number)
    {
        string suffix = number % 100 is 11 or 12 or 13 ? "th" : (number % 10) switch
        { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return number + suffix;
    }

    public static string OrdinalWords(int number)
    {
        string text = Ordinal(number);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static readonly string[] SmallOrdinals = ["zeroth", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth", "nineteenth"];
    private static readonly string[] Cardinals = ["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];
    private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
    private static string Ordinal(int n) => n switch
    {
        < 20 => SmallOrdinals[n],
        < 100 => n % 10 == 0 ? Tens[n / 10][..^1] + "ieth" : Tens[n / 10] + "-" + Ordinal(n % 10),
        < 1000 => Cardinals[n / 100] + (n % 100 == 0 ? " hundredth" : " hundred " + Ordinal(n % 100)),
        _ => OrdinalNumber(n),
    };
}
