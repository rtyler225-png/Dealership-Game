using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Salespeople greet visitors, show suitable cars and handle test drives, negotiations and signing.
/// </summary>
internal static class SalesWork
{
    private const int ThoughtTicks = SimTime.TicksPerMinute * 15;

    public static bool TryStart(Simulation sim, Person person, StaffMind mind)
    {
        if (!sim.IsStoreOpen) return false;
        var waiting = sim.People.Values.Where(p => p.OnMap && p.Customer is
            { SalespersonId: 0, State: CustomerState.WaitingForHelp });
        if (sim.State.Rules.AutoBuyPrivateCars && sim.HasPrivateOffers && !waiting.Any())
        {
            foreach (var seller in sim.People.Values.Where(p => p.PrivateSeller is { State: PrivateSellerState.Arriving or PrivateSellerState.Waiting })
                         .OrderBy(p => p.PrivateSeller!.WaitStarted).ThenBy(p => p.Id))
            {
                if (sim.FindPrivateOffer(seller.PrivateSeller!.OfferId) is not
                    { Status: PrivateOfferStatus.Open, PlayerControlled: false } offer) continue;
                if (sim.FindStaff(offer.SalespersonId) is { } assigned &&
                    sim.FindPerson(assigned.PersonId)?.Staff is { Task: StaffTask.MeetingSeller } active &&
                    active.CustomerId == seller.Id) continue;
                if (!WalkToTalk(sim, person, TileCoord.FromWorld(seller.Position))) continue;
                if (seller.PrivateSeller!.State == PrivateSellerState.Arriving)
                {
                    seller.StopMoving();
                    seller.PrivateSeller.State = PrivateSellerState.Waiting;
                    seller.PrivateSeller.WaitStarted = sim.Clock.Tick;
                }
                offer.SalespersonId = mind.StaffId;
                mind.CustomerId = seller.Id;
                mind.Task = StaffTask.MeetingSeller;
                mind.TaskUntil = 0;
                return true;
            }
        }
        var browsing = sim.People.Values.Where(p => p.OnMap && p.Customer is
            { SalespersonId: 0, GreetedBySalesperson: false, State: CustomerState.Arriving or CustomerState.Browsing or CustomerState.Looking }
            && !(p.Customer.Credit is not null && StoreLoans.WhyNot(sim, p.Customer) is not null));
        foreach (var customer in waiting.OrderBy(p => p.Customer!.WaitStarted).ThenBy(p => p.Id)
            .Concat(browsing.OrderBy(p => p.Position.DistanceSquaredTo(person.Position)).ThenBy(p => p.Id)))
        {
            if (!WalkToTalk(sim, person, TileCoord.FromWorld(customer.Position))) continue;
            var cm = customer.Customer!;
            mind.CarId = cm.State == CustomerState.WaitingForHelp ? cm.TargetCarId : 0;
            if (cm.State is CustomerState.Browsing or CustomerState.Looking && !cm.Shortlist.Any(item => item.CarId == cm.TargetCarId))
                cm.MutableSeenCars.Remove(cm.TargetCarId);
            cm.SalespersonId = person.Id;
            cm.State = CustomerState.WithSalesperson;
            customer.StopMoving();
            mind.CustomerId = customer.Id;
            mind.Task = StaffTask.GoingToCustomer;
            return true;
        }
        return false;
    }

