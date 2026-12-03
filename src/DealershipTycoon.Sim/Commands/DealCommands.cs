using DealershipTycoon.Sim.Deals;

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

        if (Price < 100)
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

        long cap = Math.Max(deal.CustomerTradeNumber, deal.TradeInAcv) * 2;
        if (Allowance < 0 || Allowance > cap)
        {
            return CommandResult.Fail($"The allowance has to be between $0 and ${cap:N0}.");
        }

        sim.SetTradeAllowance(deal, Allowance);
        return CommandResult.Ok;
    }
}
