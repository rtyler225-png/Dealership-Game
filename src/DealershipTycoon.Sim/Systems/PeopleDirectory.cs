using DealershipTycoon.Sim.City;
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
        if (CitySystem.PickShopperCitizen(sim, loanBuyer) is { } citizen)
        {
            string town = sim.State.City.FindDistrict(citizen.DistrictId)?.Name ?? "Crossroads";
            bool returning = citizen.PersonProfileId != 0 && sim.State.PeopleRegistry.ContainsKey(citizen.PersonProfileId);
            int profileId = returning ? citizen.PersonProfileId : sim.State.NewId();
            return new CustomerProfileSeed(
                profileId,
                citizen.Name,
                citizen.BirthYear,
                citizen.AnnualIncome,
                citizen.Occupation,
                town,
                citizen.CreditScore,
                returning,
                citizen.Id);
        }

        var rng = sim.State.Random;
        int currentYear = sim.Clock.CurrentDate.Year;

        // Fallback if a custom test constructed SimState without City initialization.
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
        if (string.IsNullOrEmpty(car.Vin))
        {
            var model = sim.State.Catalog.FindModel(car.ModelId);
            var maker = model is not null ? sim.State.Catalog.FindManufacturer(model.ManufacturerId) : null;
            var spec = !string.IsNullOrEmpty(car.ModelYearSpecId) ? sim.State.Catalog.FindSpec(car.ModelYearSpecId) : null;
            var chassis = spec is not null ? sim.State.Catalog.FindChassis(spec.ChassisId) : null;
            car.Vin = VinGenerator.Generate(car.Id, car.Year, car.ModelId, model?.BodyType ?? "sedan",
                model?.ManufacturerId ?? "", maker?.NationId ?? "usa", chassis?.Drivetrain.ToString() ?? "", spec?.EngineId ?? "");
        }

        if (car.IsFactoryNew || car.IsServiceVehicle || car.TitleHistory.Count > 0 || car.OwnerHistory.Count == 0)
        {
            return;
        }

        int currentYear = sim.Clock.CurrentDate.Year;
        int owners = car.OwnerHistory.Count;
        int span = Math.Max(1, currentYear - car.Year);
        int remainingMiles = Math.Max(0, car.ActualMileage);
        int odo = 0;
        for (int i = 0; i < owners; i++)
        {
            int fromYear = car.Year + i * span / owners;
            int? toYear = i == owners - 1 ? currentYear : car.Year + (i + 1) * span / owners;
            int miles = i == owners - 1 ? remainingMiles : car.ActualMileage / owners;
            remainingMiles -= miles;
            odo += miles;
            string roleNote = OwnerLabel(car.OwnerHistory[i]);
            string ownerName = SyntheticOwnerName(car.Id, i);
            car.MutableTitleHistory.Add(new CarTitleEntry(0, ownerName, roleNote, fromYear, toYear,
                i == 0 ? "Original buyer" : "Prior private owner", 0, miles, odo, "No accidents reported", "Clean"));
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
            isStoreLoan ? "Bought on store loan" : "Bought retail", price,
            0, car.ActualMileage,
            isStoreLoan ? "Purchased on dealership financing" : "Purchased from dealership",
            car.TitleBrand));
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

        if (tradeIn.MutableTitleHistory.Count > 0 && tradeIn.MutableTitleHistory[^1].PersonId == 0)
        {
            var last = tradeIn.MutableTitleHistory[^1];
            tradeIn.MutableTitleHistory[^1] = last with
            {
                PersonId = profile.Id,
                OwnerName = profile.Name,
                RoleNote = profile.Occupation,
                ToYear = sim.Clock.CurrentDate.Year,
                Event = "Traded in",
                Price = allowance,
                OdometerAtEnd = tradeIn.ActualMileage,
            };
        }
        else
        {
            tradeIn.MutableTitleHistory.Add(new CarTitleEntry(
                profile.Id, profile.Name, "Trade-in seller", Math.Max(tradeIn.Year, sim.Clock.CurrentDate.Year - 3),
                sim.Clock.CurrentDate.Year, "Traded in", allowance,
                0, tradeIn.ActualMileage, "Traded in toward another car", tradeIn.TitleBrand));
        }
    }

    internal static void RecordPrivatePurchase(Simulation sim, Deals.PrivatePurchaseOffer offer, Car car, long price)
    {
        if (!sim.State.MutablePeopleRegistry.TryGetValue(offer.PersonProfileId, out var profile))
        {
            int id = offer.PersonProfileId > 0 ? offer.PersonProfileId : sim.State.NewId();
            profile = new PersonProfile
            {
                Id = id,
                Name = string.IsNullOrEmpty(offer.SellerName) ? "Private seller" : offer.SellerName,
                Role = PersonRoleTag.Customer,
                BirthYear = offer.BirthYear,
                AnnualIncome = 0,
                Occupation = string.IsNullOrEmpty(offer.Occupation) ? "Local resident" : offer.Occupation,
                Hometown = string.IsNullOrEmpty(offer.Hometown) ? sim.State.City.CityName : offer.Hometown,
                CreditScore = 700,
                RivalDealerId = string.Empty,
            };
            sim.State.MutablePeopleRegistry[profile.Id] = profile;
        }

        string desc = sim.Describe(car);
        profile.MutableOwnershipHistory.Add(new CarOwnershipRecord(
            car.Id, desc, car.ModelId, Math.Max(0, sim.Today - 365), sim.Today, "Sold privately to store", price));

        if (car.MutableTitleHistory.Count > 0 && car.MutableTitleHistory[^1].PersonId == 0)
        {
            var last = car.MutableTitleHistory[^1];
            car.MutableTitleHistory[^1] = last with
            {
                PersonId = profile.Id,
                OwnerName = profile.Name,
                RoleNote = profile.Occupation,
                ToYear = sim.Clock.CurrentDate.Year,
                Event = "Sold privately",
                Price = price,
                OdometerAtEnd = car.ActualMileage,
            };
        }
        else
        {
            car.MutableTitleHistory.Add(new CarTitleEntry(
                profile.Id, profile.Name, profile.Occupation, Math.Max(car.Year, sim.Clock.CurrentDate.Year - 3),
                sim.Clock.CurrentDate.Year, "Sold privately", price,
                0, car.ActualMileage, "Sold privately to dealership", car.TitleBrand));
        }
    }

    internal static void RecordRepossession(Simulation sim, StoreLoan loan, Car car, int milesDriven = 0, bool roughHandled = false)
    {
        if (roughHandled && car.TitleBrand == "Clean")
        {
            car.TitleBrand = "Accident reported";
        }

        if (loan.BuyerPersonId != 0 && sim.State.MutablePeopleRegistry.TryGetValue(loan.BuyerPersonId, out var profile))
        {
            int idx = profile.MutableOwnershipHistory.FindLastIndex(r => r.CarId == car.Id && r.DisposedDay is null);
            if (idx >= 0)
            {
                var prior = profile.MutableOwnershipHistory[idx];
                profile.MutableOwnershipHistory[idx] = prior with { DisposedDay = sim.Today, How = "Repossessed" };
            }

            string incident = roughHandled
                ? "Recovered with severe collision / rough-handling damage"
                : "Recovered after missed payments with neglect wear";
            string status = roughHandled ? "Accident reported" : car.TitleBrand;
            car.MutableTitleHistory.Add(new CarTitleEntry(
                profile.Id, profile.Name, "Defaulted borrower", Math.Max(car.Year, sim.Clock.CurrentDate.Year),
                sim.Clock.CurrentDate.Year, "Repossessed by dealership", loan.DownPayment + loan.Collected,
                milesDriven, car.ActualMileage, incident, status));
        }
    }

    internal static void BackfillLegacyHistory(SimState state, ContentDatabase content)
    {
        foreach (var car in state.Cars.Values.Concat(state.AuctionCars.Values).Concat(state.LoanCars.Values))
        {
            if (string.IsNullOrEmpty(car.Vin))
            {
                var model = state.Catalog.FindModel(car.ModelId);
                var maker = model is not null ? state.Catalog.FindManufacturer(model.ManufacturerId) : null;
                var spec = !string.IsNullOrEmpty(car.ModelYearSpecId) ? state.Catalog.FindSpec(car.ModelYearSpecId) : null;
                var chassis = spec is not null ? state.Catalog.FindChassis(spec.ChassisId) : null;
                string body = model?.BodyType ?? (content.CarModels.TryGet(car.ModelId, out var fixedM) ? fixedM.BodyType : "sedan");
                string nation = maker?.NationId ?? "usa";
                car.Vin = VinGenerator.Generate(car.Id, car.Year, car.ModelId, body, model?.ManufacturerId ?? "", nation,
                    chassis?.Drivetrain.ToString() ?? "", spec?.EngineId ?? "");
            }

            if (car.MutableTitleHistory.Count > 0 && car.ActualMileage > 0
                && car.MutableTitleHistory.All(t => t.MilesDriven == 0 && t.OdometerAtEnd == 0))
            {
                int count = car.MutableTitleHistory.Count;
                int remaining = car.ActualMileage;
                int odo = 0;
                for (int i = 0; i < count; i++)
                {
                    int miles = i == count - 1 ? remaining : car.ActualMileage / count;
                    remaining -= miles;
                    odo += miles;
                    var entry = car.MutableTitleHistory[i];
                    car.MutableTitleHistory[i] = entry with
                    {
                        MilesDriven = miles,
                        OdometerAtEnd = odo,
                        IncidentSummary = string.IsNullOrEmpty(entry.IncidentSummary) ? "No accidents reported" : entry.IncidentSummary,
                        TitleStatus = string.IsNullOrEmpty(entry.TitleStatus) ? "Clean" : entry.TitleStatus,
                    };
                }
            }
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

    internal static string OwnerLabel(OwnerArchetype archetype) => archetype switch
    {
        OwnerArchetype.MeticulousRetiree => "Meticulous retiree",
        OwnerArchetype.HighwaySalesman => "Highway commuter",
        OwnerArchetype.AverageCommuter => "Daily commuter",
        OwnerArchetype.NeglectfulOwner => "Light-maintenance owner",
        OwnerArchetype.WorkFleet => "Commercial fleet",
        OwnerArchetype.RustBeltStreetParker => "Street-parked owner",
        _ => "Private owner",
    };

    internal static string SyntheticOwnerName(int carId, int index)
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
        bool IsReturning,
        int CityCitizenId = 0);
}