    /// <summary>
    /// A shopper who wants a car goes up to the nearest salesperson with nothing to do, who steps out to meet them
    /// partway. False when none is free.
    /// </summary>
    public static bool TryReceive(Simulation sim, Person customer, CustomerMind cm)
    {
        if (!sim.IsStoreOpen) return false;
        foreach (var person in sim.People.Values.Where(p => p.OnMap
                     && p.Staff is { Role: "salesperson", CustomerId: 0, Task: StaffTask.Idle or StaffTask.GoingToPost })
                 .OrderBy(p => p.Position.DistanceSquaredTo(customer.Position)).ThenBy(p => p.Id).ToList())
        {
            var from = TileCoord.FromWorld(customer.Position);
            if (sim.NavOn(0).FindPath(from, TileCoord.FromWorld(person.Position), NavMode.Walk) is not { } route) continue;

            // Each covers the share of the way their pace allows, so neither stands waiting for the other.
            double slow = sim.Content.Balance.Customers.WalkMetersPerTick;
            double fast = StaffSystem.WalkSpeed(sim.Content, sim.FindStaff(person.Staff!.StaffId)!);
            var meet = route.Count == 0 ? from : route[Math.Min(route.Count - 1, (int)(route.Count * slow / (slow + fast)))];
            if (!sim.WalkTo(customer, meet)) continue;
            var mind = person.Staff!;
            if (!WalkToTalk(sim, person, meet)) person.StopMoving();
            mind.CarId = cm.TargetCarId;
            mind.CustomerId = customer.Id;
            mind.Task = StaffTask.GoingToCustomer;
            cm.SalespersonId = person.Id;
            cm.State = CustomerState.WithSalesperson;
            customer.Think("Can you help me?", sim.Clock.Tick + ThoughtTicks, true);
            return true;
        }
        return false;
    }

    private static void MeetSeller(Simulation sim, StaffMember staff, Person person, StaffMind mind, double walk)
    {
        var seller = sim.FindPerson(mind.CustomerId)?.PrivateSeller;
        var offer = seller is null ? null : sim.FindPrivateOffer(seller.OfferId);
        void Finish()
        {
            if (offer?.SalespersonId == staff.Id) offer.SalespersonId = 0;
            StaffSystem.BackToPost(sim, person, mind);
        }

        if (!sim.IsStoreOpen || !sim.State.Rules.AutoBuyPrivateCars || seller?.State != PrivateSellerState.Waiting ||
            offer is not { Status: PrivateOfferStatus.Open, PlayerControlled: false } || offer.SalespersonId != staff.Id ||
            sim.FindAnyCar(offer.CarId) is not { } car)
        {
            Finish();
            return;
        }

        if (mind.TaskUntil == 0)
        {
            if (!person.Advance(walk)) return;
            if (!offer.Appraised) sim.AppraisePrivateOffer(offer.Id);
            // Leave a visible intervention window after the appraisal, even when the asking price is low.
            mind.TaskUntil = sim.Clock.Tick + 8 * SimTime.TicksPerMinute;
            person.Think("Appraising a seller's car", mind.TaskUntil, null);
            return;
        }
        if (sim.Clock.Tick < mind.TaskUntil) return;

        // Only the public, as-inspected guide informs bids. The normal negotiation decides acceptance.
        long limit = Math.Min(offer.AskingPrice, sim.Guide.AuctionWholesale(car));
        long price = offer.Round == 0 ? Math.Min(limit, MarketGuide.RoundTo(limit * 0.90, 25)) : limit;
        bool canBuy = !sim.State.Rules.Bankrupt && !Comebacks.Suspended(sim) && sim.ParkingRoom > 0 &&
            sim.MeetsSaleStandard(car) && price >= 25 && price > offer.LastOffer &&
            (sim.State.Rules.Sandbox || sim.GetCashOutlook().CashAfterBills >= price);
        if (canBuy && sim.OfferPrivatePurchase(offer.Id, price).Succeeded &&
            offer.Status == PrivateOfferStatus.Open && price < limit)
        {
            mind.TaskUntil = sim.Clock.Tick + 4 * SimTime.TicksPerMinute;
            return;
        }
        if (offer.Status == PrivateOfferStatus.Open) sim.DeclinePrivateOffer(offer.Id);
        Finish();
    }

