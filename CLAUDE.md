# Dealership Tycoon — notes for Claude

## Current handoff

The owner is playtesting (started 2026-12-04) and sends issues as they find them. Build 90 fixed the first batch:
pause, wheel over windows, middle-drag over windows, and finding cars (double-click the picture; windows stay open).
Build 91 added the parking request (take a car off sale; spaces for sale, waiting for repair or off sale).
Build 92 made every list sortable with text that fits, any number typeable, Ctrl+A in Cars and Auction, and
Space pause from a window's text boxes. Build 93 grows the auction list, applicants and shoppers with the store and
sends shoppers to a salesperson. Build 94 takes cars waiting on a repair off sale (the owner's call, reversing
Build 85) and holds new arrivals below a standard the owner sets. Build 95 adds drag-a-box selection of spaces and
cars with a right-click menu. Build 97 sizes the auction list at 125% of the lot's parking spaces (owner's rule).
Build 98 refuses auction bids once there's no parking space left for the car (owner's call);
trade-ins and factory orders are not limited.

Builds 99–104 came from a polish and balance pass the owner asked for. Bulk actions follow the list's sort order
(99); time can no longer pass while a car is on the auction block, which could crash (100); rivals now outbid the
110% starting bid about one time in five (101, `rivalBidSpread`); bulk bids and repair orders say what they cost
(102); selling at auction nets about 10% more than a dealer's offer (103, `consignmentPremium`); and a shop cleaning
counts once, where repeat visits used to stack condition (104, save v22). Builds 101 and 103 change the economy and
the owner has not played them yet.

Build 105 answers "nothing sells": shoppers look a shown car over before deciding, and the Desk's Sales floor tab
says why shoppers left today. Selling worked; the departures were instant and silent. Build 106 makes the Demolish
tab pick up its tool (it only opened a page before). Build 107 lets a room box that overlaps a room make it bigger.
Build 108 hides Fix it up once the store knows of nothing left to do (`Car.ShopChecked`, save v23). Noticed and not
changed: nightly outdoor wear recalculates condition, so a cleaning's gain lasts one night on an outdoor car.
The project is on GitHub (public, `origin`), synced on `main`.

Builds 109 and 110 answer three must-haves for the next big playtest. The premade lots were rebuilt as one
building each with For sale, Repair and Off sale spaces, and a new career has one off-sale space (`LotPlan`,
`PlayableScenarios`; layout tests drive to every space and walk into every room). Build mode's Land tab sells 8 m
strips west, north and east at $20/m² (`landCostPerTile`). The owner has not seen either on screen yet. Premade
saves keep their old layout. The starter map can't offer more than one strip north without moving the whole lot.

The owner played 109–110 on 2026-12-04 ("first impressions are good") and asked for Build 111: spaces touch unless
a lamp or decoration stands between them, and break rooms and restrooms open indoors. Showroom-floor spaces are
still spread out (offered, unanswered). On 2026-12-05, polishing while the owner was away, Builds 112–115 came from
friction in those play logs: a one-row drag can widen a room (112), the pricing buttons say what they did (113),
dragging the parking tool lays a row (114), and screens say "parking space" throughout (115). None seen on screen yet.

The owner played again on 2026-12-05 and reported two things: restrooms far too big, and Land strips missing after
reopening Build. Build 116 makes every premade restroom 3×3 in a corner of an L-shaped break room, and 117 re-arms
the Land tool on reopening. The same day, while the owner was out, 118 keeps room names inside odd-shaped rooms, 119
asks before a demolish drag removes more than twenty things, and 120 adds a search box to the auction list. The
owner wants men's and women's restrooms (stalls and urinals) later; one unisex restroom is right for testing.

