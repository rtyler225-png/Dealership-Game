using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim;

// Walk-in private sellers: locals selling their own car outright for cash. Live only (not saved), mirroring Deals.
public sealed partial class Simulation
{
    private readonly Dictionary<int, PrivatePurchaseOffer> _privateOffers = [];
    private readonly Dictionary<int, Car> _privateSellerCars = [];

    public IReadOnlyCollection<PrivatePurchaseOffer> OpenPrivateOffers =>
        _privateOffers.Values.Where(o => o.Status == PrivateOfferStatus.Open).ToList();

    public PrivatePurchaseOffer? FindPrivateOffer(int id) => _privateOffers.GetValueOrDefault(id);

    internal bool HasPrivateOffers => _privateOffers.Count != 0;

    public int PrivateSellersOnLot => _people.Values.Count(p => p.Kind == PersonKind.PrivateSeller);

    internal void RegisterPrivateOffer(PrivatePurchaseOffer offer, Car car)
    {
        _privateOffers[offer.Id] = offer;
        _privateSellerCars[car.Id] = car;
    }

    internal void RemovePrivateOffer(int offerId)
    {
        if (_privateOffers.Remove(offerId, out var offer))
        {
            _privateSellerCars.Remove(offer.CarId);
        }
    }

    /// <summary>Best available person to inspect a walk-in seller's car right now.</summary>
    public (string Label, double SpotChance) BestAppraiser()
    {
        var tech = StaffOnShift("recon_tech")
            .OrderByDescending(s => s.DiagnosticsSkill)
            .FirstOrDefault();
        if (tech is not null)
        {
            double chance = Math.Clamp(0.55 + 0.38 * (tech.DiagnosticsSkill / 100.0) + tech.Modifier(Content, TraitModifiers.DiagnosticAccuracy), 0.45, 0.95);
            return ($"{tech.Name} (Mechanic · Diagnostics {tech.DiagnosticsSkill})", chance);
        }

        var sales = StaffOnShift("salesperson")
            .OrderByDescending(s => s.NegotiationSkill)
            .FirstOrDefault();
        if (sales is not null)
        {
            double chance = Math.Clamp(0.40 + 0.35 * (sales.NegotiationSkill / 100.0) + sales.Modifier(Content, TraitModifiers.HagglePower), 0.35, 0.85);
            return ($"{sales.Name} (Sales · Negotiation {sales.NegotiationSkill})", chance);
        }

        return ("Owner walk-around", 0.45);
    }

    internal CommandResult AppraisePrivateOffer(int offerId)
    {
        if (FindPrivateOffer(offerId) is not { Status: PrivateOfferStatus.Open } offer)
        {
            return CommandResult.Fail("That seller is no longer waiting.");
        }

        if (offer.Appraised)
        {
            return CommandResult.Fail("This car has already been appraised.");
        }

        if (!_privateSellerCars.TryGetValue(offer.CarId, out var car))
        {
            return CommandResult.Fail("That car is no longer here.");
        }

        var (label, spotChance) = BestAppraiser();
        int defectsFound = 0;
        foreach (var defect in car.Defects.Where(d => !d.Known))
        {
            if (State.Random.Chance(spotChance))
            {
                defect.Known = true;
                defectsFound++;
            }
        }

        var symptoms = SymptomEngine.ObserveOnAuctionPreview(Content, car, State.Random, inspectorSkill: spotChance);
        offer.Appraised = true;
        offer.AppraiserSummary = label;
        offer.DefectsSpottedOnAppraisal = defectsFound;
        offer.SymptomsSpottedOnAppraisal = symptoms.Count;
        if (offer.Archetype == PrivateSellerArchetype.DumpingProblem && (defectsFound > 0 || symptoms.Count > 0))
        {
            offer.LastReply = "Look, it's a used car — make me a fair offer.";
        }
        else if (defectsFound == 0 && symptoms.Count == 0)
        {
            offer.LastReply = "See? Clean little car. Let's make a deal.";
        }

        Publish(new PrivateOfferAppraised(Clock.Tick, offer.Id, car.Id, label, defectsFound, symptoms.Count));
        return CommandResult.Ok;
    }

    internal CommandResult SetPrivateOfferPlan(int offerId, TradeInPlan plan)
    {
        if (FindPrivateOffer(offerId) is not { Status: PrivateOfferStatus.Open } offer)
        {
            return CommandResult.Fail("That seller is no longer waiting.");
        }

        if (plan == TradeInPlan.Decline)
        {
            return CommandResult.Fail("Use Decline to send the seller away.");
        }

        if (plan == TradeInPlan.KeepAndRecon && !CanRecon)
        {
            return CommandResult.Fail("Fixing it up needs a repair shop (a room with a lift and a toolbox) and a mechanic.");
        }

        offer.AcquisitionPlan = plan;
        return CommandResult.Ok;
    }