    public static void Update(Simulation sim, StaffMember staff, Person person, StaffMind mind, double walk, double speed)
    {
        long now = sim.Clock.Tick;
        if (mind.Task == StaffTask.MeetingSeller)
        {
            MeetSeller(sim, staff, person, mind, walk);
            return;
        }
        var customer = sim.FindPerson(mind.CustomerId);
        if (customer?.Customer is not { } cm)
        {
            EndTestDrive(sim, mind, person, null);
            StaffSystem.BackToPost(sim, person, mind);
            return;
        }

        if (mind.Task is StaffTask.GoingToCustomer or StaffTask.Talking or StaffTask.ShowingCar)
        {
            UpdateOnLot(sim, person, mind, customer, cm, walk, speed);
            return;
        }

        if (sim.FindCar(mind.CarId) is not { } car)
        {
            Abort(sim, person, mind, customer, cm, "Someone else bought it");
            return;
        }

        switch (mind.Task)
        {
            case StaffTask.TestDrive:
                if (now >= mind.TaskUntil)
                {
                    EndTestDrive(sim, mind, person, customer);
                    string? found = DiscoverDefects(sim, car, cm);
                    customer.Think(found is null ? "What's your best price?" : $"Hmm... {found.ToLowerInvariant()}?", now + ThoughtTicks, found is null ? null : false);
                    mind.Task = StaffTask.Negotiating;
                    mind.TaskUntil = now + (long)(SimTime.TicksPerMinute * 6 / speed);
                    mind.DealId = cm.Credit is null ? sim.OpenDeal(customer, cm, person, staff, car).Id : 0;
                }

                break;

            case StaffTask.Negotiating:
            {
                var openDeal = sim.FindDeal(mind.DealId);
                bool agreed;
                long price;
                string reason;
                if (openDeal is { PlayerControlled: true })
                {
                    // The player is negotiating: wait for them.
                    if (openDeal.Status == Deals.DealStatus.Open)
                    {
                        break;
                    }

                    agreed = openDeal.Status == Deals.DealStatus.Agreed;
                    price = openDeal.AgreedPrice;
                    reason = openDeal.LastReply ?? "No deal";
                }
                else
                {
                    if (now < mind.TaskUntil)
                    {
                        break;
                    }

                    if (cm.Credit is not null)
                    {
                        (agreed, price, reason) = AgreeLoan(sim, cm, car);
                    }
                    else if (openDeal is { HasTradeIn: true, TradeInAccepted: false } && sim.State.Random.Chance(0.25))
                    {
                        (agreed, price, reason) = (false, 0, "They wouldn't take my trade");
                    }
                    else
                    {
                        if (openDeal is { TradeInAccepted: true } && openDeal.TradeInAllowance < openDeal.CustomerTradeNumber)
                        {
                            // Salespeople bump the trade toward the customer's number; better ones get closer.
                            long gap = openDeal.CustomerTradeNumber - openDeal.TradeInAllowance;
                            long bumped = openDeal.TradeInAllowance + (long)(gap * (0.4 + 0.4 * (staff.NegotiationSkill / 100.0)));
                            openDeal.TradeInAllowance = Inventory.MarketGuide.RoundTo(bumped, 25);
                        }

                        (agreed, price, reason) = Negotiate(sim, staff, cm, car, openDeal?.TradeInPenalty ?? 0);
                    }

                    if (openDeal is not null)
                    {
                        openDeal.Status = agreed ? Deals.DealStatus.Agreed : Deals.DealStatus.WalkedAway;
                        openDeal.AgreedPrice = price;
                    }
                }

                if (!agreed)
                {
                    sim.Publish(new DealFellThrough(now, car.Id, reason));
                    Abort(sim, person, mind, customer, cm, reason);
                    return;
                }

                mind.AgreedPrice = price;
                customer.Think("Deal!", now + ThoughtTicks, true);
                if (OfficeSpots(sim, person.Position) is { } spots && sim.WalkTo(person, spots.Staff))
                {
                    sim.WalkTo(customer, spots.Customer);
                    mind.Task = StaffTask.GoingToOffice;
                }
                else
                {
                    mind.Task = StaffTask.Signing;
                    mind.TaskUntil = now + SimTime.TicksPerMinute * 15;
                }

                break;
            }

            case StaffTask.GoingToOffice:
                if (person.Advance(walk))
                {
                    mind.Task = StaffTask.Signing;
                    mind.TaskUntil = now + SimTime.TicksPerMinute * 10;
                }

                break;

            case StaffTask.Signing:
                if (now >= mind.TaskUntil && !customer.IsMoving)
                {
                    if (car.Status != CarStatus.OnStall)
                    {
                        Abort(sim, person, mind, customer, cm, "Someone else bought it");
                        return;
                    }

                    if (cm.Credit is not null && StoreLoans.WhyNot(sim, cm, car, cm.AgreedLoan) is { } refused)
                    {
                        Abort(sim, person, mind, customer, cm, refused);
                        return;
                    }

                    staff.CarsSold++;
                    staff.GrossProfit += mind.AgreedPrice - car.TotalInvested;
                    double repDelta = 0.04 * staff.Modifier(sim.Content, TraitModifiers.ReviewScore);
                    if (Math.Abs(repDelta) > 0.0001)
                    {
                        sim.ChangeReputation(repDelta);
                    }

                    if (staff.GainExperience(0.35))
                    {
                        sim.Publish(new StaffSkillImproved(now, staff.Id, staff.Name, staff.SkillScore));
                    }

                    var signedDeal = sim.FindDeal(mind.DealId);
                    if (cm.Credit is null)
                    {
                        sim.CompleteSale(customer, car, mind.AgreedPrice, staff.Id);
                    }
                    else
                    {
                        sim.CompleteLoanSale(customer, car, staff.Id);
                    }

                    if (signedDeal is { TradeInAccepted: true })
                    {
                        sim.TakeTradeIn(signedDeal, customer);
                    }

                    if (signedDeal is not null)
                    {
                        sim.CloseDeal(signedDeal);
                    }
                    person.Think("Another one sold!", now + ThoughtTicks, true);
                    StaffSystem.BackToPost(sim, person, mind);
                }

                break;
        }
    }

