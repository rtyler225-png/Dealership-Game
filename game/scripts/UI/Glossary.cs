namespace DealershipTycoon.Game.UI;

/// <summary>
/// Plain-language explanations for the words the game shows. Any label made with <see cref="Ui.Term"/> or listed in
/// <see cref="Ui.Facts"/> under one of these names gets the explanation as its tooltip. Only dealer and car-trade terms
/// belong here, never everyday words (cash, profit, horsepower): assume a capable player who is new to car dealing.
/// One short sentence, using the trade term where it helps.
/// </summary>
public static class Glossary
{
    private static readonly Dictionary<string, string> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Platform"] = "The shared body structure and running gear used by several car models. Follow its page to see related cars and known recurring problems.",
        ["World log"] = "A permanent record of public industry history and recorded career events. New launches, notices, market snapshots and dealership events are added as the game advances.",
        ["Recall"] = "A maker's public response to a serious recurring fault. Your shop can use it to diagnose; recall repairs are not available yet.",
        ["Trade bulletin"] = "Repair advice shared with shops about a recurring fault. It helps your mechanics diagnose affected cars.",
        ["Model year"] = "The year a version of a car was sold as new. Its engine and equipment can change from one model year to the next.",
        ["Car loan"] = "Floorplan: a credit line that pays for your stock. Each car's share is repaid when it sells, "
                       + "and interest accrues daily while it sits.",
        ["Store loan losses"] = "Money buyers never paid on your store loans, less cars you got back, plus repossession fees.",
        ["Car loan owed"] = "Floorplan balance on this car, repaid automatically from the sale.",
        ["Interest"] = "Floorplan interest, charged daily on every financed car.",
        ["Interest so far"] = "Loan interest this car has cost you while it waited to sell.",
        ["Interest rate"] = "What the bank charges per year on your car loan. It moves with the economy.",
        ["Reputation"] = "Drives walk-in traffic and how readily customers buy.",
        ["Asking"] = "Sticker price. Customers negotiate down from it.",
        ["Asking price"] = "Sticker price. Customers negotiate down from it.",
        ["Cost so far"] = "Everything this car has cost you: what you paid, auction fees, repairs and loan interest.",
        ["Profit at asking"] = "Gross at full sticker, before commission. Most deals close a little under it.",
        ["Guide price"] = "Monthly book value for this car. Customers judge your sticker against it.",
        ["Guide when bought"] = "The guide price on the day you bought it. If it's dropped since, the market moved.",
        ["Dealer price"] = "Wholesale: what another dealer would pay today. Fast exit, below retail.",
        ["Condition"] = "Cosmetic condition, 0 to 100. Raised by detailing and body work.",
        ["Mileage"] = "Odometer reading. Suspiciously low miles on an old car can mean a rollback.",
        ["Days on lot"] = "Each day adds floorplan interest, and aged stock loses appeal.",
        ["Suits"] = "The kind of buyer this car is made for: commuter, family, premium, sport, utility or off-road. "
            + "Demand for each moves with gas prices, loan rates and the season, and the Market screen shows it.",
        ["Fix it up"] = "Recon: inspection, repairs under your shop policy, and a detail. The car is off sale "
                      + "until the work is done.",
        ["Buyers Guide"] = "The sticker on a used car's window (FTC Used Car Rule, 1985): sold As Is, or with your store's "
                           + "30-day warranty. A warranty sells for a bit more, but you pay for what breaks in that month.",
        ["Comeback"] = "A buyer back with a problem soon after the sale. Problems you knew about were priced in and never come back.",
        ["Specialist"] = "An outside shop that handles one kind of job (body, transmission, engine, tires). It costs "
                         + "more and takes a few days, but they fix everything they find in their area. They don't check the rest of the car; a full fix-up in your own shop does.",
        ["Minimum price"] = "If no dealer at the auction bids at least this much, the car doesn't sell and comes back "
                            + "to your lot (you pay a small fee).",
        ["Worth to you"] = "What this car is worth to your store: about what another dealer would pay for it. Give "
                           + "the customer more than this and you have to make it back on the sale.",
        ["Their number"] = "What the customer expects for their trade. Usually above its real value.",
        ["Still owes"] = "The customer still has a loan on their car. You pay off their bank out of what you give "
                         + "them; if they owe more than that, they have to find the difference.",
        ["Dealers usually pay"] = "What other dealers usually pay for a car like this at the auction. Buy near this and "
                                  + "there's room to make money selling it to a customer at the guide price.",
        ["Grade"] = "The auction's quick 0 to 5 score for how the car looks and runs. It's a glance, not an inspection: "
                    + "a good grade can still hide problems.",
        ["Demand"] = "How keen buyers are on this type of car right now. Above 1.00, prices are up.",
        ["Business credit"] = "A 300–850 credit score for your dealership. Paying loans on time raises your floorplan limit and lowers bank APRs.",
        ["Bank loan"] = "A fixed-term loan for Construction, Expansion, or Working capital managed in Money → Credit & bank loans.",
        ["APR"] = "Annual Percentage Rate: the yearly interest rate charged on your car floorplan line, bank term loans, or store loans.",
        ["Tow truck"] = "A service truck on your lot driven by a porter for same-day repossessions; if disabled or missing, a hired truck charges $300.",
        ["History"] = "Past private ownership, miles driven per owner, accidents/damage, and title status recorded for this vehicle.",
        ["VIN"] = "Vehicle Identification Number: a 17-character ISO 3779 code (13-character serial on pre-1981 classics) uniquely identifying the car's maker, body, year, and plant.",
        ["Interview"] = "Meet a job applicant before hiring to uncover their exact 0–100 skills and any hidden trait.",
        ["Advertising"] = "Local campaigns run from Policies → Marketing (billboards, radio, district flyers, weekend blitzes) that raise walk-in traffic, target specific districts, and lift local sentiment.",
        ["Loan buyout"] = "Selling a store loan to a third-party note buyer for immediate cash at a discount based on borrower credit, missed payments, and APR.",
        ["Grace extension"] = "A one-time 4-day payment extension on a delinquent store loan that prevents repossession and lifts city sentiment.",
        ["Road traffic"] = "Hourly vehicles passing your lot on the main road, shaped by rush hours, weekends, and city commuting; heavier traffic brings more walk-in shoppers.",
        ["Fleet share"] = "Percentage of households across the city currently driving a vehicle bought from your dealership.",
        ["30-day warranty"] = "Short-term mechanical coverage on a used car that boosts buyer trust and closing odds (even mid-deal), while making your store cover breakdowns for 30 days.",
        ["Salvage title"] = "A branded title issued after an insurance total loss (collision, flood, or theft recovery). Cuts book value by 22% and must be disclosed.",
        ["Scrap yard"] = "Unlockable budget auction selling cheap, rough, ungraded cars as-is with no pre-sale inspections or arbitration.",
        ["Repo auction"] = "Unlockable lender remarketing auction selling bank repossessions at lower bids and fees — often neglected, so inspect first.",
        ["Salvage auction"] = "Unlockable rebuilder auction selling insurance write-offs, flood cars, and theft recoveries with salvage titles and no arbitration.",
        ["Walk-in seller"] = "A local resident (marked with a teal $) who walks onto your lot to sell their personal car outright for cash, sometimes holding a competing dealer offer.",
    };

    /// <summary>The explanation for a term, or null if there isn't one.</summary>
    public static string? Explain(string term) => Entries.GetValueOrDefault(term.Trim());
}
