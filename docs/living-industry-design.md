# Living industry, charts and car history

Design for the owner's approval. **Nothing here is built yet.** Requested 2026-12-04: rival dealers and
manufacturers simulated financially and behaviourally, and able to fail; detailed charts for your own business and
other companies; and car ownership history with accumulating damage and VINs, mostly hidden from the player as it
was at the time, with Carfax-style reports once the internet arrives.

It extends [full-game-plan.md](full-game-plan.md) sections 4.6, 11.2 and 14.

## Recommended order

| Step | What | The player's decision it serves | When |
| --- | --- | --- | --- |
| A | VINs, daily and monthly record keeping, charts of your own business | "Is what I changed working?" | Can start now |
| B | Car history and damage, hidden according to the era | "Do I trust this car's story, or pay to check it?" | Before 1.0 |
| C | Rival dealers with real books, and charts about them | "Who am I up against, and where are they weak?" | After 1.0 gate (Phase 6) |
| D | Manufacturers with real books | "Which brands are safe to stock?" | After 1.0 gate (Phase 7) |
| E | Paid history reports, then online ones | "Is the report worth the fee?" | The 1990s onward (Phase 10) |

C and D wait because the single lot has not had your sign-off and Buy Here Pay Here is not built. Both change
auction prices and demand, so building them now would unsettle the balance you are testing.

## 1. Car identity and history

**VIN.** Every car gets a 17-character VIN (the standard from model year 1981): made-up maker code, model, year,
plant, serial and check digit. Pre-1981 cars get a shorter, maker-specific one.

**What really happened** (kept by the game, never shown directly):

- Owners: type (private, fleet, rental, lease), town, years held, miles at the start and end.
- Events: accidents with severity and where, how each was repaired (properly, patched, not at all), major
  mechanical repairs, theft and recovery, flood, odometer replaced or rolled back, title brand, auction visits.

Cars already get a simulated prior life (owners stepped through 10,000-mile chunks). It would be extended to
produce these events, with damage and patched repairs changing the 30 parts, so history explains the car's state
instead of sitting beside it. Events keep accumulating while you or your buyers own it.

**What you know** is separate. Each fact has ways to find it out, and in 1985 they are limited:

| Source | Tells you | Reliability |
| --- | --- | --- |
| Odometer and title | Current reading, brand if the title carries one | Odometer can be wrong |
| Seller's or auction's word | Whatever they choose to announce | Varies by seller |
| Papers in the glovebox | Some owners, service work, past mileage readings | Only if the owner kept them |
| Your mechanic or a body check | Signs of repainting, straightened frame, flood silt | Depends on skill and tools |
| History report (1990s) | Only what was reported: title events, insurance claims, auction readings | Still has gaps |

The car card gets a **History** part showing only what you have found, with "unknown" said plainly. Later reports
cost money per VIN and can miss unreported damage.

Only cars that exist are stored (your stock, auction lists, cars you sold), with a cap on the sold-car pool as in
plan section 4.6.

## 2. Records and charts

**Record first.** A chart cannot show history that was never saved. Today the game keeps every cash entry and every
car sold, so your money and sales can be charted from day one of an existing save. Segment market values keep only
12 months. Stock count, car age, shoppers, reputation and staff are not recorded at all, so recording them is the
first thing to build.

**One Reports window:** choose a company (yours, a rival, a maker, the market), choose a measure, see a line or bar
chart with the numbers in a table below. Compare up to four. Hover for exact values.

- **Your business:** cash, debt, net worth, revenue, gross profit and profit per car, expenses by kind, cars sold
  and bought, days in stock, stock count and value, shoppers and the share who bought, reputation, comebacks, staff
  cost, results by body style, price band and source.
- **Market:** value index per segment, gas price, prime rate, auction prices, parts prices.
- **Manufacturers:** units sold, market share, revenue, profit, debt, models on sale, incentives. These are public
  companies, so exact figures from annual reports are realistic (published a year at a time).
- **Rival dealers:** private businesses. Realistically you see their asking prices, what they buy at auction (already
  tracked), their lot size and news. Sales and profit would be **estimates** that sharpen as you watch them or pay
  for research.

## 3. Rivals and manufacturers

**Software Inc.** The pages I could read confirm a randomly populated market with competing AI companies, share
trading, takeovers and subsidiaries
([stocks wiki](https://softwareinc.coredumping.com/wiki/index.php/Stocks),
[Steam](https://store.steampowered.com/app/362620/Software_Inc)). They do not describe how its rivals make money,
how market share is decided or what its charts show, so what follows is our own design.

**How they are simulated:** full books (cash, loans, stock, revenue, costs, profit), advanced weekly or monthly.
No people walking around. Plan section 14 said "simulated simply"; this keeps the movement simple and makes the
money real.

**Rival dealers**

- Buy from the same auction lists you do, with their own cash. Sell into the same pool of shoppers. Pay rent,
  wages and loan interest.
- Each has an owner with a style and a skill level. They act on guesses about demand, so they overbuy, chase fads,
  hold stale stock too long, underprice or expand on borrowed money.
- A cash squeeze leads to price cuts, then a fire sale at auction (cheap cars for you), then sale or closure. Good
  years bring new rivals.

**Manufacturers**

- Revenue from units sold; fixed costs, engineering, incentives, debt and cash.
- They decide when to redesign, what to launch, how much to build, where to cut quality and when to offer
  incentives, from forecasts that can be wrong. Their existing character (engineering spend, cost cutting,
  innovation) biases each choice.
- Mistakes: a launch that flops, a quality scandal, too many factories, betting wrong on gas prices.
- Failure means restructuring, being bought, or closing. A closed brand's used values fall and its parts get
  scarce, which you feel on the used lot.

## Engineering warnings

1. **The world is rebuilt from the seed when a save loads**, and later model years are generated the same way as
   you play. Once a maker's money decides what it builds or whether it survives, the seed alone cannot recreate
   it. We must choose between saving every maker decision and replaying them, or saving the whole catalog, before
   writing any maker finance code. I recommend saving the decisions: smaller saves, but it needs strict tests.
2. **Closures are fixed in advance today.** Live manufacturers replace that for new careers; old saves keep it.
3. **Balance needs long headless runs.** For example, 20 game years across many seeds, checking that makers and
   dealers neither all die nor all become giants.
4. **Pace.** A game year is 96 days. A manufacturer's rise or fall takes several, so most of it is only visible in
   long careers or through the years already simulated before 1985.

## Decisions for you

1. Start step A (records, VINs, your own charts) now, while you playtest?
2. For rival dealers, estimates (recommended) or exact figures? A "show true numbers" setting could offer both.
3. Keep manufacturers after the 1.0 gate (recommended), or pull their finances forward because brand failures
   affect a used lot?