    private static void UpdateOnLot(Simulation sim, Person person, StaffMind mind, Person customer, CustomerMind cm, double walk, double speed)
    {
        long now = sim.Clock.Tick;
        if (!sim.IsStoreOpen && mind.Task == StaffTask.GoingToCustomer)
        {
            FinishGreeting(sim, person, mind, customer, cm);
            return;
        }

        if (mind.Task == StaffTask.GoingToCustomer)
        {
            // Either of them may be the one walking over.
            if (!person.Advance(walk) || customer.IsMoving) return;
            cm.GreetedBySalesperson = true;
            mind.Task = StaffTask.Talking;
            mind.TaskUntil = now + (long)(SimTime.TicksFromMinutes(5) / speed);
            person.Think(mind.CarId == 0 ? "What are you looking for?" : "Ready for a test drive?", now + ThoughtTicks, true);
            return;
        }

        if (mind.Task == StaffTask.Talking && now < mind.TaskUntil) return;
        var car = sim.FindCar(mind.CarId);
        if (mind.Task == StaffTask.ShowingCar)
        {
            if (car is null || !sim.IsForSale(car) || car.StallId != mind.TargetStallId)
            {
                if (!TryShowCar(sim, person, mind, customer, cm)) FinishGreeting(sim, person, mind, customer, cm);
                return;
            }
            if (!person.Advance(walk) || customer.IsMoving) return;

            // They look the car over before saying what they think.
            if (mind.TaskUntil == 0)
            {
                mind.TaskUntil = now + (long)(sim.Content.Balance.Customers.LookMinutes * SimTime.TicksPerMinute / speed);
                CustomerSystem.FaceTowards(customer, car.Position);
                CustomerSystem.FaceTowards(person, car.Position);
            }
            if (now < mind.TaskUntil) return;

            var choice = cm.Shortlist.FirstOrDefault(item => item.CarId == car.Id);
            if (choice is null)
            {
                CustomerSystem.Evaluate(sim, customer, cm, car);
                choice = cm.Shortlist.FirstOrDefault(item => item.CarId == car.Id);
            }
            if (choice is null)
            {
                if (!TryShowCar(sim, person, mind, customer, cm))
                {
                    person.Think("Not the one for them", now + ThoughtTicks, false);
                    FinishGreeting(sim, person, mind, customer, cm);
                }
                return;
            }
            if (!CustomerSystem.WantsToBuy(sim, cm))
            {
                Abort(sim, person, mind, customer, cm, "Thanks, I'm just looking today", "Just looking");
                return;
            }
            cm.TargetMaxPay = choice.MaxPay;
        }
        else if (car is null || !sim.IsForSale(car))
        {
            if (!TryShowCar(sim, person, mind, customer, cm)) FinishGreeting(sim, person, mind, customer, cm, noMatch: true);
            return;
        }

        if (cm.Credit is not null && StoreLoans.WhyNot(sim, cm, car) is { } turnedAway)
        {
            Abort(sim, person, mind, customer, cm, turnedAway);
            return;
        }

        BeginTestDrive(sim, person, mind, customer, cm, car);
    }

