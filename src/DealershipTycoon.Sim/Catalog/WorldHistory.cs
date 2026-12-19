using System.Globalization;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Catalog;

/// <summary>Public career events that cannot be reconstructed from the generated catalog. Never pruned.</summary>
public sealed record WorldHistoryEntry(int Day, long Tick, string Category, string Headline, string Detail,
    string ModelId = "", string ManufacturerId = "", string RivalId = "");

internal static class WorldHistory
{
    private static string Money(long value) => value.ToString("C0", CultureInfo.GetCultureInfo("en-US"));

    private static string StockName(Simulation sim, Car car) =>
        $"{sim.Describe(car)} · {(car.Vin.Length > 0 ? car.Vin : $"#{car.Id}")}";

    internal static void RecordMarkdowns(Simulation sim, List<(Car Car, long Before)> cuts, long reduction)
    {
        string detail = string.Join("\n", cuts.Select(c =>
            $"{StockName(sim, c.Car)} · {Money(c.Before)} → {Money(c.Car.StickerPrice)}"));
        sim.State.MutableWorldHistory.Add(new(sim.Today, sim.Clock.Tick, "Inventory automation",
            $"Automatic price cuts · {cuts.Count} · {Money(reduction)} off asking prices", detail));
    }

    internal static void RecordDealerSales(Simulation sim, List<(Car Car, long Payoff, long Price, long Gross)> sales)
    {
        string detail = string.Join("\n", sales.Select(s =>
            $"{StockName(sim, s.Car)} · Sold for {Money(s.Price)} · Loan payoff {Money(s.Payoff)} · Cash received {Money(s.Price - s.Payoff)} · Gross {Money(s.Gross)}"));
        sim.State.MutableWorldHistory.Add(new(sim.Today, sim.Clock.Tick, "Inventory automation",
            $"Automatic dealer sales · {sales.Count} · {Money(sales.Sum(s => s.Price - s.Payoff))} cash after payoff", detail));
    }

    internal static void ArchiveExistingNews(Simulation sim)
    {
        foreach (var n in sim.Market.News.Where(n => n.Category != "industry"))
            if (!sim.State.WorldHistory.Any(e => e.Day == n.DayIndex && e.Headline == n.Headline))
                sim.State.MutableWorldHistory.Add(new WorldHistoryEntry(n.DayIndex, 0, "Market news", n.Headline, n.Summary));
    }

    internal static void Record(Simulation sim, SimEvent e)
    {
        int carId = e switch
        {
            CarAcquired x => x.CarId, ReconFinished x => x.CarId, CarSubletStarted x => x.CarId,
            CarSubletReturned x => x.CarId, DefectFoundOnTestDrive x => x.CarId, _ => 0,
        };
        var car = sim.FindAnyCar(carId);
        string name = car is null ? "Car" : sim.Describe(car);
        (string Category, string Headline, string Detail)? text = e switch
        {
            CarAcquired { How: "repossession" } => ("Your dealership", $"Repossessed {name}", $"Back in stock, worth {Money(car?.PurchaseCost ?? 0)}."),
            CarAcquired { How: "tow truck" } => ("Your dealership", $"Bought tow truck · {name}", $"Ready for same-day repossessions. Cost {Money(car?.PurchaseCost ?? 0)}."),
            CarAcquired x => ("Your dealership", $"Acquired {name}", $"Acquired through {x.How}. Paid {Money((car?.PurchaseCost ?? 0) + (car?.AuctionBuyerFee ?? 0))}."),
            ReconFinished x => ("Repairs", $"Finished shop work on {name}",
                $"Problems noted {x.DefectsFound}. Repairs completed {x.DefectsFixed}. "
                + (x.Cleaned ? "Cleaned during this visit. " : "") + $"Total shop spending on this car was {Money(x.Spent)}."),
            CarCameBack { Concealed: true } x => (Comebacks.HistoryCategory, $"Concealed fault · {x.Description}",
                $"{x.Problem} was known at the time of sale. The store paid {Money(x.Cost)} for the repair and the buyer's costs."),
            CarCameBack { Guide: BuyersGuide.Warranty30 } x => (Comebacks.HistoryCategory, $"Warranty repair · {x.Description}",
                $"{x.Problem} was covered by the store warranty. The store paid {Money(x.Cost)}."),
            CarCameBack { StorePaid: true } x => (Comebacks.HistoryCategory, $"Goodwill repair · {x.Description}",
                $"The car was sold As Is. The store paid {Money(x.Cost)} toward {x.Problem.ToLowerInvariant()}. The goodwill limit at the time was {Money(sim.State.Rules.AsIsGoodwillLimit)}."),
            CarCameBack x => (Comebacks.HistoryCategory, $"Goodwill declined · {x.Description}",
                $"The car was sold As Is. The {Money(x.Cost)} quote for {x.Problem.ToLowerInvariant()} exceeded the {Money(sim.State.Rules.AsIsGoodwillLimit)} goodwill limit at the time. The store paid $0."),
            ComplaintFiled x => (Comebacks.HistoryCategory, $"State complaint · {x.Description}",
                $"The buyer reported {x.Problem.ToLowerInvariant()}. The store paid a {Money(x.Fine)} fine. Complaints at this point in the year: {x.ComplaintsThisYear}."),
            LicenceSuspended x => (Comebacks.HistoryCategory, "Dealer licence suspended",
                $"The store cannot receive customers until {sim.Calendar.DateOf(x.UntilDay).FormatCompact(sim.Calendar.DaysPerMonth)}."),
            CarSubletStarted x => ("Repairs", $"Sent {name} to a specialist", $"{Shop(x.ShopType)}. Paid {Money(x.Cost)}. Due back {sim.Calendar.DateOf(x.ReturnDay).FormatMonthYear()}, day {sim.Calendar.DateOf(x.ReturnDay).DayOfMonth}."),
            CarSubletReturned x => ("Repairs", $"{name} returned from specialist", $"{Shop(x.ShopType)} fixed {x.PartsFixed} parts."),
            DefectFoundOnTestDrive x => ("Shop findings", $"Problem spotted on {name}", x.DefectName),
            KnownIssueDiscovered x => ("Shop findings", $"Recurring problem discovered: {x.Name}", "Your mechanics can use this finding in future diagnosis."),
            StaffHired x => ("Staff", $"Hired {x.Name}", StaffDetails(sim, x.StaffId)),
            StaffLeft x => ("Staff", $"{x.Name} {(x.Quit ? "quit" : "was let go")}", x.Reason),
            CandidatesPosted => ("Staff", "New hiring candidates available", string.Join("\n", sim.State.Candidates.Select(p => p.Name + ": " + StaffDetails(sim, p.Id)))),
            MarketNewsPublished x => ("Market news", x.Headline, x.Summary),
            MarketBookUpdated x => ("Price guides", $"Price guide published: {x.Month:00}/{x.Year}", Snapshot(sim)),
            MonthStarted x => ("Monthly snapshots", $"World market snapshot: {x.NewMonth:00}/{x.NewYear}", Snapshot(sim)),
            PartsShockStarted x => ("Parts supply", x.Headline, $"Affected parts: {sim.Content.PartCategories.Get(x.CategoryId).Name}. Supply disruption begins."),
            PartsShockEnded x => ("Parts supply", $"Supply recovered: {sim.Content.PartCategories.Get(x.CategoryId).Name}", x.Headline),
            WentBankrupt => ("Your dealership", "The dealership went bankrupt", "The bank shut the dealership down after extended insolvency (Game Over)."),
            BankLoanTaken x => ("Your dealership", $"Bank loan · {BankLoans.PurposeLabel(x.Purpose)}", $"Borrowed {Money(x.Principal)} at {x.Apr:P1} APR ({Money(x.PaymentAmount)}/mo for {x.TermPayments} months)."),
            BankLoanPaidOff x => ("Your dealership", "Bank loan paid off", $"Paid off the {Money(x.Principal)} bank loan in full."),
            BankLoanDefaulted x => ("Your dealership", "Defaulted on bank loan", $"Missed payments triggered default on {Money(x.RemainingBalance)} balance."),
            TowTruckUnavailable x => ("Store loans", "Tow truck could not dispatch", $"Your tow truck was unavailable ({x.Reason}), so a tow company was hired instead."),
            _ => null,
        };
        if (text is not { } t) return;
        string modelId = car?.ModelId ?? "";
        string makerId = sim.State.Catalog.FindModel(modelId)?.ManufacturerId ?? "";
        if (e is KnownIssueDiscovered issue && sim.State.Catalog.FindQuirk(issue.QuirkId) is { } quirk)
            makerId = IndustryNotices.ManufacturerId(sim.State.Catalog, quirk);
        sim.State.MutableWorldHistory.Add(new WorldHistoryEntry(sim.Today, e.Tick, t.Category, t.Headline, t.Detail, modelId, makerId));
    }

