using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Commands;

/// <summary>The player steps into a deal; the salesperson waits while the player negotiates.</summary>
public sealed record TakeOverDealCommand(int DealId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindDeal(DealId) is not { Status: DealStatus.Open } deal)
        {
            return CommandResult.Fail("That deal is already over.");
        }

        deal.PlayerControlled = true;
        deal.LastReply ??= $"I was thinking ${deal.CustomerOffer:N0}.";
        return CommandResult.Ok;
    }
}

/// <summary>Counters the customer's offer with a price.</summary>
public sealed record CounterOfferCommand(int DealId, long Price) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindDeal(DealId) is not { Status: DealStatus.Open, PlayerControlled: true } deal)
        {
            return CommandResult.Fail("You're not negotiating that deal.");
        }

        if (Price < 1 || Price > 1_000_000_000)
        {
            return CommandResult.Fail("That's not a price.");
        }

        if (Price <= deal.CustomerOffer)
        {
            // Countering at or below their offer is just accepting it.
            deal.Status = DealStatus.Agreed;
            deal.AgreedPrice = deal.CustomerOffer;
            deal.LastReply = "Deal!";
            return CommandResult.Ok;
        }

        sim.RespondToCounter(deal, Price);
        return CommandResult.Ok;
    }
}

/// <summary>Takes the customer's current offer.</summary>
public sealed record AcceptOfferCommand(int DealId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindDeal(DealId) is not { Status: DealStatus.Open } deal)
        {
            return CommandResult.Fail("That deal is already over.");
        }

        deal.Status = DealStatus.Agreed;
        deal.AgreedPrice = deal.CustomerOffer;
        deal.LastReply = "Deal!";
        return CommandResult.Ok;
    }
}

/// <summary>Ends the negotiation without a sale.</summary>
public sealed record WalkAwayCommand(int DealId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindDeal(DealId) is not { Status: DealStatus.Open } deal)
        {
            return CommandResult.Fail("That deal is already over.");
        }

        deal.Status = DealStatus.WalkedAway;
        deal.LastReply = "Your loss.";
        return CommandResult.Ok;
    }
}

/// <summary>Chooses what to do with the customer's trade-in on this deal: decline, keep, keep and recon, or wholesale.</summary>
public sealed record SetTradeInCommand(int DealId, TradeInPlan Plan) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindDeal(DealId) is not { Status: DealStatus.Open } deal || !deal.HasTradeIn)
        {
            return CommandResult.Fail("There's no trade-in on that deal.");
        }

        if (Plan == TradeInPlan.KeepAndRecon && !sim.CanRecon)
        {
            return CommandResult.Fail("Fixing it up needs a repair shop (a room with a lift and a toolbox) and a mechanic.");
        }

        deal.TradeInPlan = Plan;
        Simulation.CapOfferToLimit(deal);
        return CommandResult.Ok;
    }
}

/// <summary>Sets what the store gives the customer for their trade-in on a deal the player is running.</summary>
public sealed record SetTradeAllowanceCommand(int DealId, long Allowance) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindDeal(DealId) is not { Status: DealStatus.Open, PlayerControlled: true } deal || !deal.HasTradeIn)
        {
            return CommandResult.Fail("You're not negotiating a trade-in on that deal.");
        }

        if (Allowance < 0 || Allowance > 1_000_000_000)
        {
            return CommandResult.Fail("The allowance must be between $0 and $1,000,000,000.");
        }

        sim.SetTradeAllowance(deal, Allowance);
        return CommandResult.Ok;
    }
}

/// <summary>
/// Upgrades a used car in an open negotiation from As Is to the store's 30-day warranty,
/// lifting the buyer's willingness to pay and sweetening their mood + current offer.
/// </summary>
public sealed record OfferWarrantyInDealCommand(int DealId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindDeal(DealId) is not { Status: DealStatus.Open, PlayerControlled: true } deal)
        {
            return CommandResult.Fail("You're not negotiating that deal.");
        }

        if (deal.WarrantyOfferedInDeal)
        {
            return CommandResult.Fail("You already offered a warranty on this deal.");
        }

        if (sim.FindCar(deal.CarId) is not { } car)
        {
            return CommandResult.Fail("That car is no longer on the lot.");
        }

        if (car.IsFactoryNew)
        {
            return CommandResult.Fail("Factory-new cars already carry a maker's warranty.");
        }

        if (car.BuyersGuide == BuyersGuide.Warranty30)
        {
            return CommandResult.Fail("This car already includes the 30-day store warranty.");
        }

        car.BuyersGuide = BuyersGuide.Warranty30;
        deal.WarrantyOfferedInDeal = true;
        deal.WarrantyBonus = MarketGuide.RoundTo(Math.Max(50, deal.Walkaway * Comebacks.WarrantyPremium), 25);
        deal.Mood = Math.Min(1.0, deal.Mood + 0.14);
        long raised = MarketGuide.RoundTo(Math.Min(deal.EffectiveWalkaway, deal.CustomerOffer + deal.WarrantyBonus * 0.65), 25);
        if (raised > deal.CustomerOffer)
        {
            deal.CustomerOffer = raised;
        }

        deal.LastReply = $"Including a 30-day warranty helps — I can come up to ${deal.CustomerOffer:N0}.";
        return CommandResult.Ok;
    }
}