    private static bool TryShowCar(Simulation sim, Person person, StaffMind mind, Person customer, CustomerMind cm)
    {
        if (cm.GuidedCarsShown >= 2) return false;
        var choices = cm.Shortlist.ToDictionary(item => item.CarId, item => item.Score);
        var occupied = sim.People.Values.Where(p => p.Id != person.Id && p.Staff is { Role: "salesperson", CarId: not 0 })
            .Select(p => p.Staff!.CarId).ToHashSet();
        foreach (var car in sim.Cars.Values.Where(c => sim.IsForSale(c) && !c.BatteryFlat && !occupied.Contains(c.Id)
                     && (!cm.SeenCars.Contains(c.Id) || choices.ContainsKey(c.Id)) && c.Id != mind.CarId && c.StickerPrice <= cm.Budget * 1.1
                     && CustomerSystem.Suits(sim, cm, c))
                 .OrderByDescending(c => choices.GetValueOrDefault(c.Id, double.NegativeInfinity))
                 .ThenBy(c => c.StickerPrice).ThenBy(c => c.Position.DistanceSquaredTo(customer.Position)).ThenBy(c => c.Id))
        {
            if (sim.World.FindStall(car.StallId)?.Level != 0 || sim.ViewingSpot(car, customer.Position) is not { } spot) continue;
            if (!WalkToTalk(sim, person, spot) || !sim.WalkTo(customer, spot)) continue;
            cm.GuidedCarsShown++;
            cm.MutableSeenCars.Add(car.Id);
            cm.TargetCarId = mind.CarId = car.Id;
            cm.TargetMaxPay = 0;
            mind.TargetStallId = car.StallId;
            mind.Task = StaffTask.ShowingCar;
            mind.TaskUntil = 0;
            person.Think($"Let me show you the {sim.GetModelInfo(car.ModelId).Name}", sim.Clock.Tick + ThoughtTicks, true);
            customer.Think("I'll take a look", sim.Clock.Tick + ThoughtTicks, true);
            return true;
        }
        return false;
    }

    private static void BeginTestDrive(Simulation sim, Person person, StaffMind mind, Person customer, CustomerMind cm, Car car)
    {
        if (car.BatteryFlat)
        {
            if (sim.Content.Symptoms.TryGet("hard_cold_start", out var deadBattery)) SymptomEngine.RecordObservation(car, deadBattery);
            sim.ChangeReputation(-0.005);
            Abort(sim, person, mind, customer, cm, "Battery's dead—it won't even start");
            return;
        }
        car.DaysSinceStarted = 0;
        mind.Task = StaffTask.TestDrive;
        mind.TaskUntil = sim.Clock.Tick + (long)(SimTime.TicksPerMinute * sim.Content.Balance.Staff.TestDriveMinutes);
        car.Status = CarStatus.OnTestDrive;
        person.OnMap = customer.OnMap = false;
        person.StopMoving();
        customer.StopMoving();
    }

    private static void FinishGreeting(Simulation sim, Person person, StaffMind mind, Person customer, CustomerMind cm, bool noMatch = false)
    {
        if (noMatch) person.Think("Nothing that fits your search right now", sim.Clock.Tick + ThoughtTicks);
        CustomerSystem.ReleaseFromSalesperson(sim, customer, cm, retryPurchase: false);
        StaffSystem.BackToPost(sim, person, mind);
    }

