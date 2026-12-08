using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim;

// Deals in progress: created when a salesperson starts negotiating, closed by them or by the player.
public sealed partial class Simulation
{
    private readonly Dictionary<int, Deal> _deals = [];
    private readonly Dictionary<int, Car> _tradeInCars = [];

    public const int DefaultTradeInOfferPercent = 95;
    public const int MinTradeInOfferPercent = 0;
    public const int MaxTradeInOfferPercent = 10_000;

    public IReadOnlyCollection<Deal> OpenDeals => _deals.Values.Where(d => d.Status == DealStatus.Open).ToList();

    public Deal? FindDeal(int id) => _deals.GetValueOrDefault(id);

    internal Deal OpenDeal(Person customer, CustomerMind mind, Person salesperson, StaffMember staff, Car car)
    {
        var rng = State.Random;
        double style = mind.Haggle switch
        {
            HaggleStyle.Easygoing => 1.02,
            HaggleStyle.Grinder => 0.97,
            _ => 1.0,
        };
        long walkaway = (long)(mind.TargetMaxPay * (0.97 + 0.06 * mind.Mood) * style);

        // Buyers who already own a car from the lot often bring it back as their trade-in.
        int tradeInCarId = 0;
        long allowance = 0;
        long acv = 0;
        long customerNumber = 0;
        long payoff = 0;
        var priorOwned = State.PeopleRegistry.GetValueOrDefault(mind.PersonProfileId)?
            .OwnershipHistory.LastOrDefault(r => r.DisposedDay is null && !string.IsNullOrEmpty(r.ModelId)
                && State.Catalog.FindModel(r.ModelId) is not null);
        if (rng.Chance(priorOwned is not null ? 0.60 : 0.35))
        {
            int year = Clock.CurrentDate.Year;
            var tradeIn = CarFactory.Create(Content, State.Catalog, rng, State.NewId(), year, preferredModelId: priorOwned?.ModelId);
            tradeIn.IsTradeIn = true;
            tradeIn.Condition = Math.Max(10, tradeIn.Condition - 10);
            double spotChance = Math.Clamp(0.3 + 0.5 * (staff.NegotiationSkill / 100.0) + 0.4 * staff.Modifier(Content, TraitModifiers.HagglePower), 0.1, 0.95);
            foreach (var defect in tradeIn.Defects)
            {
                defect.Known = rng.Chance(spotChance);
            }

            _tradeInCars[tradeIn.Id] = tradeIn;
            Unlock(Systems.Unlocks.TradeIns);
            tradeInCarId = tradeIn.Id;
            acv = Guide.AuctionWholesale(tradeIn);
            allowance = Math.Max(MarketGuide.SalvageFloor, MarketGuide.RoundTo(acv * State.Rules.TradeInOfferPercent / 100.0, 25));

            // Customers think their car is worth more than the store does; about one in four still owe on it.
            customerNumber = Math.Max(allowance, MarketGuide.RoundTo(acv * (1.0 + 0.2 * rng.NextDouble()), 25));
            if (rng.Chance(0.25))
            {
                payoff = MarketGuide.RoundTo(acv * (0.3 + 0.8 * rng.NextDouble()), 25);
            }
        }

        var rules = State.Rules;
        var plan = TradeInPlan.Decline;
        if (tradeInCarId != 0 && rules.AcceptTradeIns && _tradeInCars.TryGetValue(tradeInCarId, out var offered))
        {
            bool refused = offered.Condition < rules.TradeInMinCondition
                || rules.TradeInMaxMiles > 0 && offered.Mileage > rules.TradeInMaxMiles
                || rules.RefuseUpsideDownTradeIns && payoff > acv;
            plan = refused ? TradeInPlan.Decline : TradeInPlan.Keep;
        }

        double opening = mind.Haggle switch
        {
            HaggleStyle.Easygoing => 0.92,
            HaggleStyle.Grinder => 0.8,
            _ => 0.86,
        };
        var deal = new Deal
        {
            Id = State.NewId(),
            CustomerPersonId = customer.Id,
            SalespersonPersonId = salesperson.Id,
            CarId = car.Id,
            Walkaway = walkaway,
            MaxRounds = rng.Range(3, 5),
            Mood = mind.Mood,
            TradeInCarId = tradeInCarId,
            TradeInAcv = acv,
            TradeInAllowance = allowance,
            CustomerTradeNumber = customerNumber,
            TradeInPayoff = payoff,
            TradeInPlan = plan,
        };
        deal.CustomerOffer = Math.Min(car.StickerPrice, MarketGuide.RoundTo(deal.EffectiveWalkaway * opening, 25));
        _deals[deal.Id] = deal;
        Publish(new DealStarted(Clock.Tick, deal.Id, car.Id));
        return deal;
    }

    internal void CloseDeal(Deal deal)
    {
        _deals.Remove(deal.Id);
        if (deal.TradeInCarId != 0)
        {
            _tradeInCars.Remove(deal.TradeInCarId);
        }
    }

    /// <summary>
    /// The customer answers a counter-offer from the player: take it if it's within their limit, otherwise
    /// come up part of the way, getting less patient the harder they're pushed.
    /// </summary>
    internal void RespondToCounter(Deal deal, long counter)
    {
        var rng = State.Random;
        deal.LastCounter = counter;
        deal.Round++;
        if (counter <= deal.EffectiveWalkaway)
        {
            deal.Status = DealStatus.Agreed;
            deal.AgreedPrice = counter;
            deal.LastReply = "Deal!";
            return;
        }

        double overreach = (double)counter / Math.Max(1, deal.EffectiveWalkaway) - 1;
        deal.Mood = Math.Clamp(deal.Mood - 0.08 - overreach * 0.6, 0, 1);
        if (deal.Round >= deal.MaxRounds || deal.Mood < 0.15)
        {
            deal.Status = DealStatus.WalkedAway;
            deal.LastReply = deal.Mood < 0.15 ? "Forget it. I'm out of here." : "That's my limit. I'll look elsewhere.";
            return;
        }

        long raise = (long)((deal.EffectiveWalkaway - deal.CustomerOffer) * (0.35 + rng.NextDouble() * 0.25));
        deal.CustomerOffer = Math.Min(deal.EffectiveWalkaway, MarketGuide.RoundTo(deal.CustomerOffer + raise, 25));
        deal.LastReply = deal.Round == deal.MaxRounds - 1 ? $"Last offer: ${deal.CustomerOffer:N0}." : $"How about ${deal.CustomerOffer:N0}?";
    }

