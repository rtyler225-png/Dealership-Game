using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.State;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Generates, persists, and cross-links rich person records (age, income, occupation, hometown, credit,
/// and car ownership history) across staff, applicants, rival dealer owners, customers, and vehicles.
/// </summary>
public static class PeopleDirectory
{
    private static readonly string[] Occupations =
    [
        "Machinist", "Nurse", "Route driver", "Electrician", "Accountant", "High school teacher",
        "Auto parts clerk", "Welder", "Bookkeeper", "Postal carrier", "Firefighter", "Carpenter",
        "Restaurant manager", "Retail supervisor", "Paralegal", "Warehouse lead", "Clinic coordinator", "Agronomist",
    ];

    private static readonly string[] Hometowns =
    [
        "Crossroads", "Millbrook", "Oakridge", "Riverbend", "Cedar Falls", "Maplewood", "Pinehurst", "Fairview",
    ];

    public static void EnsureRivalOwners(Simulation sim)
    {
        int year = sim.Clock.CurrentDate.Year;
        foreach (var dealer in sim.State.RivalDealers)
        {
            if (sim.State.PeopleRegistry.Values.Any(p => p.RivalDealerId == dealer.Id))
            {
                continue;
            }

            uint hash = StableHash(dealer.Owner + "|" + dealer.Id);
            int age = 34 + (int)(hash % 24);
            var profile = new PersonProfile
            {
                Id = sim.State.NewId(),
                Name = dealer.Owner,
                Role = PersonRoleTag.RivalOwner,
                BirthYear = Math.Min(dealer.FoundedYear - 20, year - age),
                AnnualIncome = 62_000 + (long)((hash >> 4) % 95) * 1_000,
                Occupation = $"Owner, {dealer.Name}",
                Hometown = dealer.Town,
                CreditScore = 715 + (int)((hash >> 8) % 95),
                RivalDealerId = dealer.Id,
            };
            sim.State.MutablePeopleRegistry[profile.Id] = profile;
        }
    }

    public static void EnsureStaffProfile(Simulation sim, StaffMember member, bool isCandidate)
    {
        EnsureStaffProfile(sim.State, sim.Content, sim.Clock.CurrentDate.Year, member, isCandidate);
    }

    internal static void EnsureStaffProfile(SimState state, ContentDatabase content, int currentYear, StaffMember member, bool isCandidate)
    {
        var roleTag = isCandidate ? PersonRoleTag.Candidate : PersonRoleTag.Staff;
        string occupation = content.Roles.TryGet(member.Role, out var roleDef) ? roleDef.Name : member.Role;
        long annualIncome = member.DailyWage * 260L;

        if (state.MutablePeopleRegistry.TryGetValue(member.Id, out var existing))
        {
            existing.Role = roleTag;
            return;
        }

        uint hash = StableHash(member.Name + "|" + member.Id);
        int age = Math.Clamp(21 + member.ExperienceYears + (int)(hash % 12), 20, 62);
        state.MutablePeopleRegistry[member.Id] = new PersonProfile
        {
            Id = member.Id,
            Name = member.Name,
            Role = roleTag,
            BirthYear = currentYear - age,
            AnnualIncome = annualIncome,
            Occupation = occupation,
            Hometown = Hometowns[hash % (uint)Hometowns.Length],
            // Independent of exact hidden skill so checking an un-interviewed resume in the Wiki cannot leak it.
            CreditScore = Math.Clamp(640 + (int)((hash >> 6) % 130) + member.ExperienceYears * 2, 560, 815),
        };
    }

    internal static CustomerProfileSeed CreateCustomerSeed(Simulation sim, long budget, int creditScore, bool loanBuyer)
    {
        var rng = sim.State.Random;
        int currentYear = sim.Clock.CurrentDate.Year;

        // Roughly 1 in 5 walk-ins can be a returning local person in good standing from the directory.
        if (rng.Chance(0.20))
        {
            var returningPool = sim.State.PeopleRegistry.Values
                .Where(p => p.Role == PersonRoleTag.Customer
                    && (loanBuyer ? p.CreditScore < 660 : p.CreditScore >= 640)
                    && !p.OwnershipHistory.Any(r => r.How == "Repossessed")
                    && !sim.State.Loans.Any(l => l.BuyerPersonId == p.Id && l.Status == LoanStatus.Open && l.PaymentsMissed > 0)
                    && !sim.People.Values.Any(live => live.Customer?.PersonProfileId == p.Id))
                .OrderBy(p => p.Id)
                .ToList();
            if (returningPool.Count > 0)
            {
                var picked = returningPool[rng.NextInt(returningPool.Count)];
                return new CustomerProfileSeed(picked.Id, picked.Name, picked.BirthYear, picked.AnnualIncome,
                    picked.Occupation, picked.Hometown, picked.CreditScore, IsReturning: true);
            }
        }

        int age = loanBuyer ? rng.Range(21, 56) : rng.Range(24, 68);
        string occupation = Occupations[rng.NextInt(Occupations.Length)];
        string hometown = Hometowns[rng.NextInt(Hometowns.Length)];
        double incomeScale = 3.2 + rng.NextDouble() * 3.8;
        long annualIncome = MarketGuide.RoundTo(Math.Clamp(budget * incomeScale, 11_000, 145_000), 500);
        return new CustomerProfileSeed(sim.State.NewId(), sim.RandomName(), currentYear - age, annualIncome,
            occupation, hometown, creditScore, IsReturning: false);
    }

    internal static void PopulateInitialTitleHistory(Simulation sim, Car car)
    {
        if (car.IsFactoryNew || car.IsServiceVehicle || car.TitleHistory.Count > 0 || car.OwnerHistory.Count == 0)
        {
            return;
        }

        int currentYear = sim.Clock.CurrentDate.Year;
        int owners = car.OwnerHistory.Count;
        int span = Math.Max(1, currentYear - car.Year);
        for (int i = 0; i < owners; i++)
        {
            int fromYear = car.Year + i * span / owners;
            int? toYear = i == owners - 1 ? currentYear : car.Year + (i + 1) * span / owners;
            string roleNote = OwnerLabel(car.OwnerHistory[i]);
            string ownerName = SyntheticOwnerName(car.Id, i);
            car.MutableTitleHistory.Add(new CarTitleEntry(0, ownerName, roleNote, fromYear, toYear,
                i == 0 ? "Original buyer" : "Prior private owner", 0));
        }
    }

    internal static int RecordCustomerSale(Simulation sim, Person buyer, Car car, long price, bool isStoreLoan)
    {
        var profile = EnsureCustomerProfile(sim, buyer);
        string desc = sim.Describe(car);
        profile.MutableOwnershipHistory.Add(new CarOwnershipRecord(
            car.Id, desc, car.ModelId, sim.Today, null, isStoreLoan ? "Store loan purchase" : "Retail purchase", price));
        car.MutableTitleHistory.Add(new CarTitleEntry(
            profile.Id, profile.Name, profile.Occupation, sim.Clock.CurrentDate.Year, null,
            isStoreLoan ? "Bought on store loan" : "Bought retail", price));
        return profile.Id;
    }

    internal static void RecordTradeIn(Simulation sim, Person? seller, Car tradeIn, long allowance)
    {
        if (seller?.Customer is null)
        {
            return;
        }

        var profile = EnsureCustomerProfile(sim, seller);
        string desc = sim.Describe(tradeIn);
        int activeIdx = profile.MutableOwnershipHistory.FindLastIndex(
            r => r.DisposedDay is null && !string.IsNullOrEmpty(tradeIn.ModelId) && r.ModelId == tradeIn.ModelId);
        if (activeIdx >= 0)
        {
            var prior = profile.MutableOwnershipHistory[activeIdx];
            profile.MutableOwnershipHistory[activeIdx] = prior with
            {
                DisposedDay = sim.Today,
                How = "Traded in toward next car",
            };
        }
        else
        {
            profile.MutableOwnershipHistory.Add(new CarOwnershipRecord(
                tradeIn.Id, desc, tradeIn.ModelId, Math.Max(0, sim.Today - 365), sim.Today, "Traded in to store", allowance));
        }

        tradeIn.MutableTitleHistory.Add(new CarTitleEntry(
            profile.Id, profile.Name, "Trade-in seller", Math.Max(tradeIn.Year, sim.Clock.CurrentDate.Year - 3),
            sim.Clock.CurrentDate.Year, "Traded in", allowance));
    }

    internal static void RecordRepossession(Simulation sim, StoreLoan loan, Car car)
    {
        if (loan.BuyerPersonId != 0 && sim.State.MutablePeopleRegistry.TryGetValue(loan.BuyerPersonId, out var profile))
        {
            int idx = profile.MutableOwnershipHistory.FindLastIndex(r => r.CarId == car.Id && r.DisposedDay is null);
            if (idx >= 0)
            {
                var prior = profile.MutableOwnershipHistory[idx];
                profile.MutableOwnershipHistory[idx] = prior with { DisposedDay = sim.Today, How = "Repossessed" };
            }

            car.MutableTitleHistory.Add(new CarTitleEntry(
                profile.Id, profile.Name, "Defaulted borrower", Math.Max(car.Year, sim.Clock.CurrentDate.Year),
                sim.Clock.CurrentDate.Year, "Repossessed by dealership", loan.DownPayment + loan.Collected));
        }
    }

    private static PersonProfile EnsureCustomerProfile(Simulation sim, Person person)
    {
        var mind = person.Customer!;
        int id = mind.PersonProfileId != 0 ? mind.PersonProfileId : sim.State.NewId();
        if (sim.State.MutablePeopleRegistry.TryGetValue(id, out var existing))
        {
            existing.CreditScore = mind.CreditScore;
            return existing;
        }

        int currentYear = sim.Clock.CurrentDate.Year;
        var profile = new PersonProfile
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(mind.Name) ? sim.RandomName() : mind.Name,
            Role = PersonRoleTag.Customer,
            BirthYear = mind.BirthYear > 0 ? mind.BirthYear : currentYear - 34,
            AnnualIncome = mind.AnnualIncome > 0 ? mind.AnnualIncome : MarketGuide.RoundTo(Math.Max(12_000, mind.Budget * 4), 500),
            Occupation = string.IsNullOrWhiteSpace(mind.Occupation) ? "Local resident" : mind.Occupation,
            Hometown = string.IsNullOrWhiteSpace(mind.Hometown) ? "Crossroads" : mind.Hometown,
            CreditScore = mind.CreditScore,
        };
        sim.State.MutablePeopleRegistry[profile.Id] = profile;
        return profile;
    }

    internal static void BackfillLegacy(SimState state, ContentDatabase content)
    {
        int year = state.Clock.CurrentDate.Year;
        foreach (var member in state.Staff) EnsureStaffProfile(state, content, year, member, isCandidate: false);
        foreach (var candidate in state.Candidates) EnsureStaffProfile(state, content, year, candidate, isCandidate: true);

        foreach (var dealer in state.RivalDealers)
        {
            if (state.PeopleRegistry.Values.Any(p => p.RivalDealerId == dealer.Id)) continue;
            uint hash = StableHash(dealer.Owner + "|" + dealer.Id);
            int id = state.NewId();
            state.MutablePeopleRegistry[id] = new PersonProfile
            {
                Id = id,
                Name = dealer.Owner,
                Role = PersonRoleTag.RivalOwner,
                BirthYear = Math.Min(dealer.FoundedYear - 20, year - (34 + (int)(hash % 24))),
                AnnualIncome = 62_000 + (long)((hash >> 4) % 95) * 1_000,
                Occupation = $"Owner, {dealer.Name}",
                Hometown = dealer.Town,
                CreditScore = 715 + (int)((hash >> 8) % 95),
                RivalDealerId = dealer.Id,
            };
        }

        foreach (var loan in state.Loans)
        {
            if (loan.BuyerPersonId != 0 && state.PeopleRegistry.ContainsKey(loan.BuyerPersonId)) continue;
            uint hash = StableHash(loan.BuyerName + "|" + loan.Id);
            int id = loan.BuyerPersonId != 0 ? loan.BuyerPersonId : state.NewId();
            var profile = new PersonProfile
            {
                Id = id,
                Name = loan.BuyerName,
                Role = PersonRoleTag.Customer,
                BirthYear = year - (23 + (int)(hash % 36)),
                AnnualIncome = 18_000 + (long)((hash >> 3) % 45) * 500,
                Occupation = Occupations[hash % (uint)Occupations.Length],
                Hometown = Hometowns[(hash >> 5) % (uint)Hometowns.Length],
                CreditScore = loan.BuyerCreditScore,
            };
            profile.MutableOwnershipHistory.Add(new CarOwnershipRecord(
                loan.CarId, loan.CarDescription, string.Empty, loan.SoldDay,
                loan.Status == LoanStatus.Repossessed ? loan.NextDueDay : null,
                loan.Status == LoanStatus.Repossessed ? "Repossessed" : "Store loan purchase",
                loan.DownPayment + loan.Financed));
            state.MutablePeopleRegistry[profile.Id] = profile;
        }
    }

    private static string OwnerLabel(OwnerArchetype archetype) => archetype switch
    {
        OwnerArchetype.MeticulousRetiree => "Meticulous retiree",
        OwnerArchetype.HighwaySalesman => "Highway commuter",
        OwnerArchetype.AverageCommuter => "Daily commuter",
        OwnerArchetype.NeglectfulOwner => "Light-maintenance owner",
        OwnerArchetype.WorkFleet => "Commercial fleet",
        OwnerArchetype.RustBeltStreetParker => "Street-parked owner",
        _ => "Private owner",
    };

    private static string SyntheticOwnerName(int carId, int index)
    {
        string[] first = ["A.", "B.", "C.", "D.", "E.", "G.", "H.", "J.", "K.", "L.", "M.", "P.", "R.", "S.", "T."];
        string[] last = ["Miller", "Davis", "Clark", "Lewis", "Walker", "Hall", "Allen", "Young", "King", "Wright", "Scott", "Green", "Baker", "Adams"];
        uint h = StableHash($"{carId}:{index}");
        return $"{first[h % (uint)first.Length]} {last[(h >> 4) % (uint)last.Length]}";
    }

    private static uint StableHash(string value)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char ch in value)
            {
                hash ^= ch;
                hash *= 16777619;
            }
            return hash;
        }
    }

    internal readonly record struct CustomerProfileSeed(
        int ProfileId,
        string Name,
        int BirthYear,
        long AnnualIncome,
        string Occupation,
        string Hometown,
        int CreditScore,
        bool IsReturning);
}