    /// <summary>
    /// A loan buyer doesn't haggle: they take the loan on the store's terms unless the drive turned something up that
    /// makes the car not worth its asking price to them.
    /// </summary>
    private static (bool Deal, long Price, string Reason) AgreeLoan(Simulation sim, CustomerMind cm, Car car)
    {
        if (StoreLoans.WhyNot(sim, cm, car) is { } refused) return (false, 0, refused);
        var terms = StoreLoans.Quote(sim, car.StickerPrice);
        if (StoreLoans.EffectiveAskingPrice(sim, car.StickerPrice, terms) > cm.TargetMaxPay * 1.06
            && !StoreLoans.IsSuckerForPredatoryLoan(sim, cm, car, sim.Guide.BuyerValue(car)))
            return (false, 0, sim.State.Rules.StoreLoanApr is >= 1.0 ? "Predatory store loan APR"
                : sim.State.Rules.StoreLoanApr is null ? "Not worth it after the test drive" : "Store loan payments too high");
        cm.AgreedLoan = terms;
        return (true, terms.Total, string.Empty);
    }

    /// <summary>
    /// The salesperson's pitch against the customer's limit. Skill and the Closer trait stretch what the customer
    /// will pay. Staff respect the discount limit and any tighter gross floor up to the posted price.
    /// </summary>
    internal static (bool Deal, long Price, string Reason) Negotiate(Simulation sim, StaffMember staff, CustomerMind cm, Car car, long tradePenalty = 0)
    {
        var content = sim.Content;
        var rng = sim.State.Random;
        double closeMod = staff.Modifier(content, TraitModifiers.CloseChance);
        double haggleMod = staff.Modifier(content, TraitModifiers.HagglePower);
        double negSkill = staff.NegotiationSkill / 100.0;
        double sellSkill = staff.SellingSkill / 100.0;
        double persuasion = 0.02 + 0.06 * negSkill + 0.3 * closeMod + haggleMod;
        double style = cm.Haggle switch
        {
            HaggleStyle.Easygoing => 1.02,
            HaggleStyle.Grinder => 0.97,
            _ => 1.0,
        };
        double effectiveMax = cm.TargetMaxPay * (1 + persuasion) * (0.97 + 0.06 * cm.Mood) * style * (0.95 + 0.05 * staff.NeedFactor);
        effectiveMax -= tradePenalty; // a lowball trade allowance or a loan bigger than it comes out of what they'll pay

        long floor = sim.StaffPriceFloor(car);
        if (effectiveMax < floor)
        {
            return (false, 0, "Couldn't agree on a price");
        }

        long price;
        if (effectiveMax >= car.StickerPrice)
        {
            // Grinders still squeeze a little off.
            long squeeze = cm.Haggle == HaggleStyle.Grinder ? (long)(car.StickerPrice * 0.02) : 0;
            price = Math.Max(floor, car.StickerPrice - squeeze);
        }
        else
        {
            price = floor + (long)((effectiveMax - floor) * (0.4 + 0.4 * negSkill));
        }

        price = Math.Min(car.StickerPrice, Math.Max(floor, price / 25 * 25));

        bool hasOffice = sim.RoomsOn(0).RoomsOfType("sales_office").Any();
        double bargainBoost = price <= effectiveMax * 0.6 ? 0.25 : 0;
        double closeChance = 0.8 + 0.15 * sellSkill + closeMod + bargainBoost + (hasOffice ? 0 : -0.1) - (1 - staff.NeedFactor) * 0.5;
        if (!rng.Chance(closeChance))
        {
            return (false, 0, "I need to think about it");
        }

        return (true, price, string.Empty);
    }

