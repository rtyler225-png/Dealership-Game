using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Customers: they arrive from the street during open hours, browse cars (well-placed cars get seen
/// first), judge each one against their budget, what they want and the guide price, then either buy or
/// leave. Their thoughts explain why. With salespeople on staff they wait for one; with none, the owner
/// sells at sticker, and some give up because nobody's around.
/// </summary>
internal sealed class CustomerSystem : ISimSystem
{
    private const int ThoughtTicks = SimTime.TicksPerMinute * 20;

    /// <summary>How long someone giving up stands there before walking off, so they can be seen to go.</summary>
    private const int LeavePauseTicks = SimTime.TicksPerMinute * 3;

    public void Tick(Simulation sim)
    {
        TrySpawn(sim);
        foreach (var person in sim.People.Values.Where(p => p.Customer is not null).OrderBy(p => p.Id).ToList())
        {
            Update(sim, person, person.Customer!);
        }

        sim.TickVehicles();
    }

    // ------------------------------------------------------------------ arrivals

    /// <summary>Expected walk-ins per open hour right now. Shown in the debug overlay.</summary>
    public static double ArrivalsPerHour(Simulation sim)
    {
        var balance = sim.Content.Balance.Customers;
        var onLot = sim.Cars.Values.Where(sim.IsForSale).ToList();

        // The first few rows draw most of the traffic. Beyond 24 cars, each additional
        // car draws progressively less traffic while still incurring its full carrying cost.
        int extraStock = Math.Max(0, onLot.Count - 24);
        double stock = onLot.Count == 0
            ? 0.2
            : 0.4 + Math.Min(24, onLot.Count) / 20.0 + 0.65 * extraStock / (24 + extraStock);
        bool hasSign = sim.World.Ground.Objects.Any(o => o.DefId == "lot_sign");
        double sign = hasSign ? 1.3 : 1.0;

        double price = 1.0;
        if (onLot.Count > 0)
        {
            double ratio = onLot.Average(c => Math.Clamp(c.StickerPrice / (double)Math.Max(1, sim.Guide.Retail(c)), 0.70, 1.60));
            price = Math.Clamp(1 + (1.1 - ratio) * 2, 0.5, 1.5);
        }

        // After 5 pm an unlit lot looks closed.
        double light = 1.0;
        if (sim.Clock.Hour >= 17)
        {
            int lights = sim.World.Ground.Objects.Count(o => o.DefId == "light_pole");
            light = Math.Clamp(0.55 + lights * 0.15, 0.55, 1.0);
        }

        double reputation = 0.6 + sim.State.Reputation * 0.8;
        double macroConfidence = sim.State.Rules.FreezeMarket
            ? 1.0
            : Math.Clamp(sim.State.Market.ConsumerConfidence, 0.75, 1.25);
        double cityTraffic = CitySystem.TrafficArrivalMultiplier(sim);
        return balance.BaseArrivalsPerHour * (sim.Scenario?.WalkInMultiplier ?? 1)
            * stock * sign * price * light * reputation * macroConfidence * cityTraffic * sim.WordOfMouth;
    }

    private static void TrySpawn(Simulation sim)
    {
        var balance = sim.Content.Balance.Customers;
        if (!sim.IsStoreOpen || sim.State.Rules.Bankrupt || Comebacks.Suspended(sim) || sim.CustomersOnLot >= sim.MaxShoppers)
        {
            return;
        }

        // On a busy lot, taper and close walk-ins earlier so shoppers already being helped can finish before closing.
        int minsLeft = sim.State.StoreHours.CloseMinute - sim.Clock.MinuteOfDay;
        if (minsLeft < 30)
        {
            return;
        }

        bool busyLot = sim.CustomersOnLot >= 12;
        bool crowded = sim.CustomersOnLot >= 8;
        if (busyLot && minsLeft < 60 || crowded && minsLeft < 45)
        {
            return;
        }

        double closeTaper = busyLot && minsLeft < 85 ? 0.45 : crowded && minsLeft < 65 ? 0.5 : 1.0;
        double perTick = ArrivalsPerHour(sim) * closeTaper / SimTime.TicksPerHour;
        if (sim.State.Random.Chance(perTick))
        {
            Spawn(sim);
        }

        // Buyers who need a loan come on top, and only to a store that offers one.
        if (sim.State.Rules.LendingEnabled && sim.State.Random.Chance(perTick * StoreLoans.ShopperShare))
        {
            Spawn(sim, loanBuyer: true);
        }
    }

    /// <summary>A customer walks in from the sidewalk now, if there's a way in. Tests use it to fill a lot.</summary>
    internal static Person? Spawn(Simulation sim, bool loanBuyer = false)
    {
        var balance = sim.Content.Balance.Customers;
        var rng = sim.State.Random;
        var lot = sim.World.LotBounds;
        var nav = sim.NavOn(0);
        int sidewalkY = Math.Min(sim.World.Height - 1, lot.Bottom);
        TileCoord? entrance = null;
        for (int attempt = 0; attempt < 10 && entrance is null; attempt++)
        {
            var tile = new TileCoord(rng.Range(lot.X, lot.Right), sidewalkY);
            if (nav.IsWalkable(tile))
            {
                entrance = tile;
            }
        }

        if (entrance is not { } door)
        {
            return null;
        }

        var content = sim.Content;
        // Someone the banks turned down takes whatever kind of car will have them.
        string? wanted = !loanBuyer && rng.Chance(Demographics.ShoppersWithAWant)
            ? CarFactory.PickWeighted(rng, content.Segments.ToList(), d => Demographics.BuyerWeight(d, sim.Market)).Id
            : null;
        (Economy.CreditGrade Credit, int CreditScore, int CanPutDown)? borrower = loanBuyer ? StoreLoans.DrawBuyer(rng) : null;
        long budget = MarketGuide.RoundTo(sim.TypicalBudgetFor(wanted)
            * (loanBuyer ? StoreLoans.BudgetFactor : 1)
            * Math.Exp(CarFactory.Normal(rng, 0, balance.BudgetSpread)), 100);
        int primeCreditScore = Math.Clamp((int)Math.Round(725 + (budget / Math.Max(1.0, sim.TypicalBuyerBudget) - 1.0) * 35 + CarFactory.Normal(rng, 0, 40)), 640, 835);
        var profileSeed = PeopleDirectory.CreateCustomerSeed(sim, budget, borrower?.CreditScore ?? primeCreditScore, loanBuyer);
        if (profileSeed.CityCitizenId > 0 && sim.State.City.FindCitizen(profileSeed.CityCitizenId) is { } citizen)
        {
            var district = sim.State.City.FindDistrict(citizen.DistrictId);
            double incomeRatio = district is { MedianIncome: > 0 }
                ? Math.Clamp(citizen.AnnualIncome / (double)district.MedianIncome, 0.85, 1.18)
                : 1.0;
            budget = MarketGuide.RoundTo(budget * (0.65 + 0.35 * incomeRatio), 100);
        }
        else if (profileSeed.IsReturning)
        {
            long incomeBudget = MarketGuide.RoundTo(Math.Clamp(profileSeed.AnnualIncome * 0.28, 900, 45_000), 100);
            budget = MarketGuide.RoundTo((budget + incomeBudget) / 2, 100);
        }

        int finalCreditScore = loanBuyer
            ? Math.Clamp(profileSeed.CreditScore, 380, 660)
            : Math.Clamp(profileSeed.CreditScore, 640, 835);
        double patienceBonus = profileSeed.IsReturning ? 15 : 0;
        var mind = new CustomerMind
        {
            Credit = borrower?.Credit,
            CreditScore = finalCreditScore,
            PersonProfileId = profileSeed.ProfileId,
            CityCitizenId = profileSeed.CityCitizenId,
            Name = profileSeed.Name,
            BirthYear = profileSeed.BirthYear,
            AnnualIncome = profileSeed.AnnualIncome,
            Occupation = profileSeed.Occupation,
            Hometown = profileSeed.Hometown,
            CanPutDown = borrower?.CanPutDown ?? 0,
            Budget = budget,
            WantedDemographic = wanted,
            PatienceMinutes = rng.Range(balance.MinPatienceMinutes, balance.MaxPatienceMinutes) + patienceBonus,
            Haggle = (HaggleStyle)rng.NextInt(3),
            CarsToBrowse = rng.Range(balance.MinCarsToBrowse, balance.MaxCarsToBrowse + 1),
            JustLooking = rng.Chance(loanBuyer ? StoreLoans.JustLookingShare : balance.JustLookingShare),
            Entrance = door,
        };
        if (profileSeed.IsReturning)
        {
            mind.Mood = Math.Min(1.0, mind.Mood + 0.12);
        }
        if (sim.State.City.CachedCampaignMoodBonus > 0)
        {
            mind.Mood = Math.Min(1.0, mind.Mood + sim.State.City.CachedCampaignMoodBonus);
        }

        var person = sim.AddPerson(PersonKind.Customer, door.Center);
        person.Customer = mind;
        if (profileSeed.IsReturning && !loanBuyer)
        {
            person.Think("Back for another car!", sim.Clock.Tick + ThoughtTicks, true);
        }
        sim.Publish(new CustomerArrived(sim.Clock.Tick, person.Id));
        // A loan buyer the store's terms rule out hears it at the door, before taking up anyone's time.
        if (loanBuyer && StoreLoans.WhyNot(sim, mind) is not null
            || sim.HasSalesStaffOnShift && !sim.Cars.Values.Any(sim.IsForSale))
            mind.StateUntil = sim.Clock.Tick + SimTime.TicksFromMinutes(5);
        else
            PickNextCar(sim, person, mind);
        return person;
    }

    // ------------------------------------------------------------------ the visit

    private static void Update(Simulation sim, Person person, CustomerMind mind)
    {
        long now = sim.Clock.Tick;
        double walk = sim.Content.Balance.Customers.WalkMetersPerTick;

        // At closing time, anyone still just browsing heads out.
        if (!sim.IsStoreOpen && mind.State is CustomerState.Arriving or CustomerState.Browsing or CustomerState.Looking
            or CustomerState.GoingToWait or CustomerState.WaitingForHelp)
        {
            Leave(sim, person, mind, "They're closing", unhappy: mind.State == CustomerState.WaitingForHelp);
        }

        switch (mind.State)
        {
            case CustomerState.Arriving:
                if (now < mind.StateUntil) break;
                if (mind.Credit is not null && StoreLoans.WhyNot(sim, mind) is { } atTheDoor) Leave(sim, person, mind, atTheDoor);
                else PickNextCar(sim, person, mind);
                break;
            case CustomerState.Browsing:
                if (TargetGone(sim, mind))
                {
                    PickNextCar(sim, person, mind);
                }
                else if (person.Advance(walk))
                {
                    mind.State = CustomerState.Looking;
                    mind.StateUntil = now + (long)(sim.Content.Balance.Customers.LookMinutes * SimTime.TicksPerMinute * (0.6 + sim.State.Random.NextDouble() * 0.8));
                    if (sim.FindCar(mind.TargetCarId) is { } car)
                    {
                        FaceTowards(person, car.Position);
                    }
                }

                break;

            case CustomerState.Looking:
                if (now >= mind.StateUntil)
                {
                    if (sim.FindCar(mind.TargetCarId) is { } car && sim.IsForSale(car))
                    {
                        Evaluate(sim, person, mind, car);
                        if (SeeksHelpNow(sim, person, mind, car)) break;
                    }

                    if (mind.SeenCars.Count >= mind.CarsToBrowse)
                    {
                        Decide(sim, person, mind);
                    }
                    else
                    {
                        PickNextCar(sim, person, mind);
                    }
                }

                break;

            case CustomerState.GoingToWait:
                if (TargetGone(sim, mind))
                {
                    Decide(sim, person, mind);
                }
                else if (now % SimTime.TicksPerMinute == 0 && SalesWork.TryReceive(sim, person, mind))
                {
                    // Someone came free on the way over.
                }
                else if (person.Advance(walk))
                {
                    mind.State = CustomerState.WaitingForHelp;
                    mind.WaitStarted = now;
                    if (sim.FindCar(mind.TargetCarId) is { } car)
                    {
                        FaceTowards(person, car.Position);
                    }
                }

                break;

            case CustomerState.WaitingForHelp:
                UpdateWaiting(sim, person, mind, now);
                break;

            case CustomerState.Signing:
                if (now >= mind.StateUntil)
                {
                    if (sim.FindCar(mind.TargetCarId) is { Status: CarStatus.OnStall } car)
                    {
                        if (mind.Credit is null)
                        {
                            person.Think("I'll take it!", now + ThoughtTicks, true);
                            sim.CompleteSale(person, car, car.StickerPrice, 0);
                        }
                        else if (StoreLoans.WhyNot(sim, mind, car, mind.AgreedLoan) is { } refused)
                        {
                            Leave(sim, person, mind, refused);
                        }
                        else
                        {
                            sim.CompleteLoanSale(person, car, 0);
                        }
                    }
                    else
                    {
                        Leave(sim, person, mind, "Someone else got it", unhappy: true);
                    }
                }

                break;

            case CustomerState.Leaving:
                if (mind.StateUntil > 0)
                {
                    if (now < mind.StateUntil) break;
                    mind.StateUntil = 0;
                    if (!sim.WalkTo(person, mind.Entrance)) person.StopMoving();
                }

                if (person.Advance(walk))
                {
                    sim.RemovePerson(person);
                    sim.Publish(new CustomerLeft(now, person.Id, mind.Bought, mind.LeaveReason ?? "Done browsing", mind.Unhappy));
                }

                break;

            case CustomerState.WithSalesperson:
                // The salesperson leads this part (see SalesWork); the customer just follows where they're sent.
                if (sim.FindPerson(mind.SalespersonId)?.Staff?.CustomerId != person.Id)
                {
                    ReleaseFromSalesperson(sim, person, mind, retryPurchase: true);
                }
                else
                {
                    person.Advance(walk);
                }

                break;
        }
    }

    internal static void ReleaseFromSalesperson(Simulation sim, Person person, CustomerMind mind, bool retryPurchase)
    {
        mind.AgreedLoan = null;
        mind.SalespersonId = 0;
        person.StopMoving();
        if (!sim.IsStoreOpen)
        {
            Leave(sim, person, mind, "They're closing");
        }
        else if (retryPurchase && mind.TargetMaxPay > 0 && !TargetGone(sim, mind))
        {
            mind.State = CustomerState.WaitingForHelp;
            mind.WaitStarted = sim.Clock.Tick;
        }
        else if (mind.SeenCars.Count >= mind.CarsToBrowse)
        {
            Decide(sim, person, mind);
        }
        else
        {
            PickNextCar(sim, person, mind);
        }
    }

    private static void UpdateWaiting(Simulation sim, Person person, CustomerMind mind, long now)
    {
        if (TargetGone(sim, mind))
        {
            Decide(sim, person, mind);
            return;
        }

        double waited = (now - mind.WaitStarted) / (double)SimTime.TicksPerMinute;

        // A People Person on the floor keeps waiting customers happy for longer.
        double patienceBonus = sim.StaffOnShift("salesperson")
            .Select(s => s.Modifier(sim.Content, TraitModifiers.CustomerPatience))
            .DefaultIfEmpty(0)
            .Max();
        double patience = mind.PatienceMinutes * (1 + patienceBonus);
        mind.Mood = Math.Clamp(0.7 - waited / patience * 0.6, 0, 1);
        if (waited > patience * 0.5 && now > person.ThoughtUntil)
        {
            person.Think("Is anyone working here?", now + ThoughtTicks, false);
        }

        if (waited >= patience)
        {
            sim.ChangeReputation(-0.004);
            Leave(sim, person, mind, "No one's helping me", unhappy: true);
        }
    }

    private static bool TargetGone(Simulation sim, CustomerMind mind) =>
        mind.TargetCarId != 0 && !(sim.FindCar(mind.TargetCarId) is { } car && sim.IsForSale(car));

    private static void PickNextCar(Simulation sim, Person person, CustomerMind mind)
    {
        var rng = sim.State.Random;
        var candidates = sim.Cars.Values
            .Where(c => sim.IsForSale(c) && !mind.SeenCars.Contains(c.Id))
            .OrderBy(c => c.Id)
            .ToList();

        if (candidates.Count == 0)
        {
            if (!sim.Cars.Values.Any(sim.IsForSale))
            {
                person.Think("Where are all the cars?", sim.Clock.Tick + ThoughtTicks, false);
            }

            Decide(sim, person, mind);
            return;
        }

        // Someone after a kind of car heads for those first and only then glances at the rest. Better-placed cars
        // catch the eye first.
        bool largeLot = sim.World.LotBounds.Width >= 70 || sim.World.LotBounds.Height >= 60;
        var suited = candidates.Where(c => Suits(sim, mind, c)).ToList();
        var car = CarFactory.PickWeighted(rng, suited.Count > 0 ? suited : candidates, c =>
        {
            double visibility = sim.World.FindStall(c.StallId) is { } stall ? sim.StallVisibility(stall) : 0.2;
            double weight = (0.15 + visibility) * (0.15 + visibility);
            if (!largeLot) return weight;
            double dist = person.Position.DistanceTo(c.Position);
            return weight / (1.0 + dist / 45.0);
        });

        mind.MutableSeenCars.Add(car.Id);
        mind.TargetCarId = car.Id;
        if (sim.ViewingSpot(car, person.Position) is { } spot && sim.WalkTo(person, spot))
        {
            mind.State = CustomerState.Browsing;
            return;
        }

        // Can't reach it: count it as seen and try another next tick.
        mind.State = CustomerState.Looking;
        mind.StateUntil = sim.Clock.Tick;
    }

    /// <summary>Whether the car is the kind this shopper came for (any car, if they're open to anything).</summary>
    internal static bool Suits(Simulation sim, CustomerMind mind, Car car) =>
        mind.WantedDemographic is not { } wanted || sim.Guide.SegmentIdFor(car) == wanted;

    /// <summary>Judges a car: the most they'd pay for it, and the thought it gives them.</summary>
    internal static void Evaluate(Simulation sim, Person person, CustomerMind mind, Car car)
    {
        var rng = sim.State.Random;
        var content = sim.Content;
        var modelInfo = sim.GetModelInfo(car.ModelId);
        long guide = sim.Guide.BuyerValue(car);
        long now = sim.Clock.Tick;
        bool suits = Suits(sim, mind, car);

        double appeal = CarFactory.Normal(rng, 1.0, 0.07) + (modelInfo.Popularity - 0.5) * 0.1;
        appeal += mind.WantedDemographic is null ? 0 : suits ? 0.05 : -0.3;
        if (car.BuyersGuide == BuyersGuide.Warranty30 && !car.IsFactoryNew)
        {
            appeal += Comebacks.WarrantyPremium; // peace of mind is worth paying for
        }

        long maxPay = (long)(guide * appeal);

        string paint = content.PaintColors.TryGet(car.PaintId, out var p) ? p.Name.Split(' ')[^1].ToLowerInvariant() : string.Empty;

        if (!suits)
        {
            person.Think($"I'm after a {content.Segments.Get(mind.WantedDemographic!).Car}, not this", now + ThoughtTicks, false);
            return;
        }

        bool customLoan = mind.Credit is not null && sim.State.Rules.StoreLoanApr is not null;
        double? customApr = customLoan ? sim.State.Rules.StoreLoanApr : null;
        double cost = customLoan
            ? StoreLoans.EffectiveAskingPrice(sim, car.StickerPrice, StoreLoans.Quote(sim, car.StickerPrice))
            : car.StickerPrice;
        bool suckerSigned = false;
        if (cost > mind.Budget * 1.1)
        {
            if (customLoan && StoreLoans.IsSuckerForPredatoryLoan(sim, mind, car, guide))
            {
                suckerSigned = true;
            }
            else
            {
                bool predatory = customApr >= 1.0;
                if (predatory) sim.ChangeReputation(-0.002);
                mind.Rejection = predatory ? "Predatory store loan APR" : customLoan ? "Store loan payments too high" : "Over their budget";
                person.Think(predatory ? "That APR is criminal!" : customLoan ? "Those payments are too high" : "Too pricey for me", now + ThoughtTicks, false);
                return;
            }
        }

        if (car.Condition < 30 && rng.Chance(0.6))
        {
            mind.Rejection = "Cars looked too beat up";
            person.Think("Too beat up", now + ThoughtTicks, false);
            return;
        }

        // A little over what they think it's worth is fine (there's haggling); much more and they move on.
        if (cost > maxPay * 1.06 && !suckerSigned)
        {
            if (customLoan && StoreLoans.IsSuckerForPredatoryLoan(sim, mind, car, guide))
            {
                suckerSigned = true;
            }
            else
            {
                bool predatory = customApr >= 1.0;
                if (predatory) sim.ChangeReputation(-0.002);
                mind.Rejection = predatory ? "Predatory store loan APR" : customLoan ? "Store loan payments too high" : "Asking price too high";
                person.Think(predatory ? "That APR is criminal!" : customLoan ? "Those payments are too high" : $"Not worth {FormatMoney(car.StickerPrice)}", now + ThoughtTicks, false);
                return;
            }
        }

        string body = content.BodyTypes.TryGet(modelInfo.BodyType, out var b) ? b.Name.ToLowerInvariant() : "car";
        double score = (maxPay - cost) / Math.Max(1, guide) + appeal;
        mind.MutableShortlist.Add(new ShortlistEntry(car.Id, Math.Min(maxPay, (long)(mind.Budget * 1.1)), score));
        person.Think(suckerSigned ? "I can drive it home today?!" : car.StickerPrice <= maxPay * 0.95 ? $"Love that {paint} {body}!" : $"That {modelInfo.Name} looks nice", now + ThoughtTicks, true);
    }

    private static void Decide(Simulation sim, Person person, CustomerMind mind)
    {
        long now = sim.Clock.Tick;
        var choice = mind.Shortlist
            .Where(e => sim.FindCar(e.CarId) is { } listed && sim.IsForSale(listed))
            .OrderByDescending(e => e.Score)
            .FirstOrDefault();

        if (choice is null)
        {
            if (person.Thought is null || now > person.ThoughtUntil)
            {
                person.Think("Nothing for me here", now + ThoughtTicks, false);
            }

            Leave(sim, person, mind, WhyNothing(sim, mind));
            return;
        }

        // Most people only browsing leave without buying; a store with a good name talks some of them into it.
        if (!WantsToBuy(sim, mind))
        {
            person.Think("Just looking today. Maybe next week", now + ThoughtTicks, true);
            Leave(sim, person, mind, "Just looking");
            return;
        }

        var car = sim.FindCar(choice.CarId)!;
        if (mind.Credit is not null && StoreLoans.WhyNot(sim, mind, car) is { } turnedAway)
        {
            person.Think(turnedAway, now + ThoughtTicks, false);
            Leave(sim, person, mind, turnedAway);
            return;
        }

        mind.TargetCarId = car.Id;
        mind.TargetMaxPay = choice.MaxPay;

        if (sim.HasSalesStaffOnShift)
        {
            // Go to a free salesperson, or somewhere to wait for one.
            if (!SalesWork.TryReceive(sim, person, mind))
            {
                mind.State = CustomerState.GoingToWait;
                WalkSomewhereToWait(sim, person, mind, car);
            }

            return;
        }

        // No salespeople: the owner sells at sticker, if anyone's around to ask.
        var rng = sim.State.Random;
        if (rng.Chance(sim.Content.Balance.Customers.NoSalespersonWalkout))
        {
            person.Think("No one's around to help", now + ThoughtTicks, false);
            sim.ChangeReputation(-0.002);
            Leave(sim, person, mind, "No salesperson", unhappy: true);
            return;
        }

        LoanTerms? quote = mind.Credit is not null ? StoreLoans.Quote(sim, car.StickerPrice) : null;
        double effectivePrice = quote is { } offer ? StoreLoans.EffectiveAskingPrice(sim, car.StickerPrice, offer) : car.StickerPrice;
        if (effectivePrice > choice.MaxPay && !StoreLoans.IsSuckerForPredatoryLoan(sim, mind, car, sim.Guide.BuyerValue(car)))
        {
            person.Think("Wish they'd come down a bit", now + ThoughtTicks, false);
            Leave(sim, person, mind, quote is not null && sim.State.Rules.StoreLoanApr is >= 1.0
                ? "Predatory store loan APR"
                : quote is not null && sim.State.Rules.StoreLoanApr is not null
                    ? "Store loan payments too high" : "Asking price too high");
            return;
        }

        mind.AgreedLoan = quote;
        mind.State = CustomerState.Signing;
        mind.StateUntil = now + SimTime.TicksPerMinute * 15;
        person.StopMoving();
        person.Think("Where do I sign?", now + ThoughtTicks, true);
    }

    /// <summary>What stopped them, starting with what the lot didn't have at all.</summary>
    private static string WhyNothing(Simulation sim, CustomerMind mind)
    {
        var onSale = sim.Cars.Values.Where(sim.IsForSale).ToList();
        if (onSale.Count == 0) return "No cars for sale";
        if (mind.WantedDemographic is { } wanted)
        {
            onSale = onSale.Where(c => Suits(sim, mind, c)).ToList();
            if (onSale.Count == 0) return $"No {sim.Content.Segments.Get(wanted).Car} for sale";
        }

        if (onSale.All(c => c.StickerPrice > mind.Budget * 1.1)) return "Over their budget";
        return mind.Rejection ?? "Nothing took their fancy";
    }

    /// <summary>
    /// A car they'd pay the asking price for ends the browsing early if a salesperson is free to take them.
    /// People only looking finish their look round.
    /// </summary>
    private static bool SeeksHelpNow(Simulation sim, Person person, CustomerMind mind, Car car)
    {
        if (mind.JustLooking || !sim.HasSalesStaffOnShift
            || mind.Shortlist.FirstOrDefault(e => e.CarId == car.Id) is not { } liked || car.StickerPrice > liked.MaxPay
            || mind.Credit is not null && StoreLoans.WhyNot(sim, mind, car) is not null)
        {
            return false;
        }

        mind.TargetCarId = car.Id;
        mind.TargetMaxPay = liked.MaxPay;
        return SalesWork.TryReceive(sim, person, mind);
    }

    /// <summary>
    /// Waiting shoppers sit in the showroom, or the sales office if there's no showroom, near a sofa or chair when
    /// one is free. A lot with neither has them stand by the car.
    /// </summary>
    private static void WalkSomewhereToWait(Simulation sim, Person person, CustomerMind mind, Car car)
    {
        var nav = sim.NavOn(0);
        var rooms = sim.RoomsOn(0);
        var room = rooms.RoomsOfType("showroom").Concat(rooms.RoomsOfType("sales_office")).FirstOrDefault();
        if (room is not null)
        {
            // Where other shoppers already stand or are headed, so they don't pile onto one tile.
            var taken = sim.People.Values.Where(p => p.Id != person.Id && p.Customer is not null)
                .Select(p => p.IsMoving ? p.Path[^1] : TileCoord.FromWorld(p.Position)).ToHashSet();
            var seats = sim.World.Ground.Objects.Where(o => sim.Content.Objects.TryGet(o.DefId, out var def)
                    && (def.Tags.Contains("seating") || def.Tags.Contains("chair") || def.Tags.Contains("reception_desk")))
                .Select(o => new WorldPos(o.Footprint.X + o.Footprint.Width / 2.0, o.Footprint.Y + o.Footprint.Height / 2.0))
                .ToList();
            if (room.Tiles.Where(t => nav.IsWalkable(t) && !taken.Contains(t))
                    .OrderBy(t => seats.Count == 0 ? t.Center.DistanceSquaredTo(room.Center) : seats.Min(s => s.DistanceSquaredTo(t.Center)))
                    .ThenBy(t => t.Y).ThenBy(t => t.X).Take(6).Any(t => sim.WalkTo(person, t)))
            {
                person.Think("I'll wait inside", sim.Clock.Tick + ThoughtTicks, null);
                return;
            }
        }

        if (sim.ViewingSpot(car, person.Position) is { } spot)
        {
            sim.WalkTo(person, spot);
        }
    }

    internal static bool WantsToBuy(Simulation sim, CustomerMind mind) =>
        !mind.JustLooking || sim.State.Random.Chance(0.1 + 0.3 * sim.State.Reputation);

    internal static void Leave(Simulation sim, Person person, CustomerMind mind, string reason, bool unhappy = false)
    {
        if (mind.State == CustomerState.Leaving)
        {
            return;
        }

        mind.State = CustomerState.Leaving;
        mind.Unhappy |= unhappy;
        mind.LeaveReason = reason;
        mind.StateUntil = sim.Clock.Tick + LeavePauseTicks;
        person.StopMoving();
        CitySystem.RecordWalkout(sim, mind.CityCitizenId, unhappy);
    }

    internal static void FaceTowards(Person person, WorldPos target)
    {
        var delta = target - person.Position;
        person.Heading = Math.Atan2(delta.X, -delta.Y);
    }

    private static string FormatMoney(long amount) => "$" + amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
}
