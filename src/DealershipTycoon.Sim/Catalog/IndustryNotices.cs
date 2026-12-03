using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Market;

namespace DealershipTycoon.Sim.Catalog;

public enum IndustryNoticeKind { Recall, TradeBulletin }

public sealed record IndustryNotice(string QuirkId, string ManufacturerId, IndustryNoticeKind Kind, int Year, int Month)
{
    public bool IsPublished(GameDate date) => Year * 12 + Month <= date.Year * 12 + date.Month;
}

/// <summary>Derived history: never consumes a simulation random stream or changes the generated catalog.</summary>
public static class IndustryNotices
{
    // Stable across processes and runtimes (unlike string.GetHashCode).
    internal static ulong Hash(ulong seed, string id)
    {
        ulong hash = 14695981039346656037UL ^ seed;
        foreach (char c in id) hash = unchecked((hash ^ c) * 1099511628211UL);
        hash = unchecked((hash ^ (hash >> 30)) * 0xBF58476D1CE4E5B9UL);
        hash = unchecked((hash ^ (hash >> 27)) * 0x94D049BB133111EBUL);
        return hash ^ (hash >> 31);
    }

    public static string ManufacturerId(WorldCatalog catalog, CatalogQuirk quirk) => quirk.Scope switch
    {
        QuirkScope.Engine => catalog.FindEngine(quirk.TargetFamilyId)?.ManufacturerId ?? "",
        QuirkScope.Transmission => catalog.FindTransmission(quirk.TargetFamilyId)?.ManufacturerId ?? "",
        _ => catalog.FindChassis(quirk.TargetFamilyId)?.ManufacturerId ?? "",
    };

    public static IReadOnlyList<IndustryNotice> Generate(WorldCatalog catalog)
    {
        var notices = new List<IndustryNotice>();
        foreach (var q in catalog.Quirks)
        {
            ulong h = Hash(catalog.CareerSeed, q.Id);
            string makerId = ManufacturerId(catalog, q);
            int recallYear = q.StartYear + 1 + (int)((h >> 8) % 3);
            bool recall = q.Severity == QuirkSeverity.Major && h % 100 < 60
                && !(catalog.FindManufacturer(makerId)?.DefunctYear is int end && end <= recallYear);
            int chance = q.Severity switch { QuirkSeverity.Major => 80, QuirkSeverity.Moderate => 50, _ => 20 };
            if (!recall && (h >> 16) % 100 >= (ulong)chance) continue;
            notices.Add(new IndustryNotice(q.Id, makerId,
                recall ? IndustryNoticeKind.Recall : IndustryNoticeKind.TradeBulletin,
                recall ? recallYear : q.StartYear + 2 + (int)((h >> 24) % 4),
                1 + (int)((h >> 32) % 12)));
        }
        return notices.OrderBy(n => n.Year).ThenBy(n => n.Month).ThenBy(n => n.QuirkId, StringComparer.Ordinal).ToList();
    }

    internal static void CatchUp(Simulation sim, bool announce = false)
    {
        var date = sim.Clock.CurrentDate;
        foreach (var notice in Generate(sim.State.Catalog).Where(n => n.IsPublished(date)))
        {
            // Use the publication date, including negative days for pre-career history.
            int day = ((notice.Year - sim.Calendar.EpochYear) * 12 + notice.Month - sim.Calendar.EpochMonth) * sim.Calendar.DaysPerMonth;
            sim.State.Catalog.MarkBulletin(notice.QuirkId, day);
            if (!announce || notice.Year != date.Year || notice.Month != date.Month) continue;
            var q = sim.State.Catalog.FindQuirk(notice.QuirkId)!;
            string maker = sim.State.Catalog.FindManufacturer(notice.ManufacturerId)?.Name ?? "Car maker";
            string kind = notice.Kind == IndustryNoticeKind.Recall ? "Recall" : "Trade bulletin";
            string headline = $"{maker}: {kind.ToLowerInvariant()} for {q.Name}";
            string summary = $"Affected model years: {q.StartYear}–{Math.Min(q.EndYear, date.Year)}. Your shop can use this information when diagnosing. Recall repairs are not available yet.";
            sim.Market.MutableNews.Insert(0, new MarketNewsItem(sim.Today, date.Year, date.Month, headline, summary, "industry"));
            if (sim.Market.MutableNews.Count > MarketState.MaxNewsItems) sim.Market.MutableNews.RemoveAt(sim.Market.MutableNews.Count - 1);
            sim.Publish(new IndustryNoticePublished(sim.Clock.Tick, headline));
        }
    }
}
