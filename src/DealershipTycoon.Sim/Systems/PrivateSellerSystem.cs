using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Periodically spawns locals who walk onto the lot wanting cash for their personal car.
/// Runs separately from retail <see cref="CustomerSystem"/> so buyer arrivals and counts stay clean.
/// </summary>
internal sealed class PrivateSellerSystem : ISimSystem
{
    private const int CheckIntervalTicks = SimTime.TicksPerMinute * 5;
    private const int MaxOnLot = 2;

    public void Tick(Simulation sim)
    {
        TrySpawn(sim);
        foreach (var person in sim.People.Values.Where(p => p.PrivateSeller is not null).OrderBy(p => p.Id).ToList())
        {
            Update(sim, person, person.PrivateSeller!);
        }
    }

    private static void TrySpawn(Simulation sim)
    {
        if (sim.Clock.Tick % CheckIntervalTicks != 0)
        {
            return;
        }

        if (!sim.IsStoreOpen || sim.State.Rules.Bankrupt || Comebacks.Suspended(sim) || sim.PrivateSellersOnLot >= MaxOnLot)
        {
            return;
        }

        int minsLeft = sim.State.StoreHours.CloseMinute - sim.Clock.MinuteOfDay;
        if (minsLeft < 45)
        {
            return;
        }

        bool hasSign = sim.World.Ground.Objects.Any(o => o.DefId == "lot_sign");
        double signMult = hasSign ? 1.25 : 1.0;
        double repMult = 0.7 + sim.State.Reputation * 0.6;
        double cityTraffic = CitySystem.TrafficArrivalMultiplier(sim);
        double perHour = Math.Clamp(0.16 * signMult * repMult * cityTraffic, 0.06, 0.35);
        double perCheck = perHour / 12.0;

        if (sim.State.Random.Chance(perCheck))
        {
            Spawn(sim);
        }
    }

    internal static Person? Spawn(Simulation sim, PrivateSellerArchetype? archetypeOverride = null)
    {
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

        var waitSpot = WaitSpot(sim, door);
        var seed = PeopleDirectory.CreateCustomerSeed(sim, (long)Math.Round(sim.TypicalBuyerBudget), 700, loanBuyer: false);
        var archetype = archetypeOverride ?? (rng.NextDouble() switch
        {
            < 0.50 => PrivateSellerArchetype.FairLocal,
            < 0.75 => PrivateSellerArchetype.NeedsCash,
            _ => PrivateSellerArchetype.DumpingProblem,
        });

        var car = CarFactory.Create(sim.Content, sim.State.Catalog, rng, sim.State.NewId(), sim.Clock.CurrentDate.Year);
        if (archetype == PrivateSellerArchetype.DumpingProblem)
        {
            PartId[] hiddenTroubles =
            [
                PartId.BlockPistonsRings, PartId.TransmissionCore, PartId.Brakes,
                PartId.Radiator, PartId.Alternator, PartId.StarterMotor,
            ];
            int count = rng.Range(2, 4);
            var pool = hiddenTroubles.ToList();
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int idx = rng.NextInt(pool.Count);
                var pid = pool[idx];
                pool.RemoveAt(idx);
                var part = car.Part(pid);
                part.ExactHealth = Math.Min(part.ExactHealth, rng.Range(15, 37));
                part.FaultState = PartState.FaultForHealth(part.Health);
                part.Knowledge = PartKnowledge.Unknown;
            }

            car.RecalculateCondition(sim.Content);
            var existing = car.Defects.Select(d => d.DefectId).ToHashSet(StringComparer.Ordinal);
            var candidates = sim.Content.Defects.Select(d => d.Id).Where(id => !existing.Contains(id)).ToList();
            int addDefects = rng.Range(1, 3);
            for (int i = 0; i < addDefects && candidates.Count > 0; i++)
            {
                int pick = rng.NextInt(candidates.Count);
                car.MutableDefects.Add(new CarDefect(candidates[pick], known: false));
                candidates.RemoveAt(pick);
            }
        }
        else
        {
            foreach (var defect in car.Defects)
            {
                defect.Known = rng.Chance(0.20);
            }
        }

        SymptomEngine.ObserveOnAuctionPreview(sim.Content, car, rng, inspectorSkill: 0.18);

        long wholesale = sim.Guide.AuctionWholesale(car);
        long retail = sim.Guide.Retail(car);
        long asking;
        long minAccept;
        switch (archetype)
        {
            case PrivateSellerArchetype.NeedsCash:
                asking = Math.Max(200, MarketGuide.RoundTo(retail * (0.76 + 0.12 * rng.NextDouble()), 25));
                minAccept = Math.Clamp(MarketGuide.RoundTo(wholesale * (0.74 + 0.14 * rng.NextDouble()), 25), 150, asking);
                break;
            case PrivateSellerArchetype.DumpingProblem:
                asking = Math.Max(250, MarketGuide.RoundTo(retail * (0.92 + 0.18 * rng.NextDouble()), 25));
                minAccept = Math.Clamp(MarketGuide.RoundTo(wholesale * (0.86 + 0.16 * rng.NextDouble()), 25), 150, asking);
                break;
            default:
                asking = Math.Max(250, MarketGuide.RoundTo(retail * (0.90 + 0.14 * rng.NextDouble()), 25));
                minAccept = Math.Clamp(MarketGuide.RoundTo(wholesale * (0.94 + 0.14 * rng.NextDouble()), 25), 150, asking);
                break;
        }

