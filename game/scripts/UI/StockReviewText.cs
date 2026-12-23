using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Game.UI;

internal readonly record struct StockReviewText(string Cell, string Detail, bool Scheduled)
{
    public static StockReviewText Describe(Simulation sim, Car car, StockDecision check, bool dealer)
    {
        var sales = sim.State.Rules.AutoWholesale;
        var cuts = sim.State.Rules.Markdowns;
        bool enabled = dealer ? sales.Enabled : cuts.Enabled;
        string action = dealer ? "Dealer sale" : "Price cut";
        long floor = dealer ? sales.MinimumGross : cuts.MinimumGross;
        string date = sim.Calendar.DateOf(sim.NextBillingDay + check.DaysUntilReview).FormatCompact(sim.Calendar.DaysPerMonth);
        (string label, string explanation) = check.Reason switch
        {
            StockReason.FactoryNew => ("Factory new", "Only used cars qualify."),
            StockReason.Service => ("Service", "Service vehicles are excluded."),
            StockReason.Protected => ("Protected", "Excluded for this car."),
            StockReason.Repairs => ("Repairs", "Waiting for approval, parts or shop work."),
            StockReason.Specialist => ("Specialist", "Reviews resume after the return date."),
            StockReason.OffSale => ("Off sale", "Must be on sale in a display space."),
            StockReason.Shopper => ("Shopper", "A shopper is working on a deal."),
            StockReason.TooYoung => ("Too new", $"Reaches the minimum age on {date}."),
            StockReason.BetweenReviews => ("Not due", $"Next scheduled review on {date}."),
            StockReason.BelowPayoff => ("Below payoff", $"Offer is {Ui.Money(-check.CashAfterPayoff)} short of loan payoff."),
            StockReason.GrossFloor => ("Gross floor", $"Projected gross {Ui.SignedMoney(check.Gross)} "
                + (dealer ? "is below" : "leaves no room to cut at") + $" the {Ui.Money(floor)} minimum."),
            StockReason.DailyLimit => ("Daily limit", $"Qualifies, but the first {sales.DailyLimit} in oldest-first order take priority."),
            StockReason.DisplayMinimum => ("Display minimum", $"Keep at least {sales.KeepOnDisplay} used cars available to shoppers after automatic sales."),
            StockReason.DealerFirst => ("Dealer first", "Scheduled dealer sale takes priority."),
            _ when dealer => ("Qualifies", $"Projected gross {Ui.SignedMoney(check.Gross)} · cash after payoff {Ui.SignedMoney(check.CashAfterPayoff)}."),
            _ => ("Qualifies", $"Projected cut {Ui.Money(check.Reduction)} to {Ui.Money(car.StickerPrice - check.Reduction)}."),
        };
        string state = enabled ? "on" : "off";
        return new(enabled ? label : $"Off · {label}", $"{action} {state} · {explanation}", enabled && check.Eligible);
    }
}
