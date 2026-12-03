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

        // About a third of buyers bring a trade. The salesperson's skill decides how much of what's wrong with it they spot.
        int tradeInCarId = 0;
        long allowance = 0;
        if (rng.Chance(0.35))
        {
            int year = Clock.CurrentDate.Year;
            var tradeIn = CarFactory.Create(Content, State.Catalog, rng, State.NewId(), year);
            tradeIn.Condition = Math.Max(10, tradeIn.Condition - 10);
            foreach (var defect in tradeIn.Defects)
            {
                defect.Known = rng.Chance(0.3 + 0.5 * staff.Skill);
            }

            _tradeInCars[tradeIn.Id] = tradeIn;
            tradeInCarId = tradeIn.Id;
            allowance = Math.Max(MarketGuide.SalvageFloor, MarketGuide.RoundTo(Guide.AuctionWholesale(tradeIn) * 0.90, 25));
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
            CustomerOffer = Math.Min(car.StickerPrice, MarketGuide.RoundTo(walkaway * opening, 25)),
            Mood = mind.Mood,
            TradeInCarId = tradeInCarId,
            TradeInAllowance = allowance,
            TradeInPlan = tradeInCarId != 0 && State.Rules.AcceptTradeIns ? TradeInPlan.Keep : TradeInPlan.Decline,
        };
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
        if (counter <= deal.Walkaway)
        {
            deal.Status = DealStatus.Agreed;
            deal.AgreedPrice = counter;
            deal.LastReply = "Deal!";
            return;
        }

        double overreach = (double)counter / Math.Max(1, deal.Walkaway) - 1;
        deal.Mood = Math.Clamp(deal.Mood - 0.08 - overreach * 0.6, 0, 1);
        if (deal.Round >= deal.MaxRounds || deal.Mood < 0.15)
        {
            deal.Status = DealStatus.WalkedAway;
            deal.LastReply = deal.Mood < 0.15 ? "Forget it. I'm out of here." : "That's my limit. I'll look elsewhere.";
            return;
        }

        long raise = (long)((deal.Walkaway - deal.CustomerOffer) * (0.35 + rng.NextDouble() * 0.25));
        deal.CustomerOffer = Math.Min(deal.Walkaway, MarketGuide.RoundTo(deal.CustomerOffer + raise, 25));
        deal.LastReply = deal.Round == deal.MaxRounds - 1 ? $"Last offer: ${deal.CustomerOffer:N0}." : $"How about ${deal.CustomerOffer:N0}?";
    }

    /// <summary>
    /// Takes the customer's trade-in onto the books at the allowance (trade-ins are owned outright, not floored),
    /// then follows the deal's plan: keep it, keep it and queue recon, or wholesale it at once.
    /// </summary>
    internal void TakeTradeIn(Deal deal)
    {
        if (deal.TradeInCarId == 0 || !_tradeInCars.Remove(deal.TradeInCarId, out var car))
        {
            return;
        }

        car.PurchaseCost = deal.TradeInAllowance;
        car.BookValueAtPurchase = Guide.Retail(car);
        car.FloorplanOwed = 0;
        car.AcquiredDay = Today;
        car.StickerPrice = MarketGuide.StickerFor(Guide.Retail(car), Content.Balance.Inventory.DefaultMarkup);
        car.Status = CarStatus.AwaitingStall;
        State.MutableCars.Add(car.Id, car);
        Pay(LedgerCategory.CarPurchases, deal.TradeInAllowance, $"Trade-in: {Describe(car)}");
        Publish(new CarAcquired(Clock.Tick, car.Id, "trade-in"));
        if (BestFreeStall() is { } stall)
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
