using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// A salesperson's deal: walk over to a waiting customer, talk, take the car out on a test drive (where hidden
/// problems can show up), negotiate, then sign in the sales office (or at the car if there isn't one).
/// </summary>
internal static class SalesWork
{
    private const int ThoughtTicks = SimTime.TicksPerMinute * 15;

    public static bool TryStart(Simulation sim, StaffMember staff, Person person, StaffMind mind)
    {
        var customer = sim.People.Values
            .Where(p => p.Customer is { State: CustomerState.WaitingForHelp, SalespersonId: 0 })
            .OrderBy(p => p.Customer!.WaitStarted)
            .ThenBy(p => p.Id)
            .FirstOrDefault();
        if (customer is null)
        {
            return false;
        }

        var cm = customer.Customer!;
        cm.SalespersonId = person.Id;
        cm.State = CustomerState.WithSalesperson;
        mind.CustomerId = customer.Id;
        mind.CarId = cm.TargetCarId;
        mind.Task = StaffTask.GoingToCustomer;

        var near = sim.NavOn(0).NearestOpen(Neighbors(TileCoord.FromWorld(customer.Position)), person.Position, NavMode.Walk);
        if (near is not { } spot || !sim.WalkTo(person, spot))
        {
            person.StopMoving();
        }

        return true;
    }

    public static void Update(Simulation sim, StaffMember staff, Person person, StaffMind mind, double walk, double speed)
    {
        long now = sim.Clock.Tick;
        var customer = sim.FindPerson(mind.CustomerId);
        if (customer?.Customer is not { } cm)
        {
            EndTestDrive(sim, mind, person, null);
            StaffSystem.BackToPost(sim, person, mind);
            return;
        }

        if (sim.FindCar(mind.CarId) is not { } car)
        {
            Abort(sim, person, mind, customer, cm, "Someone else bought it");
            return;
        }

        switch (mind.Task)
        {
            case StaffTask.GoingToCustomer:
                if (person.Advance(walk))
                {
                    mind.Task = StaffTask.Talking;
                    mind.TaskUntil = now + (long)(SimTime.TicksPerMinute * 5 / speed);
                    person.Think("Great choice!", now + ThoughtTicks, true);
                }

                break;

            case StaffTask.Talking:
                if (now >= mind.TaskUntil)
                {
                    if (car.Status != CarStatus.OnStall)
                    {
                        Abort(sim, person, mind, customer, cm, "The car isn't available");
                        return;
                    }

                    if (car.BatteryFlat)
                    {
                        if (sim.Content.Symptoms.TryGet("hard_cold_start", out var deadBattery))
                        {
                            SymptomEngine.RecordObservation(car, deadBattery);
                        }

                        sim.ChangeReputation(-0.005);
                        Abort(sim, person, mind, customer, cm, "Battery's dead—it won't even start");
                        return;
                    }

                    car.DaysSinceStarted = 0;
                    mind.Task = StaffTask.TestDrive;
                    mind.TaskUntil = now + (long)(SimTime.TicksPerMinute * sim.Content.Balance.Staff.TestDriveMinutes);
                    car.Status = CarStatus.OnTestDrive;
                    person.OnMap = false;
                    customer.OnMap = false;
                    person.StopMoving();
                    customer.StopMoving();
                }

                break;

            case StaffTask.TestDrive:
                if (now >= mind.TaskUntil)
                {
                    EndTestDrive(sim, mind, person, customer);
                    string? found = DiscoverDefects(sim, car, cm);
                    customer.Think(found is null ? "What's your best price?" : $"Hmm... {found.ToLowerInvariant()}?", now + ThoughtTicks, found is null ? null : false);
                    mind.Task = StaffTask.Negotiating;
                    mind.TaskUntil = now + (long)(SimTime.TicksPerMinute * 6 / speed);
                    mind.DealId = sim.OpenDeal(customer, cm, person, staff, car).Id;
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

                    if (openDeal is { HasTradeIn: true, TradeInAccepted: false } && sim.State.Random.Chance(0.25))
                    {
                        (agreed, price, reason) = (false, 0, "They wouldn't take my trade");
                    }
                    else
                    {
                        if (openDeal is { TradeInAccepted: true } && openDeal.TradeInAllowance < openDeal.CustomerTradeNumber)
                        {
                            // Salespeople bump the trade toward the customer's number; better ones get closer.
                            long gap = openDeal.CustomerTradeNumber - openDeal.TradeInAllowance;
                            long bumped = openDeal.TradeInAllowance + (long)(gap * (0.4 + 0.4 * staff.Skill));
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

                    staff.CarsSold++;
                    staff.GrossProfit += mind.AgreedPrice - car.TotalInvested;
                    if (staff.Traits.Contains("honest"))
                    {
                        sim.ChangeReputation(0.01);
                    }

                    var signedDeal = sim.FindDeal(mind.DealId);
                    sim.CompleteSale(customer, car, mind.AgreedPrice, staff.Id);
                    if (signedDeal is { TradeInAccepted: true })
                    {
                        sim.TakeTradeIn(signedDeal);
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

    /// <summary>
    /// The salesperson's pitch against the customer's limit. Skill and the Closer trait stretch what the customer
    /// will pay; the store never goes below the max discount or below what the car cost.
    /// </summary>
    internal static (bool Deal, long Price, string Reason) Negotiate(Simulation sim, StaffMember staff, CustomerMind cm, Car car, long tradePenalty = 0)
    {
        var content = sim.Content;
        var rng = sim.State.Random;
        double closeMod = staff.Modifier(content, TraitModifiers.CloseChance);
        double persuasion = 0.02 + 0.06 * staff.Skill + 0.3 * closeMod;
        double style = cm.Haggle switch
        {
            HaggleStyle.Easygoing => 1.02,
            HaggleStyle.Grinder => 0.97,
            _ => 1.0,
        };
        double effectiveMax = cm.TargetMaxPay * (1 + persuasion) * (0.97 + 0.06 * cm.Mood) * style * (0.95 + 0.05 * staff.NeedFactor);
        effectiveMax -= tradePenalty; // a lowball trade allowance or a loan bigger than it comes out of what they'll pay

        long floor = (long)Math.Max(car.TotalInvested + 100, car.StickerPrice * (1 - content.Balance.Staff.MaxDiscount));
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
            price = floor + (long)((effectiveMax - floor) * (0.4 + 0.4 * staff.Skill));
        }

        price = Math.Min(car.StickerPrice, Math.Max(floor, price / 25 * 25));

        bool hasOffice = sim.RoomsOn(0).RoomsOfType("sales_office").Any();
        double closeChance = 0.8 + 0.15 * staff.Skill + closeMod + (hasOffice ? 0 : -0.1) - (1 - staff.NeedFactor) * 0.5;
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

    private static void Abort(Simulation sim, Person person, StaffMind mind, Person customer, CustomerMind cm, string reason)
    {
        if (sim.FindDeal(mind.DealId) is { } deal)
        {
            sim.CloseDeal(deal);
        }

        EndTestDrive(sim, mind, person, customer);
        customer.Think(reason, sim.Clock.Tick + ThoughtTicks, false);
        cm.SalespersonId = 0;
        CustomerSystem.Leave(sim, customer, cm, reason);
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

    private static IEnumerable<TileCoord> Neighbors(TileCoord t)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx != 0 || dy != 0)
                {
                    yield return t.Offset(dx, dy);
                }
            }
        }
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
