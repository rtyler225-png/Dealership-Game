# Full-game plan: the deep simulation

Written 2026-12-02. This is the plan for everything after the prototype: the used-car market, auctions, vehicle
condition and damage, repairs and parts, trade-ins, manufacturers and franchises, and a region map with several
stores and rival dealers. It extends the "Full game vision" table in [design-doc.md](design-doc.md). See
[builds.md](builds.md) for shipped slices and [decisions.md](decisions.md) for settled design choices. For the detailed Phase 1
engineering, procedural manufacturer, component, symptom, and recon specification, see
[vehicle-simulation.md](vehicle-simulation.md).

The goal is one connected economy, not a pile of features. A car should have a life story that touches every
system: built by a manufacturer, sold new by some dealer, driven for years, traded in, run through an auction,
bought by you, inspected, repaired with parts whose prices move, sold, and maybe traded back to you five years
later.

## Contents

1. [Principles](#1-principles)
2. [How it all connects](#2-how-it-all-connects)
3. [Foundations to decide first](#3-foundations-to-decide-first)
4. [Vehicles: condition, mileage, damage, history](#4-vehicles-condition-mileage-damage-history)
5. [The market: values that move](#5-the-market-values-that-move)
6. [Parts market](#6-parts-market)
7. [Repairs, recon and the service department](#7-repairs-recon-and-the-service-department)
8. [Getting cars: auctions and other sources](#8-getting-cars-auctions-and-other-sources)
9. [Trade-ins](#9-trade-ins)
10. [Selling used cars: disclosure, warranties, comebacks](#10-selling-used-cars-disclosure-warranties-comebacks)
11. [Manufacturers and franchises](#11-manufacturers-and-franchises)
12. [The region map: lots, population and rivals](#12-the-region-map-lots-population-and-rivals)
13. [Several stores: the company layer](#13-several-stores-the-company-layer)
14. [Rival dealers](#14-rival-dealers)
15. [History and events, 1985 onward](#15-history-and-events-1985-onward)
16. [Architecture changes](#16-architecture-changes)
17. [Phased roadmap](#17-phased-roadmap)
    - [Single-lot 1.0 release gate](#single-lot-10-release-gate)
18. [Risks and things to watch](#18-risks-and-things-to-watch)
19. [Open questions for the owner](#19-open-questions-for-the-owner)

---

## 1. Principles

- **Every number has a visible reason.** A deep sim is only fun if the player can see why things happen. When a
  book value drops, a car fails to sell or a franchise application is refused, the game says why in one line
  ("Pickups down 6% this month: gas prices up"). Hidden numbers are fine; unexplained outcomes are not.
- **Real mechanics, made readable.** Use how the business really works (book values, auction fees, holdback,
  allocation, market areas), simplified to the decision the player makes. If a real mechanic adds no decision,
  leave it out.
- **One source of truth per idea.** One market model prices cars for the player, rivals, auctions, customers and
  wholesalers (today `MarketGuide` already does this). One demand model drives walk-ins at your store and sales at
  rival stores. Two models that drift apart are a bug factory.
- **Grow in layers, each playable.** Every phase in section 17 ends in something you can play and tune.
  The single used lot must meet the [1.0 release gate](#single-lot-10-release-gate) before Phase 6 begins.
- **One-Sentence Decision test.** Before coding a new sub-phase or feature, write one sentence naming what
  the player chooses, the alternatives, and the tradeoff in cash, bay time, or lot space. If the sentence
  only describes added realism, a new screen, or a choice players would always make the same way, cut or
  defer the feature. Use playtest findings to prioritize fixes to existing decisions and workflows.
- **Grounded, not punishing.** Realistic does not mean tedious. Paperwork that is a formality in real life (title
  transfers, DMV) stays automatic unless it carries a choice (a salvage title, a lien payoff).
- **Fictional brands, real history.** Brands and models stay invented (Union Motors, Halden, Kaito, Varga and
  later ones). The economy, laws and trends follow real automotive history.

## 2. How it all connects

```
                 MACRO ECONOMY (timeline + noise)
       interest rates · gas price · unemployment · confidence · season
                 │                    │                     │
                 ▼                    ▼                     ▼
          SEGMENT DEMAND        PARTS PRICE INDEX      FLOORPLAN & LOAN RATES
     (body type × price band   (by part category,       (prime + spread)
       × origin, per region)     supply shocks)               │
                 │                    │                       │
                 ▼                    ▼                       ▼
     ┌──── MARKET GUIDE (book) ◀─ repair costs ──── carrying cost of stock
     │     retail / wholesale / trade values                  │
     │           │          │            │                    │
     ▼           ▼          ▼            ▼                    ▼
 AUCTIONS ── RIVAL DEALERS ── CUSTOMERS ── TRADE-INS ─── YOUR STORES (cash, stock)
 (supply)    (bid, sell,     (from the     (appraise,        │
     ▲        compete for    region map,    ACV, liens)       ▼
     │        customers)     gravity model)     │        RECON / SERVICE ── parts, techs
     │            │               ▲             │              │
     └────────────┴── USED-CAR POOL (cars move between owners, age, gain miles) ◀┘
                                  ▲
                  MANUFACTURERS: new cars, allocation, incentives, franchise terms,
                  off-lease and program cars into the used pool, warranty work
```

The loops that make it feel alive:

- **Gas price → small cars up, trucks down** → book values shift → your old stock is suddenly over- or
  under-priced → auctions move → rival dealers react.
- **Interest rates → floorplan cost and customer payments** → fewer buyers can afford a car, and every day a car
  sits costs more.
- **Parts prices → repair costs → book values** (book deducts repair costs) → the fix-or-wholesale choice changes.
- **Your sales feed the used pool** → cars you sold come back years later as trade-ins and auction lots, older and
  with more miles.
- **Manufacturer health → incentives and allocation** → new-car margins and the supply of program cars to auctions.
- **Where your store is** → which customers come (income, body-type tastes, distance) → which stock sells.

## 3. Foundations to decide first

These choices shape everything below. They are listed again in section 19 as questions.

### 3.1 Time scale (the big one)

Today a day is about 12 real minutes at 1x (about 6 with closed hours sped up), and the calendar is real (Monday
4 March 1985). A real year is 365 days, about 36 hours of play. That is fine for one store but means "decades of
history" will never happen in one career, and seasons, model years and economic cycles crawl.

Options:

| Option | How | Good | Bad |
| --- | --- | --- | --- |
| A. Real calendar (today) | 365 days a year | Simple; dates are real | A decade is ~360 hours; history never moves |
| B. Short months | Each month has N game days (say 7-10); the year is 84-120 days | Seasons, model years and the economy move at a playable pace; Software Inc and RollerCoaster Tycoon do this | Dates are abstract ("Week 2 of March"); per-day rates need retuning |
| C. Real days, fast-forward | Real calendar, plus "skip a month" or a faster idle speed for an established store | Keeps real dates | Skipping hides the sim the player built |

**Recommendation: B (short months), decided before Phase 2.** The economy is already time-compressed (30/45-day
aging instead of 60/90), so short months make that honest: "aged at 30 days" becomes "aged after about a month".
Every rate in `balance.json` that is "per day" should be written as "per month" or "per year" in content and
converted by the calendar, so the month length can be tuned without retuning everything.

### 3.2 Vehicle identity

Today a car exists only while the store owns it or it's on the auction list. Most of this plan needs cars that
persist across owners: a car's history, trade-ins that come back, title brands, recalls. Section 4.6 and section
16 describe a **used-car pool** with a cap, so this stays cheap.

### 3.3 Scale of the world

Recommend a **region** = one metro area (a city and its suburbs, roughly 30 by 30 miles), with 15-40 dealerships,
for the first version. Several regions (a national map) can come much later; nothing in the design should assume
there is only one.

## 4. Vehicles: condition, mileage, damage, history

### 4.1 Two-tier components, engineering physics and symptoms (decided)

Today a car has `Condition` (0-100 visible wear) and a list of hidden `Defects`. Replace that with the two-tier
architecture specified in [vehicle-simulation.md](vehicle-simulation.md): **7 top-level systems** summarizing
**30 replaceable parts** (`PartState[30]`, ~12-15 dedicated to engine, cooling, fuel/ignition, and drivetrain):

| System (7) | Key Parts (30 total) | Shows up as |
| --- | --- | --- |
| Engine Core (7) | Pistons/rings, bearings, head/gasket, valvetrain, timing, oil pump/seals, mounts | Smoke, knock, rough idle, oil leaks, seized engine |
| Fuel, Ignition & Exhaust (5) | Carb/EFI, fuel pump/tank, ignition, starter, exhaust/cat | Hard cold start, rich/black smoke, rough idle, noise |
| Cooling (3) | Radiator, water pump, thermostat & hoses | Overheating, coolant puddles, cascades into head gasket |
| Transmission & Drivetrain (4) | Trans core, clutch/converter, cooler/fluid, axle/diff/CV | Slipping, hard shifts, cooked fluid |
| Chassis, Brakes & Tires (4) | Brakes, tires, shocks/bushings, steering/alignment | Pulls, grinding, clunks, tread depth |
| Electrical & HVAC (3) | Battery, alternator, wiring harness & A/C | Dead battery on lot, electrical flicker, dead A/C |
| Body, Frame & Interior (4) | Frame/subframe, panels/paint, glass, interior trim | Rust, dents, cracks, torn interior |

- **Engineering & stress physics:** Procedural engines, transmissions, and chassis carry physical specs
  (displacement, iron vs. aluminum block/head, OHV/SOHC/DOHC, interference belt vs. chain, torque capacity, curb
  weight). HP, torque, MPG, and physical wear multipliers emerge from those specs (e.g., iron-block/aluminum-head
  overheating head-gasket risk, under-specced auto transmissions).
- **Symptoms & misdiagnosis:** Before inspection, cars expose observable **symptoms** shared by overlapping parts
  (e.g., *Overheating* could be thermostat, water pump, radiator, or head gasket). Techs can misdiagnose without
  skill, shop diagnostic tools, or `KnownIssues` experience.
- **Overall condition** shown on the card remains a weighted summary of the 7 systems, with an expandable 30-part
  detail view gated by what the store knows (see 4.5).
- **Procedural quirks & prior life:** `CarFactory` runs a synthetic prior-life simulation (1-3 owner archetypes stepped
  in 10k-mile chunks) combined with 3-layer constrained procedural manufacturer flaws (see [vehicle-simulation.md](vehicle-simulation.md)).

### 4.2 Mileage

- **Mileage changes.** Test drives, demo cars, loaners and porter moves add miles (small amounts; a test drive
  adds 5-15 miles). It's now a mutable value, not set at creation.
- **Mileage bands** matter to buyers and the book: under 30k ("low miles" sells), 30-60k, 60-100k, over 100k
  (a cliff in the 1980s, when 100k miles meant "worn out").
- **Five-digit odometers.** Many 1985-era cars roll over at 99,999. A car showing 23,000 might have 123,000.
  Appraisers and inspections can spot the wear that doesn't match the miles. "True mileage unknown" is a real
  disclosure that cuts value.
- **Odometer fraud** (ethics system): rolling back an odometer raises value but is a federal crime; the Truth in
  Mileage Act of 1986 tightens title paperwork, so the risk and the chance of getting caught go up from 1986/87.
- **Expected miles** grow with the era (about 10-12k a year in 1985, more later), from the macro timeline.

### 4.3 Damage

Damage is separate from wear: it happens at a moment, from an event.

- **Accident damage** on cars that arrive (trade-ins, auction lots): panels, frame, airbags (later decades).
  Frame damage is the big hidden one: cheap to buy, expensive or impossible to fix properly.
- **Damage on your lot**: a porter scrapes a car (porter skill and trait Careless), a customer dings a door on a
  test drive, hail on outdoor stalls (an event; showroom and covered stalls are safe, which gives a covered lot a
  reason to exist), vandalism at night (dark stalls, like theft today).
- **Flood cars**: from regional flood events (no natural disasters hit *your* store, per the design doc, but flood
  cars from elsewhere can appear at salvage auctions and in the used pool). Hidden electrical rot later.
- **Repair choice**: fix it properly (body shop, expensive, slow), patch it (cheap, may show later), or sell as is
  and disclose.

### 4.4 Title status

Each car has a **title brand**: Clean, Salvage, Rebuilt, Flood, Lemon buyback (later decades), plus "True mileage
unknown". Branded titles cut value a lot (roughly 20-40% for Rebuilt) and some customers won't touch them, but they
are the cheapest stock at salvage auctions. Selling a branded car without disclosing it is a legal risk (ethics).

### 4.5 What the store knows

Today a defect is either known or not. Generalise it to **knowledge per component**: unknown, estimated (from the
auction's grade or a quick look), inspected (accurate), with a confidence the UI can show ("Engine: probably fine").

Ways to learn: auction condition reports and announcements, a pre-sale inspection (exists, $60), the appraiser on a
trade-in (skill decides accuracy), a test drive, a recon tech's inspection, a history report (from the 1990s, see
4.6).

### 4.6 History

*Owner request 2026-12-04, design awaiting approval: see [living-industry-design.md](living-industry-design.md).*

Each car keeps a short log: owners (count, type: private, fleet, rental, lease), accidents, title events, major
repairs, odometer readings, where it was sold, recalls (later). Shown on the card as far as the store knows it.

- Vehicle history reports for buyers don't exist in 1985; services like that spread in the 1990s and go online
  later. Before then the player learns history from the paperwork that comes with the car (service records some
  owners keep, fleet records). When history reports arrive, rolled-back and branded cars get easier to spot for
  everyone, including customers. Era-gated information is a good source of change over the decades.
- **The used-car pool.** Cars the player sells are kept (capped, say the last 2,000 cars in the region, plus all
  cars rivals and the region generate) with an owner type and a "next appearance" date. Each month some of them
  re-enter the market as trade-ins, private sales or auction lots, aged and with miles added. Most cars in the
  market are still generated fresh; the pool adds stories ("This is the Meridian you sold in '85").
- Each car gets a VIN-like id (17-character VINs became the standard from the 1981 model year), mostly for
  flavour and the history log.

### 4.7 Trims and options (owner request, 2026-12-03)

Today every model year is generated as one "Base" spec (`ModelYearSpec.TrimName`). Real 1980s lineups had two to
four trims per model (base / mid / top, e.g. "L", "GL", "GT") plus factory options.

- **Generation**: each model year gets 1-4 trims depending on segment and maker (economy cars fewer, family and
  luxury cars more). A trim sets its price over base, engine choice (top trims often get the bigger engine or a
  performance version), transmission availability and equipment level. Trims stay deterministic from the catalog seed.
- **Options**: a short equipment list per car (air conditioning, automatic, power windows/locks, cruise, stereo,
  vinyl roof, sunroof, alloy wheels). Base trims carry few; top trims most. Some options are also failure points
  (A/C, power windows) that tie into the component model.
- **Value and demand**: options add to value with era-appropriate weight (A/C matters more in hot regions and later
  years). Buyers have preferences by segment: a stripped economy car is fine, a stripped luxury car is hard to sell.
  The price guide lists trims separately.
- **Player-facing**: the trim shows in the car name ("1983 Halden Corsa GL"); the car card lists equipment; the
  Wiki gets trims per model year with price and equipment; the factory-order window (Build 47) lets mid/large
  dealers pick a trim and options.
- **Save**: cars record trim id and option list; old saves map every car to its model year's base trim.
- **Built (Build 59):** 1-4 trims per model year with badges, prices, engines and standard equipment, each a
  `ModelYearSpec`; shown in car names, car details and the Wiki. Still to do: per-car options, equipment preferences
  by segment, equipment as failure points, choosing a trim in the factory-order window.

## 5. The market: values that move

### 5.1 Demographics

Demand and prices are tracked per **buyer demographic** (since Build 124): Commuter, Family, Premium, Sport, Utility
and Off-road. A car suits exactly one, decided from how it left the factory (body, drive wheels, power for its weight,
price when new, economy). Muscle, GT, Convertible, Family Utility and Delivery arrive with their body styles. See
[the demographics design](market-segments-design.md). "Segment" below and in code means one of these.

### 5.2 The market index

Each segment has a **demand index** (1.0 = normal) per region, recalculated monthly from:

- **Macro drivers** from the timeline (section 15): gas price (small cars up, trucks and big sedans down), interest
  rates (cheaper cars up when rates are high), unemployment and confidence (everything down in a recession,
  budget cars hold), tax changes.
- **Season**: convertibles and sports cars up in spring and summer, 4x4 pickups up before winter, a December dip,
  a tax-refund spring bump (budget used cars).
- **Region taste**: rural regions want pickups, rich suburbs want premium imports (section 12).
- **Supply**: how many cars of the segment are for sale in the region (rival stock, auction flow, program cars).
  A flood of off-lease sedans pushes sedan wholesale down.
- **Noise**: a small random walk so the market isn't perfectly predictable.
- **Model events**: a model gets a bad reputation (a recall, a reliability scandal) or a cult following.

The book (`MarketGuide`) multiplies the current base value by the segment index, so every system that already uses
the guide (pricing, auction rivals, customers, wholesale) follows the market with no extra code. Retail and
wholesale can move separately: wholesale reacts first and harder, retail lags a few weeks. That lag is where a
sharp player makes money.

### 5.3 What the player sees

- A **Market** screen: each segment's index with a trend arrow and a small chart, and the one-line reason.
- **The book updates monthly** (like the printed guides dealers used), with an in-game "new book out" alert.
  Between books, auction prices show the real market moving.
- A **news ticker** for macro events ("OPEC can't agree; oil falls under $15").
- On each car card: book value now, what it was when you bought it, and the trend.

### 5.4 Depreciation

Replace the flat 14% a year with a curve per model: steep in the first years, flatter later, adjusted by model
reputation and segment. A model that's discontinued or a brand that dies loses value faster (parts worry, section 6).
Cars over about 20-25 years old can turn into collector cars later in the game (a late-game niche).

## 6. Parts market

Parts make repairs cost something that moves, and later they are a business of their own (the parts counter).

### 6.1 Parts and prices

- Parts are bought by **part category** (engine parts, transmission parts, brake parts, tires, body panels, glass,
  electrical, interior trim, paint and materials), not by individual part number. About 10-12 categories.
- Each category has a **price index** per region, driven by: general inflation (the timeline), steel and oil prices
  (body panels, tires, paint), import exchange rates (import parts get pricier when the dollar falls, as it did
  after 1985), supply shocks (strikes, plant fires, shipping problems: events that last a few weeks), and demand
  (a hail storm empties body shops' stock).
- **Brand factor**: import parts cost more and take longer in 1985 (fewer distributors); that changes over the
  decades. Discontinued models' parts get scarce and expensive; a dead brand's parts can go either way (cheap
  surplus, then scarce).

### 6.2 Parts sources

| Source | Cost | Speed | Quality | Notes |
| --- | --- | --- | --- | --- |
| OEM (manufacturer) | High | Days; some backordered | Factory spec; factory quirks remain | Franchise dealers get dealer cost and faster supply |
| Upgraded / Bulletproof | Highest | Slower | Permanently cures factory quirk; resale premium | Highlighted to savvy buyers |
| Budget Aftermarket | Low-Med | Fast (local parts store) | 1.35x future wear; slight comeback risk | Thin-margin flips |
| Used / salvage yard | Low | Varies; availability random | 45-75% health; risky | Great for old cars |
| Rebuilt / Machine | Med (high labor) | Slow | Restores major cores | Needs skilled tech/equipment or sublet |
| Hack / Patch (shady) | Very low | Fast | Masks symptoms briefly, doubles real decay | High comeback and legal risk |

- **Lead times and backorders**: a repair can wait for parts. A car waiting for a transmission still costs floorplan
  interest every day, which is the point.
- **Parts inventory** (with a parts room): stock common parts to skip lead times; costs cash and space, and stock
  goes out of date when models change. Optional for used lots, central for franchise service departments.

### 6.3 Repair cost

`repairCost` in `defects.json` becomes **parts (category × amount) + labor hours × labor rate**. The book deducts
the expected repair cost at current parts prices, so parts inflation lowers used-car values in the guide, as it
should.

## 7. Repairs, recon and the service department

### 7.1 Recon (for your own stock)

Today recon is inspect → fix known defects → detail. Extend it into **a recon plan per car** and **store/price-band
Recon Policies** (see [vehicle-simulation.md](vehicle-simulation.md)):

- After diagnostic inspection (with misdiagnosis risk unless using Deep Teardown or high-skill techs + bay diagnostic
  tools), the game shows each issue with repair-tier options, cost, time and **what it adds to the value**:
  "Fix brakes: $140, +$300 retail. Paint: $600, +$450. Skip."
- **Policies & overrides:** Store-wide or price-band presets (`QuickFlip`, `StandardRetail`, `QualityBulletproof`,
  `ShadyBandAid`) plus an auto-wholesale cutoff keep large lots manageable while allowing per-part overrides.
- Jobs: mechanical repairs, body work, paint, glass, tires, interior repair, preventive fluid/timing service, detail
  (exists), and later "make-ready" packages.
- **Tech skill and specialties**: mechanic, body tech, detailer, plus engine/import/electrical specialties. Skill and
  tools set diagnostic accuracy, speed and the chance a fix is done right. A botched or misdiagnosed job becomes a
  comeback (section 10).
- **Sublet**: send work to an outside shop (a body shop, a transmission shop) on the region map: no bay needed,
  costs more, takes days, and the car is off the lot.
- **Equipment** gates jobs: lift, toolbox (exist), paint booth, frame machine, alignment rack, tire machine. More
  objects in Build mode with a real reason to buy them.
- **Fix or wholesale?** On the card: expected profit if reconditioned and retailed versus wholesaled now, including
  recon cost, days of interest and the market trend.

### 7.2 Service department (later)

Open the shop to the public: customers book repairs, the service writer quotes, techs work, parts are sold at a
markup. Service is the steady income that keeps real dealerships alive when car sales dip. It also:

- feeds sales (service customers trade in at the shop where they're known),
- is required for most franchises (warranty and recall work, paid by the manufacturer at a set labor rate),
- has its own reputation and an ethics angle (upselling unneeded work).

## 8. Getting cars: auctions and other sources

### 8.1 Auction types

The live auction from Build 18 becomes one of several, each listed on the region map. The player doesn't get them
all at once: section 8.5 describes how they unlock over a career.

| Auction | When | What sells | Who can buy | Notes |
| --- | --- | --- | --- | --- |
| Local dealer auction (today's) | Weekly | Mixed trade-ins, 10-20 lots | Any licensed dealer | Small fees; local rivals |
| Regional big auction | Weekly, more lanes | 50-200 lots in several lanes at once; fleet and off-lease cars | Any dealer | Travel and transport cost; more rivals; better selection |
| Manufacturer closed sale | Monthly | Off-lease, rental returns, executive cars of one brand | That brand's franchise dealers first, then open | Clean, low-mile, often still under warranty |
| Salvage auction | Weekly | Wrecks, theft recoveries, flood cars | Dealers and rebuilders | Branded titles; cheap; huge variance |
| Fleet / government sale | Occasional | Police cruisers, utility trucks, taxis | Anyone | High miles, well maintained, plain colours |
| Bank repossessions | Occasional | Repos | Dealers | Varied condition, often neglected |

- **Run lists** come out a few days ahead with each lot's grade and announcements, so the player can plan which
  sale to attend and set absentee bids.
- **Lanes**: at a big auction several lanes run at once; the player can be in one lane live and leave absentee bids
  (or send a buyer, a new staff role) in the others.
- **Condition reports and grades** get better over the decades (a 1985 grade is a quick look; a 2000s report is
  detailed).
- **Arbitration**: if a lot had a major problem it should have announced (frame damage, a bad transmission,
  a branded title), the buyer can ask for the sale to be undone within a short window, for a fee. It protects the
  player from the worst lemons, and the player loses the same protection when selling.
- **Transport**: cars bought far away need a transporter (cost by distance, delivered in a few days) or a driver
  from your staff (cheap, takes them away for the day, adds miles).
- **Fees** by price band (buyer fee, seller fee, no-sale fee), as real auctions charge.

### 8.2 Selling at auction

The player can send cars **to** auction: aged stock, trade-ins they don't want, cars that don't fit the store.
Set a reserve (a floor price); if bidding doesn't reach it, it's a no-sale (fee, the car comes back or is re-run
next week). The same rivals bid on your car with the same logic, so a car's auction price is what the market really
pays. This replaces part of today's instant "wholesale" button: wholesale-now stays as the quick, cheaper option
(a wholesaler buys it on the spot at a discount).

### 8.3 Rivals at the auction

Today rivals are named for one lot and forgotten. In the full game, auction rivals **are the rival dealerships from
the region map** (section 14): they have a home store, cash, stock needs and a style (the truck guy, the cheap
import lot, the luxury store), so they bid hard on what they need and ignore the rest. You learn who they are,
and their bidding tells you about their business. A rival short of cash bids less; one opening a second store
bids on everything.

- Bidding wars between rivals (not only against you).
- Rival reputation at auction (always pays, slow to pay, known for running up the price).
- Ringers and shills as an ethics topic later (the auction can catch them).

### 8.4 Other sources

- **Private sellers**: people drive in to sell, not buy (a new customer type). Appraise and make an offer; they
  compare with what the store down the road offered. Some are good cars at fair prices; some are trying to dump a
  problem.
- **Newspaper classifieds**: weekly list of private sales in the region (cheap, but you have to go look; takes a
  staff member's time).
- **Wholesalers**: independent buyers who visit the store to buy your aged stock, or sell you cars from other
  regions. Fast, they always take a cut.
- **Fleet and rental buy-ins**: buy a batch of 10-30 one-year-old rental cars from a rental company at once. Big
  cash need, lots of the same car, good condition.
- **Manufacturer orders** (franchise only, section 11).
- **Dealer trades** (franchise): swap a new car with another dealer of the same brand to get the colour a customer
  wants.

### 8.5 Auction houses that unlock over time (owner request, 2026-12-03)

A new career starts with a single **general local auction house**. Its options are limited: one weekly sale, a
small mixed run list and a basic condition grade. As the store grows, more specialist houses open up. Each one has
its own kind of stock, risks, fees and rivals, so picking where to buy becomes a real decision rather than a
habit. The auction screen gains a house picker. Later, each house also appears as a place on the region map
(section 12).

| House | Stock | Typical condition and price | What makes it different | Suggested unlock |
| --- | --- | --- | --- | --- |
| Local auction (start) | Mixed trade-ins, 10-20 lots | Average; fair prices | What the game has now. Few options: one lane, grade only, no run list ahead | Available from the start |
| Scrap yard | Non-runners, wrecks, rusted-out and worn-out cars | Very poor; very cheap | Sold as-is with no grade and no arbitration. Most cars are only worth parts, though a few can be saved. A place to dump junk as well as buy it. Ties into the used-parts source (6.2) | Early, for example after the first recon bay and tech, or the first comeback |
| Repo auction | Bank and finance-company repossessions | Varied, often neglected (dead batteries, overdue service, missing keys) | Banks want their money back, not top dollar, so prices run low but surprises are common. Later the store's own BHPH repossessions (10.1) can be sold here | Mid, by reputation and cars sold |
| Regional big auction | 50-200 lots, fleet and off-lease cars, several lanes | Good selection at market prices | Lanes, run lists and absentee bids (8.1). Travel and transport costs | Mid, by store size or turnover |
| Salvage auction | Insurance write-offs, theft recoveries, flood cars | Branded titles; cheap with huge variance | Title brands and disclosure (4.4, 10). A rebuilder's game | Mid, perhaps once a body shop or sublet is available |
| Collector auction | Older cars that have become collectible (5.4) | Value set by rarity, originality and condition, not the book | Prices can rise over time. Originality matters: wrong parts or a cheap respray cut value. Few buyers but deep pockets | Late, by reputation and years in business |
| Supercar / exotic auction | High-performance and luxury exotics | Very expensive; thin margins and big swings | High entry deposit, invitation only, wealthy rival bidders, costly specialist parts and repairs. Needs an exotic segment in the procedural catalog | Late, by cash, reputation and a showroom good enough to sell them |

How unlocking should work:

- Unlock on what the player has achieved, such as reputation, cars sold, years in business, cash or facilities,
  not just on the calendar date. Show each locked house with what it needs, like the goals panel does, so the
  player knows what to work toward.
- Some houses also have an entry requirement after unlocking: a deposit or line of credit to bid at Exotic, or
  a rebuilder's licence for Salvage.
- Established-store scenarios (mid and late starts) open with the houses a store of that size would already use,
  in keeping with the rule that unlocks never gate an established store.
- Each house keeps its own run list, schedule, fees, arbitration rules and rival pool. Rivals differ by house:
  scrap-yard scavengers are not the same people as exotic specialists.

Dependencies and things to watch:

- **Collector and supercar houses** are late expansion candidates. Collector needs the value model in section
  5.4, and supercar needs an exotic segment in the procedural `WorldCatalog`. Neither is required for single-lot 1.0.
- **Scrap yard** and **salvage** overlap. Keep them distinct: the scrap yard deals in worn-out and non-running
  cars, often without title paperwork worth much, while salvage deals in damaged, insurance-branded cars.
- The **repo** house and **bank repossessions** (8.1) are the same thing. BHPH repossessions (10.1) can flow
  into it later.
- Today's auction state lives in `Simulation.Auction.cs` and `Inventory/Auction.cs`. Once a second house clears
  the One-Sentence Decision test and is scheduled, split out per-house state (schedule, list, rules) in
  `SimState` with save mapping in a dedicated Build. Add qualifying houses one at a time.

## 9. Trade-ins

Trade-ins already exist (Build 7, 17): about a third of buyers bring one; the salesperson's skill decides what's
spotted; the store offers 95% of book wholesale; four choices (decline, keep, keep and recon, wholesale).

Deeper version:

- **Appraisal as its own step**: a used-car manager or appraiser role walks out, looks at the car, drives it
  (time), and writes an **ACV** (actual cash value: what the store thinks the car is worth to it). Skill sets
  accuracy; traits like Thorough or Optimistic bias it. The player can appraise it themselves on the deal screen.
- **ACV vs allowance**: the store can show a higher trade allowance than the ACV and take it out of the discount on
  the new purchase. Real dealers do this because customers care about "what you gave me for my trade". The deal
  screen shows both numbers and the true profit on the whole deal (car + trade).
- **The customer's own number**: each customer has an idea of what their car is worth (often too high, from the
  book's retail price or a friend's opinion). Offering less upsets them; matching it costs margin. This is the
  negotiation, not the price of the car alone.
- **Liens and negative equity**: some trade-ins still have a loan. The store pays off the lender. If the payoff is
  more than the ACV (negative equity, common later with long loans), the difference rolls into the new deal or
  kills it.
- **Trade-in quality depends on who you sell to**: a budget lot gets rough trade-ins; a premium franchise gets
  clean, low-mile ones. That's how the store's position feeds its supply.
- **Bidding the car out**: before saying yes, call a wholesaler or two (on the deal screen) to get a firm offer,
  so you know what the trade is really worth. Costs a few minutes; the customer waits.
- **Owned or floored**: trade-ins are owned outright today. Keep it, but let the player put them on the floorplan
  for cash flow (decisions.md says revisit).

## 10. Selling used cars: disclosure, warranties, comebacks

- **The Buyers Guide.** The FTC's Used Car Rule, effective in 1985, puts a Buyers Guide on every used car's
  window: "As Is – No Dealer Warranty" or "Warranty" with what's covered. In the game: each car on the lot is set to
  As Is or one of the store's warranty plans. Warranties raise what customers will pay and reputation; they cost
  money when cars come back.
- **Comebacks**: a car sold with a problem the store knew about or should have found (or a botched repair) can come
  back: the customer returns angry. Under warranty the store fixes it at cost. As Is, the store chooses: fix it for
  goodwill (money) or refuse (reputation hit, a bad review, in later decades an online review).
- **Disclosure choice (ethics)**: the player knows of a problem; disclose it (lower price, safe) or hide it (higher
  price, risk). Risk grows with how serious it is and with what customers can find out in that decade. Serious hidden
  problems (frame damage, a branded title, rolled-back miles) can bring lawsuits, fines and in time a lost dealer
  licence. This is the "shady practices with consequences" pillar from the design doc.
- **Built (Build 56):** Buyers Guide (As Is / 30-day warranty, per car with a store default), comebacks from
  hidden, patched and (under warranty) worn parts, goodwill limit for As Is buyers.
- **Built (Build 57):** Tell buyers or keep quiet, per car. Keeping quiet gets a clean-car price, but test drives can
  give it away. A concealed problem that comes back costs 1.5× the repair even As Is, and can bring a state complaint
  ($750 × complaints this year). Three complaints in a year suspend the licence for a week. Still to do: odometer
  and title fraud, several warranty plans.
- **Service contracts** (extended warranties sold through F&I) come with the F&I system later. Big profit, real risk
  if the provider goes bust.

### 10.1 Buy Here Pay Here (in-house financing) (owner request, 2026-12-03)

A narrower [build plan](bhph-design.md) is approved; its first step is built (Build 129).

The owner wants real BHPH gameplay for the small used lot. Build 47's Route 9 Motors scenario is only the demo's
used-lot setup: customers pay cash or bring their own bank loan. BHPH makes the **store itself the lender**.

- **The deal**: for buyers the banks turn down, the store offers its own loan: a down payment, then weekly or
  every-two-weeks payments at a high rate (capped by a state limit). Cars sell for well over book, but most of the
  money arrives slowly, if it arrives at all.
- **Cash, not the car loan**: the store pays for the car itself, and the customer's loan becomes a **note** the store
  holds. A lot of notes outstanding means little cash. The player can sell a batch of notes to a finance company at a
  discount to raise cash.
- **Collections**: customers come to the lot to pay (extra foot traffic). Some pay late or stop paying. Staff
  (a collections clerk) phone and remind; the player chooses how hard to push.
- **Repossession**: after missed payments the store can repossess (a repo agent, a fee). The car comes back worn and
  goes back on the lot, so one car can be sold several times. Write-offs hit the books.
- **Who qualifies**: customers get a credit score; the player sets the lowest score accepted and the minimum down
  payment. Looser rules sell more cars and lose more to bad loans.
- **Reputation**: harsh collections and quick repossessions hurt reputation; a fair lot gets repeat buyers and
  referrals.
- **Screens**: a Loans page under Money (notes, who is late, cash expected this month), loan terms in the Deal
  window, and Wiki/World Log entries for payoffs and repossessions.
- **Scenario**: Route 9 Motors becomes a true BHPH start once this exists.
- **Era**: 1985 has no GPS trackers or starter-interrupt devices; those arrive in the Decades phase.

## 11. Manufacturers and franchises

Build 141 implements the single-store buying agreement. The player can sign one maker for two in-game years and
receive a 4% reduction on standard factory invoice in exchange for buying new factory stock exclusively from that
maker. The terms are game tuning. The sections below describe the wider franchise model for later phases.

### 11.1 How it works in real life (the parts the game uses)

A franchised dealer signs a **dealer agreement** with a manufacturer: the right to sell its new cars in an area,
use its brand, do its warranty work and buy its parts at dealer cost. In return the dealer meets the manufacturer's
standards (facility, staff, training, sales targets, customer satisfaction) and buys the cars it is allocated.
State franchise laws protect dealers: most states stop a manufacturer from opening another same-brand dealer within
the existing dealer's **relevant market area** (often around 10 miles) without a good reason and a chance to
protest, and limit when a franchise can be ended. That one rule is the base of the "too close to a same-brand
dealer hurts" mechanic.

### 11.2 Manufacturers in the game

*Owner request 2026-12-04, design awaiting approval: see [living-industry-design.md](living-industry-design.md).*

Each manufacturer is **procedurally generated per career** during the Software Inc–style 1970–1985 pre-game industry
simulation (`WorldCatalog` in [vehicle-simulation.md](vehicle-simulation.md)), shaped by era-indexed national profiles
(`USA`, `Japan`, `Europe`, later `Emerging`) and individual Company DNA. Each manufacturer is an AI with:

- **Product line** by model year, with launches, redesigns, discontinuations; quality and reputation per model.
- **Health**: market share, cash, reputation. Weak manufacturers push harder incentives, cut allocation of good
  models, and can fold (taking a brand with them, as happened to real brands). A brand dying is a disaster for its
  dealers (worthless franchise, stranded parts) and a buying opportunity for others.
- **A dealer network** in the region: which points (franchise locations) exist, which are open (the manufacturer
  wants a dealer there), and how each dealer performs.
- **Attitude to you**: a relationship score built from sales against target, CSI, facility standards, paying on
  time, warranty-claim honesty, and loyalty (only their brand vs dualled).

### 11.3 Getting a franchise

- **Open points**: the manufacturer advertises an open point (a part of the region with no dealer of its brand,
  or a dealer who's quitting). The player applies.
- **Requirements**: minimum capital (cash + net worth), a facility that meets standards (showroom size, service
  bays, parts room, signage; checked from the store's actual building), a good reputation, sales history, and
  location (inside the open point's area, not inside another same-brand dealer's market area).
- **Buying an existing franchise**: buy a rival's store with its franchise (needs the manufacturer's approval). The
  price includes **blue sky** (goodwill value of the franchise), which rises with the brand's strength.
- **Startup franchises** in later eras (new import brands entering the US market looking for their first dealers:
  cheap to get, risky, can be huge).
- **Dualling**: selling two brands in one store; some manufacturers allow it, some require their own building.
  Exclusive facilities earn bonuses.

### 11.4 New-car business

- **Pricing**: MSRP (sticker), invoice (what the dealer pays), **holdback** (2-3% of MSRP paid back to the dealer
  later, so a car sold "at invoice" still makes money), **dealer cash** and **customer rebates**, **stair-step
  bonuses** (hit the monthly target, get a per-car bonus on every car that month: the reason dealers sell the last
  few cars at a loss on the 31st).
- **Allocation**: you don't order whatever you like. Hot models are allocated by **turn and earn** (sell more,
  get more). Slow sellers are pushed onto you. Ordering has lead times; cars arrive by truck (porters unload).
- **Import scarcity in 1985**: Japanese makers were under voluntary export limits, so hot import models were scarce
  and sold over sticker (dealer markups); domestic makers ran big low-rate financing and rebate campaigns (the
  mid-80s incentive wars). Both are good early-game textures.
- **Model-year changeover**: new models arrive in late summer and autumn; last year's must go, with factory
  clearance money. The book drops for "last year's" new cars.
- **Demo cars**: staff drive new cars as demos (they gain miles, sell as "demo" at a discount).
- **Floorplan assistance**: manufacturers' finance arms offer floorplan lines (and later consumer loans and leases),
  sometimes with interest help on new cars.

### 11.5 Obligations and the relationship

- **Sales targets** per month/quarter (planning volume), shown as progress bars.
- **CSI** (customer satisfaction index): surveys after sales and service; feeds allocation and bonuses.
- **Facility standards and image programs**: the manufacturer can require a showroom remodel, new signage, a
  certain number of service bays. Comply (expensive), negotiate, or lose bonuses and eventually the franchise.
- **Co-op advertising**: shared ad money for brand ads.
- **Warranty and recall work** paid by the manufacturer (at its labor rate; claim audits catch padding).
- **Factory rep visits**: a person who comes to the store, reviews numbers, pushes targets. Good place for events
  and dialogue.
- **Termination**: persistent failure leads to warnings, then a notice. The dealer can fight it (franchise law);
  it costs money and the relationship.

### 11.6 Used-car side of a franchise

Franchise stores also sell used cars; trade-ins on new cars become their used stock (clean, local, known history).
Later decades add **certified pre-owned** programs (manufacturer-backed warranty on inspected used cars: costs
recon, sells for more).

## 12. The region map: lots, population and rivals

### 12.1 What the map is

A second view, separate from the store map: a stylised top-down map of the metro region with roads, neighbourhoods
and every dealership. The player opens it from the dock (a new tab), and it's where the company plays out.

On the map:

- **Roads**: highways (with exits), arterials (busy commercial streets, "auto rows"), local streets. Each segment
  has a traffic count.
- **Zones**: residential (population, income, age, household type), commercial, industrial, rural. Each zone cell
  holds the people who buy cars.
- **Parcels**: lots for sale or lease, each with size (acres / tiles), frontage, the road it faces, traffic past it,
  zoning, price, and what's on it now (empty field, an old gas station to tear down, a closed dealership with a
  building already). Price follows the area (busy arterial frontage is expensive).
- **Dealerships**: yours and rivals', with brand(s), size, a reputation, and their price posture.
- **Other places**: auctions, body and transmission shops (sublet), parts warehouses, banks, the manufacturer's
  regional office, the newspaper.

### 12.2 Where customers come from: the gravity model

Each population cell produces car shoppers per month: by population, income, the market (section 5) and the
segment mix it likes (rural: pickups; young suburbs: hatchbacks then minivans; wealthy areas: premium imports).

Each shopper chooses which dealers to visit with a **gravity (Huff) model**: a store's pull is its attractiveness
divided by distance to a power.

```
pull(store, cell)  = attractiveness(store, shopper) × cluster_bonus(store) / distance(store, cell)^β
P(visit store)     = pull / Σ pull over stores the shopper would consider
attractiveness     = stock fit (does it carry what they want, in their budget)
                   × reputation × price posture × brand appeal (new-car buyers) × visibility (sign, frontage, traffic)
```

Shoppers visit one to three stores (more for big purchases). The ones that pick your store become the walk-ins the
store map already spawns: `CustomerSystem` arrivals are driven by this number instead of the flat
`baseArrivalsPerHour`. Their budgets and wanted body types come from the cells they came from. That's the
connection between the two maps.

### 12.3 Competition and auto malls

These fall out of the gravity model, with two tuned effects:

- **Same-brand dealers split the brand's buyers.** Two Kaito dealers near each other divide the Kaito shoppers in
  that area between them. Nearby same-brand competition hurts a lot (they sell the identical product, so price
  wars). Manufacturers know this and won't place a same-brand point inside your market area (section 11.1); if they
  try, you can protest.
- **Different-brand dealers close together help each other (agglomeration).** Shoppers like to cross-shop in one
  trip, so a cluster of dealers draws shoppers from farther away than any one store would. `cluster_bonus` grows
  with the number of different brands within walking or short-drive distance and the cluster's total reputation.
  This is the **auto mall** (they started appearing in the 1980s) and the classic "auto row" on a busy arterial.
  Being in one: more traffic, but more direct comparison (your prices are judged against the store next door).
- **Used-car lots** compete on price and stock fit; they cluster too, along cheap arterial frontage.
- **Rival reactions**: when you open near a rival, they respond (price cuts, ads, poaching staff), based on their
  personality (section 14).

### 12.4 Choosing a lot

When the player picks a parcel, the map shows:

- **Catchment**: shading of the cells the store would draw from, and the expected shoppers per month by segment.
- **Competition**: overlap with each nearby dealer's catchment, with same-brand overlap in red.
- **Traffic and visibility** of the frontage (feeds the store map's sign and visibility).
- **Costs**: buy or lease price, property tax, how much of the parcel is usable, what needs demolishing.
- **Franchise eligibility**: for each brand, whether this parcel is in an open point or inside an existing dealer's
  market area.

The parcel's size and shape become the store map's `lotBounds` and terrain for a new store (today the scenario
file defines them; the region generator would instead).

### 12.5 Map generation

A generated region per new game (seeded), from templates: a mid-size Midwest city, a Sun Belt boomtown (growing
fast, cheap land), a coastal metro (expensive land, import-heavy), a rural county. Hand-made content (named
roads, landmarks) can come later. The region also **changes over the decades**: suburbs grow, a new highway opens
and moves traffic (and value) away from the old auto row, downtown declines. Watching your old location lose its
traffic is the kind of long-term pressure that makes a multi-decade game interesting.

## 13. Several stores: the company layer

- **The company** owns cash, credit lines, stores, franchises, the brand name and reputation (company-wide plus
  per store). Stores have their own staff, stock and building, and send profit up to the company.
- **One store open at a time** on the store map (as decided: each store on its own map). Switch stores from the
  region map.
- **All owned stores keep simulating** while you look at another. The soak test (Build 17) puts a busy store at
  about 0.08 ms per tick, so five stores fit easily in the frame budget at 4x. Prefer running every owned store at
  full detail to writing a second "abstract store" model that disagrees with the real one. Revisit only if
  profiling says so.
- **Managers**: a general manager per store runs it when you're away, with a skill level and policies you set
  (pricing markup, trade-in policy, max auction bid, recon budget, staffing). Bad managers make visible mistakes.
- **Shared things**: move cars between stores (transport), share a recon centre (one store does recon for all),
  company-wide policies, central buying (one buyer for all stores at auctions).
- **Financing growth**: bank loans with covenants, buying land vs leasing, later investors and going public (from
  the design doc).
- **Selling a store**: sell to a rival or the manufacturer's preferred buyer, with blue sky for a franchise.

## 14. Rival dealers

*Owner request 2026-12-04, design awaiting approval: see [living-industry-design.md](living-industry-design.md).*

Rival dealers today exist only as auction bidders. In the full game each is an AI business on the region map:

- **Simulated simply** (no people walking around): stock count by segment, cash, reputation, price posture, a
  monthly sales rate from the same gravity model, auction buying to refill stock, staff quality as one number.
  Cheap enough to run 20-40 of them.
- **Personalities**: the volume discounter, the premium boutique, the truck specialist, the old family store
  (loyal customers, slow to change), the shady lot (cheap, bad reputation, may vanish), the expanding group (buys
  stores, competes for franchises).
- **Actions**: change prices, advertise, open or close stores, apply for franchises, buy and sell at auction, poach
  staff, buy out struggling dealers (including the player, if the player is struggling: a buyout offer as an
  alternative to bankruptcy).
- **Buying them out**: the player can make an offer for a rival store. Price from its profit, assets, location and
  franchises; the owner's personality decides if they accept. A struggling rival sells cheap.
- **News**: rivals' big moves appear in the news ticker ("Halden of Eastgate opens a second lot on Route 9").

## 15. History and events, 1985 onward

The **macro timeline** is content (JSON), one entry per month with real-ish values plus scripted events, with noise
added in play. It feeds the market (section 5), parts (6), rates and manufacturer behaviour. Grounded examples for
the first years (real events, used in fictional form):

| When | What | Effect in game |
| --- | --- | --- |
| 1985 | Prime rate about 10%; Japanese export limits; domestic makers fight with low-rate financing and rebates | Expensive floorplan; scarce imports sold over sticker; domestic new-car margins squeezed |
| 1985 | FTC Used Car Rule (Buyers Guide) takes effect | As Is / warranty choice on every used car |
| 1986 | Oil price collapses | Gas cheap: big cars and trucks recover; small-car premium fades |
| 1986 | Tax reform phases out the deduction for consumer loan interest; Truth in Mileage Act | Late-1986 rush to buy, then a dip; odometer fraud riskier |
| 1985-87 | Dollar falls against the yen | Import cars and parts cost more |
| 1987 | Stock market crash | Confidence dip, premium segment down |
| Late 80s | Minivans take off; leasing spreads | New segment; off-lease cars start flowing to auctions |
| 1990-91 | Recession, oil spike | Sales down, budget used cars hold, dealers fail (buyout chances) |
| 1990s | SUVs boom; history reports for buyers; the internet arrives late in the decade | New segment; hidden history gets riskier; online pricing makes customers informed |

Events that aren't macro: model recalls, a manufacturer in trouble, a strike at a plant (allocation cut), a local
plant closing (a zone's unemployment jumps), a new highway, a hail storm (parts and body work demand), a newspaper
exposé on shady dealers in the region (reputation matters more for a while).

Scenarios can start in later years (a 1995 franchise scenario) with the same timeline, so content isn't wasted.

## 16. Architecture changes

Use the current single-store architecture through the 1.0 release gate. The state split below is Phase 6 work.

### 16.1 State split

```
SimState (today: one store)          →    GameState
                                            ├─ Calendar, random, macro state
                                            ├─ RegionState: map, parcels, zones, market indices,
                                            │               parts indices, rival dealers, auctions,
                                            │               used-car pool, manufacturers
                                            ├─ CompanyState: cash, ledger, loans, franchises, reputation
                                            └─ StoreState[]: today's SimState minus the company bits
                                                             (world grid, cars, staff, recon, hours…)
```

- Systems split into **region systems** (monthly market update, rival dealers, manufacturer AI, auction schedule,
  used-pool releases) and **store systems** (today's `CustomerSystem`, `StaffSystem`, etc., run per store).
- Commands carry a `StoreId` when they act on a store. The command queue and event stream stay single, so
  determinism and replays still hold.
- After the single-lot release gate passes, start Phase 6 with a dedicated state-split
  Build. Verify existing behavior and save migration before adding region or multi-store mechanics.
- `SaveData` version bump with a migration that wraps an old save into a one-store company.

### 16.2 Cars & Procedural WorldCatalog

- `SimState.Catalog` (`WorldCatalog`, generated from `CareerSeed` and persisted in `SaveData`) holds the career's
  procedural manufacturers, engine/transmission/chassis families, model-year specs, constrained procedural quirks, and
  the store's `KnownIssues` discovery log.
- `Car` expands to carry `ModelYearSpecId`, `PartState[30]`, observed symptoms, mutable mileage (plus 5-digit rollover),
  title brand, history, recon plan, and a VIN. Cars the store owns reference it; the used-car pool and auction lots hold
  vehicles too. Saved, with a cap on the pool size.
- `MarketGuide` prices from component health, known/unknown faults, bulletproof upgrades, segment index and parts index,
  keeping its role as the single place values come from.

### 16.3 Time

- A `Calendar` service (section 3.1) converts between game days and months and years. Content rates are written per
  month or per year; systems ask the calendar.
- Monthly and yearly ticks join the existing midnight tick in `DailySystem` (or a new `CalendarSystem`).

### 16.4 Content files to add

| File | Holds |
| --- | --- |
| `nations.json`, `company_names.json`, `body_archetypes.json` | Era-indexed national engineering curves, curated name pools, body size/weight/MSRP envelopes for `WorldCatalog` |
| `parts.json`, `symptoms.json`, `quirk_templates.json`, `engineering_rules.json` | 7-system / 30-part definitions, observable symptoms, hardware-gated quirk templates, physics & cascade rules |
| `parts.json` (Phase 3 extensions) | Part categories, regional price indexes, sources (OEM/aftermarket/used/rebuilt/upgraded) |
| `segments.json` | Segment definitions and season curves |
| `timeline_1985.json` | Monthly macro values and scripted events |
| `manufacturers.json` | Manufacturers, brands, product plans, franchise terms, personalities |
| `auctions.json` | Auction types, fees by price band, schedules, rules |
| `regions/*.json` | Region templates for the map generator |
| `rivals.json` | Rival dealer personalities and name parts |

### 16.5 Performance and determinism

- Region systems run monthly or daily, never per tick, except rivals at a live auction.
- All randomness through `SimRandom` (one stream per system so adding a system doesn't change other systems'
  outcomes, which keeps balance reports stable).
- Extend the soak test to five stores plus 40 rivals when those systems exist.
- Grow `BalanceReport` alongside the released scope. For new economy layers, write a seeded assertion
  against the expected result or range before implementation. Track market swings and auction price versus
  book for single-lot 1.0. Add rival and franchise measures when those phases begin.

## 17. Phased roadmap

Each phase spans several playable Builds. See [builds.md](builds.md) for released slices. Phase 5 has started
with Buyers Guides, comebacks, and consequences for hiding known defects. Basic trims from Phase 1b are also in
the game. The immediate priority is tightening the single-lot gameplay and UI already in the game. Use the
playtest below and the [approachability plan](approachability-plan.md) to choose the next fixes before
starting another feature.

| Phase | Theme | Main pieces | Depends on |
| --- | --- | --- | --- |
| 0 | Decide foundations | Time scale (3.1), pool size, region scale; record in `decisions.md` | Owner |
| 1 | Vehicles & procedural industry (Builds 26–29) | Procedural `WorldCatalog` (1970–85 history), engineering physics, 30-part `Car`, prior-life `CarFactory`, symptoms & misdiagnosis, repair tiers & Recon Policies, lot wear, 10k-car realism audit (see [vehicle-simulation.md](vehicle-simulation.md)) | — |
| 2 | The market moves | Calendar (short months), segments, demand index, timeline 1985-87, monthly book, Market screen, news ticker, depreciation curves | 1 |
| 3 | Parts and recon | Parts categories and price index, sources and lead times, recon plan with value-add, tech specialties, sublet shops, new equipment, fix-or-wholesale | 1, 2 |
| 4 | Auctions and trade-ins | Auction types and schedule, run lists, lanes, arbitration, transport, selling at auction with reserves, private sellers, wholesalers, ACV vs allowance, customer's own number, liens | 1-3 |
| 5 | Disclosure and comebacks | Buyers Guide, store warranty plans, comebacks, the ethics layer for hidden problems and odometers | 1, 4 |
| 1b | Trims and options | Multiple trims per model year, factory options, option value and buyer preference, trim-aware guide, Wiki and factory orders (4.7) | 1, 2 |
| 4b | Auction houses | Career unlocks (8.5). Evaluate scrap yard, repo, regional and salvage individually. Collector and supercar belong to late expansion | 4; 5.4 for collector |
| 5b | Buy Here Pay Here | In-house loans (10.1): credit scores, down payments, notes, collections, repossession and resale, selling notes, Loans page; Route 9 becomes a BHPH start | 2, 4 |
| 6 | Company and region | State split refactor (alone), region map view, zones, parcels, gravity demand feeding walk-ins, simple rivals (auction rivals become them), second store, managers, transport between stores | Single-lot 1.0 gate |
| 7 | Manufacturers | Manufacturer AI, open points, applying, facility checks, new cars (invoice, holdback, rebates, allocation, model years), targets, CSI, factory rep, warranty work, franchise scenario | 6 |
| 8 | Competition depth | Rival personalities and actions, auto malls/clusters tuned, encroachment protests, buyouts both ways, region changes over time | 6, 7 |
| 9 | Service and F&I | Public service department, parts counter, F&I (lenders, credit tiers, add-ons, service contracts) | 3, 7 |
| 10 | Decades | Timeline to 2000+, new segments and eras, history reports, internet era, scenarios in later years | all |

### Single-lot 1.0 release gate

The single used lot is the complete 1.0 release target. Phases 1–5, including a scoped Buy Here Pay Here
path from 5b, must work as a standalone career. Treat the roadmap entries as candidates where their
scope goes beyond what the career needs. Keep collector and exotic auctions, public service departments,
and internet-era systems in late expansion. Design current UI, saves, and data models around current play.

1. **Play both ends of the current loop.** From the default new-career lot, buy and inspect stock, choose whether to repair
   or wholesale it, set a price, make a first sale, and restock using the proceeds. At Crossroads Auto
   (`--scenario=crossroads_mid --window=desk --seed=3`), check that a busy shift with salespeople, porters,
   repairs, and negotiations can be managed through the lot and Desk. Carry both runs across a market
   update and a save/resume. Fix stalls, opaque outcomes, and repeated busywork before adding systems.
2. **Prove the tradeoffs and recovery paths.** Play through a thin cash week, constrained bay or parking
   capacity, and a failed deal or comeback. The player can see what happened, choose a recovery action
   when one exists, and tell what it costs. At release, BHPH should also let players weigh cash today
   against installment income and default risk, with collections and repossession kept to that decision.
3. **Verify balance and get playtest sign-off.** Compare seeded runs across multiple short months. Track
   cash and equity, inventory turnover, and the costs that drive each tested choice. Assert expected
   ranges or tradeoffs before implementing an economy layer. The existing three-week career report adds
   six stalls and hires a salesperson when available. On the Build 76 baseline, all three seeds survived,
   but two lost equity by week three. Use those runs to investigate the opening cash squeeze and test the
   default opening separately. Retest affected workflows and have the owner confirm the standalone career
   feels ready to ship.

Phase 6 begins only after this gate passes. That applies to prototypes
for the region map, gravity demand, regional rival AI, multi-store managers, and the `SimState` state split.

## 18. Risks and things to watch

- **Opacity.** The biggest risk of a deep, connected sim is that the player can't tell why anything happened. Every
  phase needs its "why" UI (reasons on the card, the Market screen, the news ticker, the catchment view) built with
  the mechanic, not after.
- **Spreadsheet creep.** Each real mechanic tempts more numbers. Rule: if a number doesn't change a decision the
  player makes, or explain an outcome they see, cut it.
- **Tuning load.** Interlocking systems are hard to balance by playing. Every new economy layer starts
  with a headless `BalanceReport` assertion so tuning has a measurable target.
- **The refactor.** The state split (16.1) touches saves, every system and many tests. Do it alone, early in
  Phase 6, with no features mixed in.
- **Time scale.** Deciding short months late means retuning every rate twice. Decide in Phase 0.
- **Save compatibility.** Bump the save version when persisted state changes. Keep seeded identities and naming
  revisions reproducible for old saves. Unsupported formats receive a clear load error.
- **Scope.** The single-lot 1.0 gate gives the project a complete release before the cost of multiple stores,
  regions, and franchise systems.

## 19. Open questions for the owner

1. **Time scale**: short months (recommended), real calendar, or real calendar with skipping? How many days in a
   month?
2. **Region scale**: one metro region per game for now (recommended), or a national map from the start?
3. **Multi-store**: is running every store at full detail what you want (recommended), or do you want stores you
   aren't looking at to run as summaries?
4. **Starting scenarios**: keep the used lot as the main start and add a franchise start in Phase 7, or both from
   Phase 6?
5. **Ethics depth**: how far should shady practices go (hiding defects, odometer rollback, hidden fees, auction
   shills)? The design doc says "possible, with consequences". *Answered for hiding defects (Build 57): "Yes, with
   consequences". Odometer rollback, hidden fees and shills are still to decide.*
6. **Brands** *(Resolved)*: procedurally generated per career in `WorldCatalog` (~8–12 active + 0–2 bankrupt in 1985, with new emerging entrants arriving in later decades).
7. **Collector cars**: a late-game niche (old cars appreciating), yes or no? *Answered 2026-12-03: yes. A
   collector auction house is one of the late unlocks in section 8.5.*
8. **Real places**: a generated fictional region (recommended, no licensing worries), or loosely modelled on a real
   city?