    /// <summary>Cash released by the deal after settling the sold car's loan and handling the trade.</summary>
    public long EstimateCashFromDeal(Car soldCar, Deal deal, long salePrice, TradeInPlan plan)
    {
        long cash = salePrice - soldCar.FloorplanOwed;
        if (plan == TradeInPlan.Decline || !_tradeInCars.TryGetValue(deal.TradeInCarId, out var trade))
        {
            return cash;
        }

        if (!State.Rules.Sandbox)
        {
            cash -= deal.TradeInAllowance;
        }

        return plan == TradeInPlan.Wholesale ? cash + Guide.Wholesale(trade) : cash;
    }

    /// <summary>
    /// Takes the customer's trade-in onto the books at the allowance (trade-ins are owned outright, not floored),
    /// then follows the deal's plan: keep it, keep it and queue recon, or wholesale it at once.
    /// </summary>
    internal void TakeTradeIn(Deal deal, Person? seller = null)
    {
        if (deal.TradeInCarId == 0 || !_tradeInCars.Remove(deal.TradeInCarId, out var car))
        {
            return;
        }

        car.PurchaseCost = deal.TradeInAllowance;
        car.AuctionBuyerFee = 0;
        car.BookValueAtPurchase = Guide.Retail(car);
        car.FloorplanOwed = 0;
        car.AcquiredDay = Today;
        SetSticker(car, MarketGuide.StickerFor(Guide.Retail(car), Content.Balance.Inventory.DefaultMarkup));
        car.Status = CarStatus.AwaitingStall;
        Systems.PeopleDirectory.PopulateInitialTitleHistory(this, car);
        Systems.PeopleDirectory.RecordTradeIn(this, seller, car, deal.TradeInAllowance);
        State.MutableCars.Add(car.Id, car);
        // The allowance covers the customer's loan first: the store pays the lender, the customer gets what's left
        // (or adds cash if they're upside down). Either way the store is out the allowance.
        string lien = deal.TradeInPayoff > 0 ? $" (incl. ${deal.TradeInPayoff:N0} lien payoff)" : string.Empty;
        Pay(LedgerCategory.CarPurchases, deal.TradeInAllowance, $"Trade-in: {Describe(car)}{lien}");
        Publish(new CarAcquired(Clock.Tick, car.Id, "trade-in"));
        if (deal.TradeInPlan != TradeInPlan.Wholesale)
        {
            HoldIfBelowStandard(car);
        }

        if (FreeStallFor(car) is { } stall)
        {
            ParkCar(car, stall);
        }
        else if (deal.TradeInPlan != TradeInPlan.Wholesale)
        {
            Publish(new CarNeedsStall(Clock.Tick, car.Id));
        }

        switch (deal.TradeInPlan)
        {
            case TradeInPlan.KeepAndRecon:
                QueueRecon(car.Id); // if the bay or tech is gone by now, it just stays on the lot
                break;
            case TradeInPlan.Wholesale:
                WholesaleNow(car);
                break;
        }
    }

    /// <summary>
    /// Sets the trade allowance. Coming in under the customer's number lowers what they'll pay for the car (and
    /// their current offer, if it's now over that); cutting it while the deal is going sours their mood.
    /// </summary>
    internal void SetTradeAllowance(Deal deal, long allowance)
    {
        long old = deal.TradeInAllowance;
        deal.TradeInAllowance = allowance;
        if (allowance < old && allowance < deal.CustomerTradeNumber)
        {
            long cut = Math.Min(old, deal.CustomerTradeNumber) - allowance;
            deal.Mood = Math.Clamp(deal.Mood - 0.6 * cut / Math.Max(1.0, deal.CustomerTradeNumber), 0, 1);
        }

        deal.LastReply = allowance >= deal.CustomerTradeNumber
            ? "Now that's a fair number for my car."
            : allowance < deal.CustomerTradeNumber * 0.8
                ? $"${allowance:N0}? My car's worth ${deal.CustomerTradeNumber:N0}, easy."
                : $"I was hoping for ${deal.CustomerTradeNumber:N0} on my car.";
        CapOfferToLimit(deal);
    }

    /// <summary>If the trade-in terms changed and their current offer is now more than they'd pay, they pull it back.</summary>
    internal static void CapOfferToLimit(Deal deal)
    {
        if (deal.CustomerOffer > deal.EffectiveWalkaway)
        {
            deal.CustomerOffer = deal.EffectiveWalkaway / 25 * 25; // round down so it stays inside their limit
        }
    }

    /// <summary>Sells a car to a wholesaler on the spot at the guide's wholesale price.</summary>
    internal void WholesaleNow(Car car)
    {
        ReleaseCarFromWork(car);
        long price = Guide.Wholesale(car);
        long profit = price - car.TotalInvested;
        string description = Describe(car);
        RemoveCar(car, price, LedgerCategory.Wholesale, $"Wholesaled {description}");
        Publish(new CarWholesaled(Clock.Tick, car.Id, description, price, profit));
    }
}
