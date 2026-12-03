namespace DealershipTycoon.Game.UI;

/// <summary>
/// Plain-language explanations for the words the game shows. Any label made with <see cref="Ui.Term"/> or listed in
/// <see cref="Ui.Facts"/> under one of these names gets the explanation as its tooltip, so a player who has never been
/// near a car lot can hover and learn what it means and why it matters. Keep each one to a sentence or two.
/// </summary>
public static class Glossary
{
    private static readonly Dictionary<string, string> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Platform"] = "The shared body structure and running gear used by several car models. Follow its page to see related cars and known recurring problems.",
        ["World log"] = "A permanent record of public industry history and recorded career events. New launches, notices, market snapshots and dealership events are added as the game advances.",
        ["Recall"] = "A maker's public response to a serious recurring fault. Your shop can use it to diagnose; recall repairs are not available yet.",
        ["Trade bulletin"] = "Repair advice shared with shops about a recurring fault. It helps your mechanics diagnose affected cars.",
        ["Lineup"] = "The car models a maker offers in a given year.",
        ["Model year"] = "The year a version of a car was sold as new. Its engine and equipment can change from one model year to the next.",
        ["Transmission"] = "The gears that carry engine power to the wheels. Manuals need the driver to shift; automatics shift for you.",
        ["hp"] = "Horsepower: how much power an engine makes. More power can make a car quicker.",
        ["mpg"] = "Miles per gallon: how far a car goes on a gallon of fuel. Higher numbers mean less fuel used.",
        ["Cash"] = "Money in the bank. Run out and you can't pay staff or buy cars.",
        ["Car loan"] = "The bank pays for the cars you buy. You pay it back when each car sells, plus a little interest "
                       + "every day it sits. Selling cars quickly keeps the interest down.",
        ["Car loan owed"] = "What you still owe the bank for this car. It's paid back automatically when the car sells.",
        ["Interest"] = "What the car loan costs you. It adds up every day a car sits unsold.",
        ["Interest so far"] = "Loan interest this car has cost you while it waited to sell.",
        ["Interest rate"] = "What the bank charges per year on your car loan. It moves with the economy.",
        ["Reputation"] = "How people see your store. Higher reputation brings more customers, and more of them buy.",
        ["Asking"] = "The price on the windshield. Customers haggle down from here.",
        ["Asking price"] = "The price on the windshield. Customers haggle down from here.",
        ["Cost so far"] = "Everything this car has cost you: what you paid, auction fees, repairs and loan interest.",
        ["Paid"] = "What you paid for the car itself.",
        ["Repairs"] = "What you've spent fixing this car up.",
        ["Profit at asking"] = "What you'd make if a customer paid the full asking price. Most will haggle a bit.",
        ["Guide price"] = "What the price guide says a car like this usually sells for. Customers compare your price "
                          + "to it: much higher and they walk, lower and it sells fast.",
        ["Guide when bought"] = "The guide price on the day you bought it. If it's dropped since, the market moved.",
        ["Dealer price"] = "What another dealer would pay you for it right now. Quick cash, but less than a customer "
                           + "would pay. Good for cars that cost more to fix than they're worth.",
        ["Condition"] = "How clean and tidy it looks, from 0 to 100. Nicer cars sell for more. Fixing it up raises it.",
        ["Mileage"] = "Miles on the odometer. Fewer miles, higher price. Old cars with very low miles may have had "
                      + "their odometer wound back.",
        ["Days on lot"] = "How long you've had it. Every day costs loan interest, and cars that sit go stale.",
        ["Car type"] = "Cars are grouped into types (economy sedans, pickups, sports cars...). Demand for each type "
                       + "rises and falls: see the Market.",
        ["Where"] = "Where the car is right now.",
        ["Fix it up"] = "Your mechanic inspects the car, repairs what they find and cleans it. Fixed-up cars sell "
                        + "for more and sell faster.",
        ["Mechanic"] = "Inspects, repairs and cleans cars in the repair shop.",
        ["Specialist"] = "An outside shop that handles one kind of job (body, transmission, engine, tires). It costs "
                         + "more and takes a few days, but they fix everything they find in their area.",
        ["Minimum price"] = "If no dealer at the auction bids at least this much, the car doesn't sell and comes back "
                            + "to your lot (you pay a small fee).",
        ["Worth to you"] = "What this car is worth to your store: about what another dealer would pay for it. Give "
                           + "the customer more than this and you have to make it back on the sale.",
        ["Their number"] = "What the customer thinks their car is worth. Usually more than it is.",
        ["Still owes"] = "The customer still has a loan on their car. You pay off their bank out of what you give "
                         + "them; if they owe more than that, they have to find the difference.",
        ["Dealers usually pay"] = "What other dealers usually pay for a car like this at the auction. Buy near this and "
                                  + "there's room to make money selling it to a customer at the guide price.",
        ["Bidding opens at"] = "The first bid the auctioneer asks for.",
        ["Grade"] = "The auction's quick 0 to 5 score for how the car looks and runs. It's a glance, not an inspection: "
                    + "a good grade can still hide problems.",
        ["Demand"] = "How keen buyers are on this type of car right now. Above 1.00, prices are up.",
    };

    /// <summary>The explanation for a term, or null if there isn't one.</summary>
    public static string? Explain(string term) => Entries.GetValueOrDefault(term.Trim());
}