Later on 2026-12-05 the owner asked for three things: a way back into the shop after an inspection, typed asking
prices (Build 122) and starting lots with one car of each body style (Build 123). They then approved six buyer
demographics in place of the 18 market segments ([design](docs/market-segments-design.md)): Builds 124–126 sort cars
and shoppers into Commuter, Family, Premium, Sport, Utility and Off-road (save v24), and a new career starts with a
commuter car, a family car and a work truck. Used-car supply is weighted so family cars turn up, and Build 127 gives
family and premium shoppers bigger budgets (owner's call). The owner has not played any of this. Muscle, GT and the
rest wait for new body styles (coupe first). Build 128 sends shoppers to the cars of their kind first.

Build 129 is the first part of Buy Here Pay Here ([plan](docs/bhph-design.md), approved 2026-12-05): a Store loans page
under Money, extra loan shoppers, six payments, automatic repossession (save v25). Rules in `Systems/StoreLoans.cs`.
Not yet played by the owner. Measured: sales are limited by cars in stock, so lending earns more mainly through
price and finance charge, and sells more only if the owner also buys more. Next in the plan: choices for late
loans, then selling loans, then Route 9 as a lending lot. Check it with
`--scenario=route9_early --window=finances "--money-page=Store loans" --preview=loans`. Build 130 fixed what a later check found,
including repossessed cars showing new damage as already known. Build 131 shows who can meet the loan
terms and caps the down payment at 40%. Build 132 puts Open car and Open Money
buttons on bad-news notices.

Builds 133–135 answer the owner's second playtest (2026-12-06): 0% down is allowed, every store-wide rule lives in a
new Policies window (P), and the Desk's trading history and Money's Store loans page show details for the selected
row, with the loan behind a sale or payment (`CarDisposal.LoanId`). Not seen on screen.

Build 136 (the owner approved it on 2026-12-06): repossessions take a tow company's $300 and 2 days, or a one-off $3,000
tow truck makes them $50 and same-day; cars can come back wrecked (`StoreLoans.RoughHandling`); the Store loans page can
filter to loans being watched. Not seen on screen.

The owner played 129–136 on 2026-12-06 and sent a long list. Build 137 shows staff skills, traits and specialty in
green, yellow and red, always visible. Build 138 splits Policies into tabs, adds trade-in terms (offer percentage,
default handling, cars to turn down) and moves the sandbox switch to Settings; the Desk's tabs now match the dock.
Not yet built, proposed in [ui-overhaul-design.md](docs/ui-overhaul-design.md): the tow truck as a vehicle you own and
repair, a redesigned Desk, and staff experience and separate skills. None seen on screen.

Build 139 (committed f8fc292, not pushed; the owner asked for Software-Inc-style spreadsheets): Shift-click column titles to
sort by several columns, right-click a title to show or hide columns (`ColumnChooser`, saved in user://columns.cfg),
new `ListSorter` with several keys; the Cars and Auction lists use them (extra columns Condition, Miles, Days, Cost,
Worth, Buyers, Body). Headless runs of both windows are clean; the multi-sort was not exercised interactively. Possible
next: the same chooser on Staff, Recon and the loans list.

Build 140 puts articles first in the World Wiki, with global search and a hideable left database. The database
keeps its filters and selection. Articles use linked tables for comparable data, and vehicle pages use the shared
`CarArt` renderer. Individual cars show their paint, while model and trim articles use a neutral color. The owner
wants Airport CEO-style employee and customer profile portraits in a future iteration. This build changes UI only.

Build 141 adds a mixed-trim factory order (up to 20 cars, with an all-or-nothing cash, credit, and parking check)
and one optional two-year manufacturer agreement. The franchise enables factory purchases in used-lot scenarios,
restricts direct factory orders to the signed brand, and gives 4% off the usual invoice before rounding.
Open Factory & franchises from Cars. Save format 26 records the maker and end day.

Build 142 follows the owner's reaffirmed single-lot release target. The Desk offers a recovery action when there
are no cars for shoppers: set up For Sale parking, review stock already owned, or open the auction with its
current availability and the remaining car loan shown. The default-lot baseline finished ahead in 11 of 12 seeds
over 24 days, and all three Crossroads seeds gained equity over their first short month. The release gate is
still the end-to-end single-store career in the full game plan.

Build 143 adds a cash recovery suggestion to Money when the seven-day forecast is short. The quote separates
cash freed after the floorplan from sale profit. The seeded starter and Crossroads regression crosses a market
update, restores stock and the book from a serialized save, tests the quoted dealer sale, and trades again.

Build 144 lets the owner order unstarted work in Repairs with Move to front. The shop consumes the existing
saved queue in order, and prioritizing a car preserves assigned lifts. The Repairs list follows that queue,
shows when ordered parts are due, and exposes Take out of line on individual waiting cars.

Build 145 fixes typed counteroffers and trade allowances. Clicking the action applies the edited amount
before issuing its command, through the same submission method as Enter.

Build 146 adds Money → Comebacks, backed by the existing saved WorldHistory journal. Paid and refused
claims, fines, and suspensions record the public outcome when it happens. Notifications open the history.
Pending faults stay hidden. The current goodwill rules and save version 26 still apply.

Build 155 adds Desk queue alerts and direct links for stalled repair shops (missing bay or mechanic), overdue
store loans, arbitrable auction buys, and suspended licences, routes hiring shortcuts straight to Staff
candidates with return-trail support, and fixes Auction column muting after column reordering (UI only).

Build 156 protects consigned cars from single and bulk sticker repricing, adds a direct Take back from auction
button and keeps Choose repairs accessible on arbitrable cars in Car details, clarifies owned-car cash and
unencumbered trade-in text in the Deal screen, completes Back-to return trails across Staff, Market, Factory,
Money, and Deal links, and adds direct open buttons to actionable HUD notifications.

Build 157 surfaces auction arbitration alerts and Return it to the auction actions directly in Repairs when
inspecting an eligible auction buy, fixes Store loans deep-linking past active filters, due-today labels, and
repossessed-car links back to Cars/Money, and filters CarLayer rendering and price tags by the viewed floor.
Build 158 (Save v31) moves staff skills to a 0–100 scale with role sub-skills (`SellingSkill`,
`NegotiationSkill`, `DiagnosticsSkill`, `RepairSkill`, `DrivingSkill`), adds role-scoped high-impact traits in
`game/data/traits.json`, hides un-interviewed applicant exact skills/2nd trait behind a resume range until
`InterviewCandidateCommand` runs, and grows skills from completed sales, repairs, and lot moves. Build 159 (Save v32) turns the store tow truck into a real `IsServiceVehicle` `Car` purchasable in rough (`$1,800`) or good (`$3,600`) shape, parkable/inspectable/repairable/sellable in `Cars` & `Repairs`, driven by porters on same-day repossessions with fallback to a hired tow company when broken down. Build 160 (Save v33) adds business credit scores (300–850) dynamically driving floorplan limits and prime+spread APRs, construction/expansion/working-capital bank loans (`BankLoans`, **Money → Credit & bank loans**), FICO-style customer credit scores across cash and BHPH buyers, and true Game Over bankruptcy halting operations and wages. Build 161 (Save v34) builds an interconnected `PeopleDirectory` (`PeopleRegistry` + `Car.TitleHistory`) tracking age, birth year, occupation, hometown, annual income, credit score, returning local buyers, and full bidirectional car ownership histories in **World Wiki → People directory** (`person:<id>`), `car:<id>`, `DealWindow`, `StaffWindow`, and `Store loans`.

Build 182 (UI only) warns in Staff candidates when a mechanic has no repair bay or a porter has little to move; a scripted
playthrough (`PlaythroughReport`, `PLAYTHROUGH=1`) showed them costing $1k to $7k over 48 days on the starter lot, where three
parking spaces limit the lot (with three more spaces a salesperson doubles profit). Buying to shoppers' budgets and buying at random end level; neither dominates.

Build 154 adds direct policy, market, and loan links with return trails across Cars, Repairs, Money, Policies,
Factory & franchises, unlock intro cards, and loan notifications (UI only; no sim or save changes).

Build 153 adds column resizing across multi-column lists, saved column widths and order in Cars and Auction,
vehicle name wrapping across car tables, and routes kept trade-ins through the Buying condition threshold
with a hold for known problems (save format 30; v29 loads cleanly). SpinBox fields accept exact whole values
and commit reliably across tab switches, dropdowns, buttons, and window closes.

Build 152 reports cleaning separately from repairs and keeps the completed repair count across shifts and saves.
The completion notification opens that car. Save format 29 adds counters for older cars without modern repair plans.

Build 151 gives Repairs and Cars the same repair wait reasons. Repairs counts free working lifts and links to
Build or Staff when a queued job needs a bay or mechanic. Save format stays 28.

Build 150 keeps today's and the last seven days' shopper departure reasons in Desk → Sales floor. Auction
shortcuts follow the chosen period. Save format 28 keeps the counts; older saves start with no counts.

Build 149 adds a cash sale and store loan comparison in Policies → Store loans. Pick a car currently on
sale to see the payoff, cash at signing, scheduled installments, and default risk at your current terms.

Build 148 keeps the high bid binding while the auction is live. Finish the live sale before saving or
making dealership changes while you lead. Let the sale finish settles existing bids immediately.

Build 147 shows loan and cash fee quotes on the Auction screen. A car bought at auction includes its
buyer fee in invested cost, preserves hammer price for loan and arbitration, and records the arbitration fee
in the return result. Save format 27 stores new per-car fees. Older records keep their saved purchase costs.

Waiting for the owner: approval of [the living-industry design](docs/living-industry-design.md) (rivals and
manufacturers with real books, charts, car history and VINs; nothing built), and a design for clearer staff stats
and interviews that reveal what is hidden until you do one.

Build 89 lights the premade lots' parking and Build 88 raises a repaired car's price (both owner's calls). Build 87 says plainly that a bankrupt store gets no more shoppers. Builds 82–84 came from headless balancing and playtest passes. The specialist text now says nothing outside
their repair area gets checked (82). The Desk flags used cars priced more than 12% over the guide and can
reprice them in bulk (83). A car still waiting for a mechanic can be taken out of the repair line (84), and
waiting cars stayed on sale until a mechanic reached them (85, since reversed by 94). Auction bid fields start at
110% of the dealer price, because a limit at 100% mostly won the cars others passed on (86, owner's call).
Random-action soak runs and random UI clicking found no crashes.

Open balance questions for the owner, measured but deliberately unchanged:
- Since Build 88 a repaired car's price follows it. Mechanics now pay at Crossroads (+$21k over 96 days with
  recommended repairs) and about break even at Route 9. Fixing every car is no better than none at Route 9.
- The guide values a factory-new car a few percent above its MSRP, so "price at guide" marks new cars up past
  sticker. Factory ordering itself is profitable and sells quickly at MSRP.
- Late-game stores that keep prices current pile up millions with nothing to spend it on.
- Under the default $250 As Is goodwill limit the store still pays for most shock and exhaust comebacks.
- Opening hours cannot be changed in the UI. If they ever can, wages need to scale with them: 8–21 daily earned
  $22k–$41k more over 96 days at no extra cost.

For the single-lot 1.0 gate, Buy Here Pay Here (Phase 5b, plan section 10.1) is partly built, and the gate still
needs the owner's own playtest sign-off.

A one-change-at-a-time comparison found asking 8% over guide, disclosing problems and taking trade-ins clearly
worthwhile. Warranty against As Is and the goodwill limit were close to even.

Build 81 fixes repair pricing. Specialist quotes price one estimate for a broad known symptom
unless a part is diagnosed (hidden faults stay out), and in-house estimates charge parts only because
the mechanic is already on payroll (`DiagnosticEngine.EstimateItem(includeLabor:)`). Outside repairs
complete the "Fix up a car" goal. Starter careers that build an early bay no longer lose money, but
outsourcing still beats a bay at 12 spaces in most seeds; the bay roughly breaks even at 24.

Build 80 adds a seven-day bills estimate in Money, a positive-cash warning in the HUD and Desk, and
cash after loan payoff in dealer-sale confirmations. Salespeople now honor the owner's posted
markdown below cost. The weakest stressed Route 9 run improved with selective markdowns, but
another seed did better holding its prices.

Build 78 fixes repairs that restarted every evening. Remaining inspection, repair and cleaning time
survives closing and loading (save v18). New stores review estimates over 25% of guide retail, and the
car card compares repairing with selling to a customer without repairs or taking a dealer offer.

Build 77 tunes the single-store economy. Larger premade lots draw more shoppers and higher budgets,
stock above 24 cars continues to increase visits with diminishing returns, and base daily loan interest
is 0.22%. `ScenarioEconomyBalanceReport` covers the three-space starter, idle premade lots, and four
months of restocking Regional. Build 76 fixes the orphaned deal when a salesperson is dismissed.

- **Dealership Desk** is clickable beside Live and Build, or opens with O. It has an owner action queue,
  seven-day trading history, and a Sales floor tab showing what car each shopper is after, their progress,
  and assigned salesperson. The Desk can locate people or open an active negotiation. Repairs retains K.
- **Sales floor** behavior lives in `Systems/SalesWork.cs` and `Systems/CustomerSystem.cs` under the sim.
  Available salespeople prioritize shoppers already waiting, then approach browsers and show reachable
  ground-floor stock that matches their request and price range. Customers can turn down a car and resume
  browsing. Greeting and showing state is live-only. `StaffSystem.WalkSpeed` sets walking pace separately
  from work speed. Porters with queued moves can take their next job from the last drop-off.
- **Current UI foundations** include lower-right resize grips, saved display scale and resolution, and
  automatic advancement to the next opening once a closed lot is clear. Pause and Build stop time.
  Active overnight systems still tick, including the 2 a.m. theft check.

For the next playtest, use Crossroads Auto (`--scenario=crossroads_mid --window=desk --seed=3`) to check
whether greetings, handoffs, and batch porter moves are easy to follow during a busy shift (as of Build 244 / Save v52,
recent additions include Regional walk-in tuning at `0.60` plus 1–6 year balance reports in [docs/regional-balance.md](docs/regional-balance.md) [Builds 182–188], simplified bank loans and Analytics/Wiki table auto-fit, multi-pick, sorting, and TSV export [Builds 189–195], deep repair shop and opt-in inventory automation — queue ordering, finish forecasts, mechanic reservations & labor balancing, per-part method comparison with comeback risk, budget-fit approvals, automatic used markdowns & dealer sales with min display floor and protections, auction batch reserves/criteria/skip-reason picks, automatic parts orders with 7-day demand history, Money 7-day upcoming bills forecast, and Wiki automation history [Builds 196–224, Save v42–v49], adjustable staff discount limit `0–50%` (default `8%`) with rounded floor display [Build 225, Save v50], narrow split-pane wrapping & divider stops, Staff selected payroll & applicant previews with `MultiPick` anchor resets, `Back` selection/sort/scroll restoration, and loan-action filter clearing with borrower/financial confirmation dialogs [Builds 226–228], removing the redundant `Midnight review` sub-screen from `Your cars` [Build 229], high-contrast custom `CheckBox` theme icons and states [Build 230], porters automatically moving overflow cars from `OffSale`/`ServiceQueue` into open `Display` spaces (oldest first, chaining moves, marking manual `OffSale` moves owner-held, and requeuing moves if a porter is fired while walking) [Build 231], the Dealership Desk overhaul (4-card health-coded KPI strip, 3-tier urgency badges/sorting/colors, color-coded Sales floor mood & progress) plus plain-English `"Auto dealer sale"` / `"Auto price cut"` automation labels [Build 232], vertical resizing via `Ui.VerticalSplit` and `Ui.VerticalResizeGrip` across Trading history, Money (Store loans, Comebacks, Upcoming bills), and Analytics charts/tables [Build 233], fixing the initial `Selling` tab highlight in Store policies [Build 234], and smoothing closed-hours midnight rollover, adding restroom/break-room hiring warnings in `Staff`, and having idle porters warm up parked cars unstarted for 10+ days [Build 235], and unlocking specialist auction houses — **Scrap yard**, **Repo**, and **Salvage** — with distinct vehicle/condition/title/rival/fee/arbitration profiles, achievement-based unlocks, locked-house progress UI, intro cards, and `Salvage` `-22%` book discount [Build 236, Save v51], and walk-in private sellers with staff appraisal, competing rival offers, outright cash haggling, `Keep`/`Keep & fix up`/`Sell to a dealer` plans, `PrivateOfferWindow`, and Desk/`DealsTray`/`PeopleLayer` integration [Build 237, Save v51], and fixing bottom dock tabs so clicking any open window's underlined tab closes it reliably without flashing or z-order stealing [Build 238], and replacing the Staff dropdown with `Your employees` / `People you can hire` sub-tabs matching Store policies [Build 239], and initial playtest release polish: live repair policy updates skipping `ManuallyEdited` parts, compact bordered repair choice cards in `ReconWindow`, monthly `autosave`, safe exit confirmations, `Load game` / `Open logs folder` in `GameMenuWindow`, FrontEnd build tag & tips, updated Controls/Glossary, and walk-in seller doorbell audio [Build 240, Save v52], and a full save file management system with list/metadata/load/rename/delete/open-folder in both `SaveWindow` and `FrontEnd` [Build 241, Save v52], and save-and-exit / exit-without-saving dialogs, enforced single-source `GameVersion` + drift test, placeholder icon/dark boot splash, and `tools/package.ps1` Windows `.exe` packaging prep [Build 242, Save v52], and fixing the New Game tutorial so it starts at Goal 1 of 6 (`Sell a car for a profit`) with a live `Resume time` / `Open deal` / `Sales floor` button and completes `Buy a car to restock` on real purchases [Build 243, Save v52], and overhauling the tutorial into a guided 8-step walkthrough (`CheckStock` → `SellForProfit` → `AddParking` → `BuyThree` → `HireSalesperson` → `BreakRoom` → `FixOne` → `ProfitTarget`) with a **New Game** enable/disable checkbox, in-game **Skip** confirmation (leaving career unlocks intact), and legacy save compatibility [Build 244, Save v52]). Earlier systems remain live: paper-styled **Lot Window Sheets** & reconstructed **Original Factory Monroney Stickers** [Build 181], viewport-safe window auto-fit, structured diagnostic logging & `tools/analyze_log.py` [Builds 177–180], `Policies → Marketing` campaigns, parallel 6-district city & 240-citizen demographics (`CitySystem`), ISO 3779 VINs, unrounded odometers, owner crash/mileage history, **Analytics & Reports** [`Y`], interviewed 0–100 staff skills, owned tow trucks, business credit & bank loans, FICO-style customer credit, predatory Store-loan APR mechanics, and interconnected `person:<id>` / `car:<id>` Wiki dossiers. For a quick
headless UI check with a negotiation already in progress, use `--demo --preview=deal --window=desk --seed=3`.
The immediate priority is to polish the existing single-lot gameplay and UI. Use the
[single-lot 1.0 gate](docs/full-game-plan.md#single-lot-10-release-gate) and playtest feedback to choose the
next Build. New features need a one-sentence player decision, and new economy layers start with a seeded
`BalanceReport` assertion. Phase 6 and its state split wait for the gate. Keep Godot
headless unless the owner explicitly requests a visible run.

## Working conventions

- Godot 4.7.2 .NET + C#. Sim in `src/DealershipTycoon.Sim` must never reference Godot (a test enforces it).
  Presentation in `game/scripts`. Content in `game/data/*.json`. Read `docs/architecture.md` first.
  All sim domain types must satisfy `tests/DealershipTycoon.Sim.Tests/ArchitectureTests.cs` (`internal set`,
  `IReadOnly*` collections, IDs-only cross-entity links, no `System.Random`, complete `SaveMapper` coverage).
  The long-term plan (market, auctions, parts, franchises, region map, several stores) is `docs/full-game-plan.md`,
  and the Phase 1 procedural vehicle & industry simulation spec (Builds 26–29) is `docs/vehicle-simulation.md`.
- State changes go through `ISimCommand`; the sim reports through `SimEvent`s. Saved state lives in `SimState`
  and must be mapped in `Save/SaveMapper*.cs`. People, deals and vehicles are live-only.
- Work is tracked as numbered **Builds** (see `docs/builds.md`). Bump `GameVersion.Build` in `src/DealershipTycoon.Sim/Core/GameVersion.cs` and `config/version` in `game/project.godot` on every Build (`ArchitectureTests` enforces parity with `docs/builds.md`). Commit at the end of each Build with the
  title "Build N: ..." and push to `origin/main` once verified (owner's rule, 2026-12-08).
- Package Windows playtest `.exe` builds with `powershell -ExecutionPolicy Bypass -File tools/package.ps1` (`-CheckOnly` for preflight, `-InstallTemplates` to download/verify Godot 4.7.2 .NET export templates).
- Verify with `./tools/dev.ps1 check` (build, tests, headless demo run), plus the headless UI audits
  `powershell -ExecutionPolicy Bypass -File tools/ui_audit.ps1` and
  `powershell -ExecutionPolicy Bypass -File tools/ui_audit.ps1 -Shop` (runs isolated temp `APPDATA` under `build/ui-audit/`).
  Keep all Godot runs headless while
  working unless the owner explicitly asks for a visible window at that time. This includes video and screenshot
  capture. For a focused check, use the console executable with `--headless --path game --quit-after 900 --`
  and add `--demo`, `--scenario=...`, `--window=...`, or `--seed=...`. `DemoSetup` builds the demo store.
- For the current UI patterns and priorities, read `docs/approachability-plan.md`. Keep primary actions visible,
  use the shared context menu for secondary actions, and preserve the originating view on cross-screen links.
- `BalanceReport` tests print tuning numbers: `dotnet test --filter BalanceReport --logger "console;verbosity=detailed"`.
- Godot C# gotchas: `using FileAccess = Godot.FileAccess;` where System.IO is also in scope; enum names like
  `LayoutPresetMode.Minsize`; use `SetAnchorsAndOffsetsPreset` (plain `SetAnchorsPreset` keeps the old rect);
  don't name a namespace `World`. One "2 ObjectDB instances leaked" warning at exit comes from the looping ambient sound.
- Append to docs with the Edit tool, not PowerShell `Add-Content` (it writes ANSI and breaks UTF-8).
