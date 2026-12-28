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
        string action = dealer ? "Auto dealer sale" : "Auto price cut";
        long floor = dealer ? sales.MinimumGross : cuts.MinimumGross;
        string date = sim.Calendar.DateOf(sim.NextBillingDay + check.DaysUntilReview).FormatCompact(sim.Calendar.DaysPerMonth);
        (string label, string explanation) = check.Reason switch
        {
            StockReason.FactoryNew => ("Factory new", "Only used cars qualify."),
            StockReason.Service => ("Service", "Service vehicles are excluded."),
            StockReason.Protected => ("Protected", "Excluded for this car."),
            StockReason.Repairs => ("In repairs", "Waiting for approval, parts or shop work."),
            StockReason.Specialist => ("At specialist", "Reviews resume after the return date."),
            StockReason.OffSale => ("Off sale", "Must be on sale in a display space."),
            StockReason.Shopper => ("Active deal", "A shopper is working on a deal."),
            StockReason.TooYoung => ("Too new", $"Reaches the minimum age on {date}."),
            StockReason.BetweenReviews => ("Not due yet", $"Next scheduled review on {date}."),
            StockReason.BelowPayoff => ("Below payoff", $"Offer is {Ui.Money(-check.CashAfterPayoff)} short of loan payoff."),
            StockReason.GrossFloor => ("Gross floor", $"Projected gross {Ui.SignedMoney(check.Gross)} "
                + (dealer ? "is below" : "leaves no room to cut at") + $" the {Ui.Money(floor)} minimum."),
            StockReason.DailyLimit => ("Daily cap", $"Qualifies, but the first {sales.DailyLimit} oldest cars take priority."),
            StockReason.DisplayMinimum => ("Display min", $"Keeping at least {sales.KeepOnDisplay} used cars on display for shoppers."),
            StockReason.DealerFirst => ("Selling first", "Scheduled dealer sale runs before price cuts."),
            _ when dealer => ("Will sell", enabled
                ? $"Will sell tonight. Projected gross {Ui.SignedMoney(check.Gross)} · cash after payoff {Ui.SignedMoney(check.CashAfterPayoff)}."
                : $"Would qualify if enabled. Projected gross {Ui.SignedMoney(check.Gross)} · cash after payoff {Ui.SignedMoney(check.CashAfterPayoff)}."),
            _ => ($"Cut {Ui.Money(check.Reduction)}", enabled
                ? $"Will cut {Ui.Money(check.Reduction)} tonight to {Ui.Money(car.StickerPrice - check.Reduction)}."
                : $"Would cut {Ui.Money(check.Reduction)} to {Ui.Money(car.StickerPrice - check.Reduction)} if enabled."),
        };
        string state = enabled ? "ON" : "OFF";
        string cell = enabled
            ? label
            : check.Eligible
                ? (dealer ? "Off (would sell)" : "Off (would cut)")
                : $"Off · {label}";
        return new(cell, $"{action} ({state}) · {explanation}", enabled && check.Eligible);
    }
}