    /// <summary>On a test drive, each problem nobody knew about may show up. Found problems lower what the customer will pay.</summary>
    private static string? DiscoverDefects(Simulation sim, Car car, CustomerMind cm)
    {
        string? found = null;
        foreach (var defect in car.Defects.Where(d => !d.Known))
        {
            if (!sim.Content.Defects.TryGet(defect.DefectId, out var def) || !sim.State.Random.Chance(def.FoundOnTestDrive))
            {
                continue;
            }

            defect.Known = true;
            cm.TargetMaxPay -= (long)(def.RepairCost * 1.5);
            found = def.Name;
            sim.Publish(new DefectFoundOnTestDrive(sim.Clock.Tick, car.Id, def.Name));
        }

        // A problem the store kept quiet about can show up too, and the customer knows it was hidden.
        if (!car.DiscloseProblems && found is null)
        {
            foreach (var defect in car.KnownDefects)
            {
                if (sim.Content.Defects.TryGet(defect.DefectId, out var def) && sim.State.Random.Chance(def.FoundOnTestDrive))
                {
                    cm.TargetMaxPay -= (long)(def.RepairCost * 1.5);
                    sim.ChangeReputation(Comebacks.SpottedReputation);
                    sim.Publish(new ConcealedProblemSpotted(sim.Clock.Tick, car.Id, def.Name));
                    return $"you didn't mention the {def.Name.ToLowerInvariant()}";
                }
            }
        }

        var observedSymptoms = SymptomEngine.ObserveOnTestDrive(sim.Content, car, sim.State.Random);
        CascadeEngine.RollTestDriveCascade(sim.Content, sim.State.Catalog, car, sim.State.Random);
        if (found is null && observedSymptoms.Count > 0)
        {
            var top = observedSymptoms.OrderByDescending(s => s.Severity).First();
            cm.TargetMaxPay -= top.Severity * 75L;
            found = top.Name;
            sim.Publish(new DefectFoundOnTestDrive(sim.Clock.Tick, car.Id, top.Name));
        }

        return found;
    }

    private static void EndTestDrive(Simulation sim, StaffMind mind, Person person, Person? customer)
    {
        if (sim.FindCar(mind.CarId) is { Status: CarStatus.OnTestDrive } car)
        {
            car.Status = CarStatus.OnStall;
        }

        if (!person.OnMap)
        {
            person.OnMap = true;
            if (sim.FindCar(mind.CarId) is { } c && sim.ViewingSpot(c, c.Position) is { } spot)
            {
                person.Position = spot.Center;
            }
        }

        if (customer is not null && !customer.OnMap)
        {
            customer.OnMap = true;
            customer.Position = person.Position + new WorldPos(0.6, 0);
        }
    }

    private static void Abort(Simulation sim, Person person, StaffMind mind, Person customer, CustomerMind cm, string reason, string? why = null)
    {
        if (sim.FindDeal(mind.DealId) is { } deal)
        {
            sim.CloseDeal(deal);
        }

        EndTestDrive(sim, mind, person, customer);
        customer.Think(reason, sim.Clock.Tick + ThoughtTicks, false);
        cm.SalespersonId = 0;
        CustomerSystem.Leave(sim, customer, cm, why ?? reason);
        StaffSystem.BackToPost(sim, person, mind);
    }

    /// <summary>Two standing spots by the sales office desk: one for the salesperson, one for the customer.</summary>
    private static (TileCoord Staff, TileCoord Customer)? OfficeSpots(Simulation sim, WorldPos from)
    {
        var rooms = sim.RoomsOn(0);
        var nav = sim.NavOn(0);
        foreach (var desk in sim.World.Ground.Objects.Where(o => o.DefId == "desk"
                     && rooms.RoomAt(new TileCoord(o.Footprint.X, o.Footprint.Y))?.TypeId == "sales_office"))
        {
            var spots = Around(desk.Footprint).Where(nav.IsWalkable).OrderBy(t => t.Center.DistanceSquaredTo(from)).Take(2).ToList();
            if (spots.Count == 2)
            {
                return (spots[0], spots[1]);
            }
        }

        return null;
    }

    private static bool WalkToTalk(Simulation sim, Person person, TileCoord customerTile)
    {
        var nav = sim.NavOn(0);
        var adjacent = Enum.GetValues<Direction>().Where(dir => nav.CanStep(customerTile, dir, NavMode.Walk))
            .Select(customerTile.Neighbor).OrderBy(tile => tile.Center.DistanceSquaredTo(person.Position));
        return adjacent.Append(customerTile).Any(tile => sim.WalkTo(person, tile));
    }

    internal static List<TileCoord> Around(TileRect r)
    {
        var around = new List<TileCoord>();
        for (int x = r.X - 1; x <= r.Right; x++)
        {
            around.Add(new TileCoord(x, r.Y - 1));
            around.Add(new TileCoord(x, r.Bottom));
        }

        for (int y = r.Y; y < r.Bottom; y++)
        {
            around.Add(new TileCoord(r.X - 1, y));
            around.Add(new TileCoord(r.Right, y));
        }

        return around;
    }
}