        string rivalName = string.Empty;
        long rivalOffer = 0;
        if (sim.State.RivalDealers.Count > 0 && rng.Chance(0.60))
        {
            var rival = sim.State.RivalDealers[rng.NextInt(sim.State.RivalDealers.Count)];
            rivalName = rival.Name;
            rivalOffer = Math.Min(minAccept, Math.Max(100, MarketGuide.RoundTo(minAccept * (0.88 + 0.10 * rng.NextDouble()), 25)));
        }

        int offerId = sim.State.NewId();
        var person = sim.AddPerson(PersonKind.PrivateSeller, door.Center);
        string introReply = rivalOffer > 0
            ? $"Looking to sell today for ${asking:N0}. {rivalName} offered me ${rivalOffer:N0}."
            : archetype == PrivateSellerArchetype.NeedsCash
                ? $"Need cash quick — asking ${asking:N0}."
                : $"Want to buy my car? Asking ${asking:N0}.";

        var offer = new PrivatePurchaseOffer
        {
            Id = offerId,
            SellerPersonId = person.Id,
            CarId = car.Id,
            PersonProfileId = seed.ProfileId,
            CityCitizenId = seed.CityCitizenId,
            SellerName = seed.Name,
            Hometown = seed.Hometown,
            Occupation = seed.Occupation,
            BirthYear = seed.BirthYear,
            Archetype = archetype,
            AskingPrice = asking,
            MinAccept = minAccept,
            MaxRounds = rng.Range(3, 5),
            RivalDealerName = rivalName,
            RivalOffer = rivalOffer,
            LastReply = introReply,
        };
        var mind = new PrivateSellerMind
        {
            OfferId = offerId,
            CarId = car.Id,
            PersonProfileId = seed.ProfileId,
            CityCitizenId = seed.CityCitizenId,
            Name = seed.Name,
            Hometown = seed.Hometown,
            Occupation = seed.Occupation,
            BirthYear = seed.BirthYear,
            Entrance = door,
            PatienceMinutes = rng.Range(45, 76),
        };
        person.PrivateSeller = mind;
        sim.RegisterPrivateOffer(offer, car);
        if (!sim.WalkTo(person, waitSpot))
        {
            mind.State = PrivateSellerState.Waiting;
            mind.WaitStarted = sim.Clock.Tick;
        }
        person.Think("Looking to sell my car!", sim.Clock.Tick + SimTime.TicksPerMinute * 20, true);
        sim.Publish(new PrivateSellerArrived(sim.Clock.Tick, offerId, person.Id, car.Id, seed.Name, asking));
        return person;
    }

    private static TileCoord WaitSpot(Simulation sim, TileCoord fallback)
    {
        var nav = sim.NavOn(0);
        var rooms = sim.RoomsOn(0);
        var indoor = rooms.RoomsOfType("showroom").SelectMany(r => r.Tiles).Where(nav.IsWalkable).ToList();
        if (indoor.Count > 0)
        {
            return indoor[sim.State.Random.NextInt(indoor.Count)];
        }

        var lot = sim.World.LotBounds;
        var center = new TileCoord(lot.X + lot.Width / 2, lot.Y + lot.Height / 2);
        return nav.IsWalkable(center) ? center : fallback;
    }

    private static void Update(Simulation sim, Person person, PrivateSellerMind mind)
    {
        long now = sim.Clock.Tick;
        double walk = sim.Content.Balance.Customers.WalkMetersPerTick;
        var offer = sim.FindPrivateOffer(mind.OfferId);

        if (!sim.IsStoreOpen && mind.State != PrivateSellerState.Leaving)
        {
            if (offer is { Status: PrivateOfferStatus.Open })
            {
                offer.Status = PrivateOfferStatus.WalkedAway;
                offer.LastReply = "Looks like you're closing. Maybe another time.";
            }

            mind.State = PrivateSellerState.Leaving;
            mind.LeaveReason = "They're closing";
            person.Think("They're closing", now + SimTime.TicksPerMinute * 10, false);
            if (!sim.WalkTo(person, mind.Entrance))
            {
                person.StopMoving();
            }
        }

        switch (mind.State)
        {
            case PrivateSellerState.Arriving:
                if (person.Advance(walk))
                {
                    mind.State = PrivateSellerState.Waiting;
                    mind.WaitStarted = now;
                }

                break;

            case PrivateSellerState.Waiting:
                if (offer is null || offer.Status != PrivateOfferStatus.Open)
                {
                    mind.State = PrivateSellerState.Leaving;
                    if (!sim.WalkTo(person, mind.Entrance))
                    {
                        person.StopMoving();
                    }

                    break;
                }

                double waited = (now - mind.WaitStarted) / (double)SimTime.TicksPerMinute;
                if (waited >= mind.PatienceMinutes)
                {
                    offer.Status = PrivateOfferStatus.WalkedAway;
                    offer.LastReply = "Waited too long — I'm heading out.";
                    mind.State = PrivateSellerState.Leaving;
                    mind.LeaveReason = "Waited too long";
                    person.Think("Waited too long", now + SimTime.TicksPerMinute * 10, false);
                    if (!sim.WalkTo(person, mind.Entrance))
                    {
                        person.StopMoving();
                    }
                }

                break;

            case PrivateSellerState.Leaving:
                if (person.Advance(walk))
                {
                    if (!mind.LeftPublished)
                    {
                        mind.LeftPublished = true;
                        sim.Publish(new PrivateSellerLeft(now, mind.OfferId, person.Id, mind.Sold,
                            string.IsNullOrEmpty(mind.LeaveReason) ? (mind.Sold ? "Sold" : "Left") : mind.LeaveReason));
                    }

                    sim.RemovePrivateOffer(mind.OfferId);
                    sim.RemovePerson(person);
                }

                break;
        }
    }
}