    internal CommandResult OfferPrivatePurchase(int offerId, long price)
    {
        if (FindPrivateOffer(offerId) is not { Status: PrivateOfferStatus.Open } offer)
        {
            return CommandResult.Fail("That seller is no longer waiting.");
        }

        if (!_privateSellerCars.TryGetValue(offer.CarId, out var car))
        {
            return CommandResult.Fail("That car is no longer here.");
        }

        if (price < 25 || price > 1_000_000_000)
        {
            return CommandResult.Fail("Offers must be between $25 and $1,000,000,000.");
        }

        if (GameOverBlock() is { } gameOver)
        {
            return gameOver;
        }

        if (State.Rules.Bankrupt)
        {
            return CommandResult.Fail("The bank has stopped lending and buying is frozen.");
        }

        if (!CanAfford(price))
        {
            return CommandResult.Fail($"You need ${price:N0} cash to buy this car outright.");
        }

        if (offer.AcquisitionPlan != TradeInPlan.Wholesale && ParkingRoom == 0)
        {
            return CommandResult.Fail(NoParkingRoom);
        }

        offer.Round++;
        offer.LastOffer = price;

        if (price >= offer.MinAccept)
        {
            CompletePrivatePurchase(offer, car, price);
            return CommandResult.Ok;
        }

        double shortfall = (offer.MinAccept - price) / (double)Math.Max(1, offer.MinAccept);
        offer.Mood = Math.Clamp(offer.Mood - 0.12 - shortfall * 0.85, 0, 1);

        if (offer.Round >= offer.MaxRounds || offer.Mood < 0.15)
        {
            offer.Status = PrivateOfferStatus.WalkedAway;
            offer.LastReply = !string.IsNullOrEmpty(offer.RivalDealerName)
                ? $"Forget it — I'll sell it to {offer.RivalDealerName}."
                : "No thanks, I'll try somewhere else.";
            SendPrivateSellerLeaving(offer, "Waste of time.", sold: false, reason: "Rejected low offer");
            _privateSellerCars.Remove(offer.CarId);
            return CommandResult.Ok;
        }

        long drop = (long)Math.Round((offer.AskingPrice - offer.MinAccept) * (0.35 + State.Random.NextDouble() * 0.20));
        offer.AskingPrice = Math.Max(offer.MinAccept, MarketGuide.RoundTo(offer.AskingPrice - drop, 25));
        offer.LastReply = offer.Round == offer.MaxRounds - 1
            ? $"Bottom dollar: ${offer.AskingPrice:N0}."
            : $"I can come down to ${offer.AskingPrice:N0}.";
        return CommandResult.Ok;
    }

    internal CommandResult DeclinePrivateOffer(int offerId)
    {
        if (FindPrivateOffer(offerId) is not { Status: PrivateOfferStatus.Open } offer)
        {
            return CommandResult.Fail("That seller is no longer waiting.");
        }

        offer.Status = PrivateOfferStatus.Declined;
        offer.LastReply = "No problem, thanks for looking.";
        SendPrivateSellerLeaving(offer, "Okay, thanks anyway.", sold: false, reason: "Declined by store");
        _privateSellerCars.Remove(offer.CarId);
        return CommandResult.Ok;
    }

    private void CompletePrivatePurchase(PrivatePurchaseOffer offer, Car car, long price)
    {
        _privateSellerCars.Remove(car.Id);
        car.PurchaseCost = price;
        car.AuctionBuyerFee = 0;
        car.BookValueAtPurchase = Guide.Retail(car);
        car.FloorplanOwed = 0;
        car.AcquiredDay = Today;
        SetSticker(car, MarketGuide.StickerFor(Guide.Retail(car), EffectiveDefaultMarkup));
        car.Status = CarStatus.AwaitingStall;

        PeopleDirectory.PopulateInitialTitleHistory(this, car);
        PeopleDirectory.RecordPrivatePurchase(this, offer, car, price);
        State.MutableCars.Add(car.Id, car);

        string description = Describe(car);
        Pay(LedgerCategory.CarPurchases, price, $"Private buy from {offer.SellerName}: {description}");
        Publish(new CarAcquired(Clock.Tick, car.Id, "private seller"));
        CompleteGoal(Goals.BuyThree);
        Publish(new PrivateSellerBought(Clock.Tick, offer.Id, car.Id, description, offer.SellerName, price, offer.AcquisitionPlan));

        if (offer.AcquisitionPlan != TradeInPlan.Wholesale)
        {
            HoldIfBelowStandard(car);
            if (FreeStallFor(car) is { } stall)
            {
                ParkCar(car, stall);
            }
            else
            {
                Publish(new CarNeedsStall(Clock.Tick, car.Id));
            }

            if (offer.AcquisitionPlan == TradeInPlan.KeepAndRecon)
            {
                QueueRecon(car.Id);
            }
        }
        else
        {
            WholesaleNow(car);
        }

        offer.Status = PrivateOfferStatus.Accepted;
        offer.AgreedPrice = price;
        offer.LastReply = "Deal! Here are the keys and the title.";
        SendPrivateSellerLeaving(offer, "Sold my car!", sold: true, reason: "Sold car to store");
    }

    internal void SendPrivateSellerLeaving(PrivatePurchaseOffer offer, string thought, bool sold, string reason)
    {
        if (FindPerson(offer.SellerPersonId) is not { PrivateSeller: { } mind } person)
        {
            return;
        }

        mind.Sold = sold;
        mind.LeaveReason = reason;
        mind.State = PrivateSellerState.Leaving;
        person.Think(thought, Clock.Tick + SimTime.TicksPerMinute * 15, sold ? true : false);
        if (!WalkTo(person, mind.Entrance))
        {
            person.StopMoving();
        }
    }
}