    private static string Shop(string id) => id switch
    {
        "body_shop" => "Body specialist", "machine_shop" => "Engine specialist",
        "transmission_shop" => "Transmission specialist", _ => "Tire and brake specialist",
    };
    private static string Role(string id) => id switch { "recon_tech" => "Mechanic", "salesperson" => "Salesperson", "porter" => "Porter", _ => id };
    private static string StaffDetails(Simulation sim, int id)
    {
        var p = sim.Staff.Concat(sim.State.Candidates).FirstOrDefault(p => p.Id == id);
        if (p is null) return "Profile unavailable.";
        bool exact = sim.Staff.Any(s => s.Id == p.Id) || p.Interviewed;
        string skillText = exact ? $"{p.SkillScore}/100" : $"~{p.ResumeEstimateLow}-{p.ResumeEstimateHigh}/100";
        var visibleTraits = (exact ? p.Traits : p.Traits.Take(1))
            .Select(t => sim.Content.Traits.TryGet(t, out var d) ? d.Name : t);
        return $"{Role(p.Role)}. Pay ${p.DailyWage:N0} per open day. Skill {skillText}. Experience {p.ExperienceYears}y. Specialty: {p.Specialty}. "
            + string.Join(", ", visibleTraits);
    }
    internal static string Snapshot(Simulation sim) =>
        $"Interest rate {sim.Market.PrimeRate:P1}. Gas {sim.Market.GasPriceIndex:0.00}x. Buyer confidence {sim.Market.ConsumerConfidence:0.00}x. Import taxes {sim.Market.ImportTariffIndex:0.00}x.\n"
        + string.Join("\n", sim.Content.Segments.Select(d =>
        {
            var s = sim.Market.FindSegment(d.Id);
            return $"{d.Name}: price guide {s?.PublishedBookIndex ?? 1:0.00}x, dealers pay {s?.WholesaleIndex ?? 1:0.00}x.";
        })) + "\nParts supply:\n" + string.Join("\n", sim.Content.PartCategories.Select(d =>
        {
            var s = sim.PartsMarket.FindCategory(d.Id);
            return $"{d.Name}: {(long)Math.Round(d.StockUnitCost * (s?.PriceIndex ?? 1)):C0} per stock unit, {s?.LeadDays ?? d.BaseLeadDays} days for orders. {s?.ActiveShockHeadline ?? "Normal supply"}.";
        }));
}
