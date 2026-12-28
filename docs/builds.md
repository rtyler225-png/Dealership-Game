# Builds

Each Build is one committed step. Newest last.

## Build 1 — Project scaffold

- Godot 4.7.2 C# project in `game/`, sim library in `src/`, xUnit tests in `tests/`, one solution.
- Sim core: fixed-tick clock (1985 calendar, open hours, closed-hours fast-forward), seeded random,
  command queue, event stream, multi-floor world grid, coordinate types (tiles, edges, rotations).
- Content: JSON data for floors, 15 objects, 5 room types, 12 fictional car models across 4 brands
  and 3 body types, 4 traits, 3 roles, balance numbers and the 1985 used-lot scenario. Strict
  validation with all errors reported at once.
- Saves: versioned JSON, run-length-encoded floors, F5/F9 quicksave and quickload.
- Presentation: map renderer, tile hover, camera (WASD, edge pan, middle drag, 3 zoom levels),
  HUD with date, time, open/closed, pause/1x/2x/4x, floor buttons, Play/Build toggle, toasts, F3 debug overlay.
- Tooling: `tools/dev.ps1` (editor, run, test, check, shot).

## Build 2 — Build mode

- Walls, doors and windows on tile edges (drag a line or a whole room outline; doors and windows fit into walls).
- Floor painting (paving outside, interior floors inside), 15 objects with rotation, 3x6 parking stalls.
- Rooms are detected from enclosing walls and named by what's inside (showroom, sales office, break room,
  restroom, recon bay). Indoor objects need a room; outdoor ones must stay outside.
- Everything costs cash from a ledger; demolish refunds 50%. Sandbox rule skips spending.
- Build catalog along the bottom, live green/red preview with cost or the reason it can't be built.
- Saves now include walls, objects, stalls, cash and the ledger (save format 2; format 1 saves are refused).
- Starting cash raised to $40,000 so a small showroom and lot fit the budget.
- Developer flags: run with `-- --demo` for a ready-made lot, `-- --fast` to start at 4x.

## Build 3 — Cars, auction and floorplan

- Cars: model, year, mileage, condition, paint, hidden defects (`defects.json`), cost, days in stock, sticker.
  Generated plausibly for 1985 (popular models more common, most 2 to 6 years old, wear and defects by age,
  miles and reliability).
- Market guide: retail and wholesale "book" values from model, age, mileage, condition and known defects.
- Weekly auction (new list every Monday, 12 cars): grade and announced issues only; one sealed top bid per
  car; win at one step over the other bidders. Cars are bought on the floorplan; the buyer fee is cash.
- Floorplan: interest every midnight on what's owed per car, 10% curtailment after 45 days, payoff on sale.
  Daily upkeep (rent, power, lights). 30 straight days of negative cash ends a career game.
- Cars park themselves on the most visible free stall (near the road, lit, or in a showroom); click a car for its
  card (all numbers, known issues, sticker +/- and "at guide", wholesale), drag it to another stall to move it.
- Inventory list (I) with sorting and "price everything at guide + x%", auction screen (U), toasts for wins,
  losses, aged cars and cash trouble.
- Tuning: game-time is compressed, so carrying cost is 0.3%/day, aged flag at 30 days, curtailment at 45 days
  (the design doc's 60/90 days would never come up in a 30-minute playtest).

## Build 4 — Customers and sales

- A* pathfinding for walking (walls and windows block, doors don't, objects block) and driving (pavement only).
- Customers walk in from the street during open hours. Arrival rate rises with stock on the lot, the sign,
  fair prices, lights after 5 pm and reputation.
- Each has a budget, maybe a wanted body type, patience and a haggling style. They browse 3 to 6 cars
  (high-visibility stalls and the body type they want get noticed first), judge each against budget and
  guide value, and think out loud: "Too pricey for me", "I need a sedan, not a hatchback", "Love that red pickup!".
- With no salesperson on staff the owner sells at sticker, and half of would-be buyers give up because nobody's
  around. Sold cars are driven away to the road; the floorplan is paid off from the sale.
- Reputation (saved) goes up with sales and down with walkouts.
- People are drawn as colored circles with thought bubbles; F3 shows walk-ins per hour and reputation.
- `BalanceReport` test prints visits, sales and profit by markup for tuning
  (`dotnet test --filter BalanceReport --logger "console;verbosity=detailed"`).
- Customers and moving cars are not saved: a loaded game starts with an empty lot.

## Build 5 — Staff

- Hiring screen (H): six candidates a week (at least one per role) with skill, 1 to 2 traits and a daily wage;
  hire and let go. Wages are paid for each open day.
- Everyone clocks in at opening and goes home after closing. Energy, hunger and bladder drop during the shift;
  staff use the restroom (toilet), break room (table, coffee machine) when they exist. Unmet needs slow them,
  hurt sales, show up as complaints, and three bad days in a row means they quit.
- Salespeople pick up waiting customers, talk, take the car out on a test drive (where hidden defects can surface
  and cut what the customer will pay), negotiate (skill, Closer, mood and haggling style decide the price, never
  below the max discount or the car's cost) and sign at the sales office desk (or at the car, with a worse close rate).
  People Person salespeople make customers wait longer; Honest ones raise reputation on each sale.
- Porters walk to the car and drive it to its new stall along paved paths. Without a porter, moves are instant.
- Recon (car card "Send to recon"): needs a recon bay (lift + toolbox) and a recon tech. The tech inspects
  (finding hidden defects), repairs known ones (parts cost), details (+condition), and the car returns to its stall.
- Cars waiting off-site are delivered as soon as a stall frees up.
- The demo dealership moved into the sim (`DealershipTycoon.Sim.Dev.DemoSetup`) so a test runs it for a week.
- Developer flags: `--debug` (overlay on), `--no-edge-pan`.

## Build 6 — Finances, theft, menu and onboarding

- Finances screen (F): cash in and out by category for this month and last, cars sold/wholesaled/stolen with
  gross profit and days in stock, recent transactions, and store policies (trade-ins, sandbox).
- Sandbox toggle: unlimited cash and no bankruptcy; the save is marked as a sandbox game.
- The theft event: at 2 a.m. a car may be stolen from a dark outdoor stall (light poles cut the risk to a fifth,
  showroom cars are safe). Insurance clears the floorplan; the store loses the car and a $500 deductible.
- Game menu (Esc or Menu): quicksave, quickload, new game, new game with the demo store, quit, key help.
- Getting-started checklist that ticks itself off: stalls, auction, car card, first sale, a salesperson, the back office.
- Placeholder audio synthesized in code: cash register on each sale, chimes and buzzes for good and bad news,
  quiet road traffic.

## Build 7 — Player negotiation and trade-ins

- When a salesperson sits down to negotiate, the deal appears in "Deals on the table" (bottom left). Take over
  to open the deal screen: the customer's offer, their mood, round x of 3 to 4, the sticker, guide and what you've
  put into the car, and your profit at their offer. Counter, accept or walk away. Customers come up part of the
  way each round toward a hidden limit, and walk when the rounds run out or you push too hard. The salesperson
  waits while you negotiate.
- About a third of buyers bring a trade-in. The salesperson's skill decides how many of its problems are spotted;
  the store offers 95% of book wholesale. Take it or turn it down on the deal screen; Finances has a store policy
  for deals you don't handle (turning trades down loses some buyers). Trade-ins are owned outright, not floored.
- Developer flag: `--take-first-deal` pauses and opens the first deal.

## Build 8 — Playtest docs and checks

- README rewritten as a how-to-play guide with all controls and developer flags.
- Architecture notes on system order and what is saved versus live; decisions log covers the tuning and
  scope calls made while building the prototype.
- Balance report for the demo store over two weeks; a test saves a busy store mid-day, loads it and keeps trading.
- `dev.ps1 check` runs the demo store headless and treats Godot's stderr warnings as text.

## Build 9 — Launcher

- `Play Dealership Tycoon.bat` in the project folder builds and starts the game; double-click to play, or pass
  developer flags from a command prompt. Uses `GODOT` if set, otherwise the copy in `.tools/`.
- Batch files are kept with Windows line endings in git.

## Build 10 — Tab for Build mode

- Tab toggles Build mode (B still works). It's caught before the UI so focus navigation can't swallow it;
  typing in a number box still gets the key. On-screen hints, tooltip and README say Tab.
- Developer flag: `--build` starts in Build mode.

## Build 11 — Build menu

- New build menu along the bottom: a header (BUILD MODE, game paused, what the current tool does, cash,
  Done), highlighted category tabs, and cards with a drawn preview, name and price (red if you can't afford it).
- Tabs are Lot (paving, stalls, sign, lights), Walls & Doors, Floors, one tab per room (named after the room),
  Decor and Demolish.
- An info panel explains the hovered or picked item. With nothing picked on a room tab, it says what the room
  does, what it needs inside, and whether you already have one.
- Objects and rooms have a `description` in `objects.json` / `rooms.json` (a test checks none are missing).
- Build mode pauses the game; leaving it resumes at the speed you had. The bottom-right button reads
  Build / Done.
- Q and E go up and down a floor (Page Up / Page Down still work).
- The getting-started checklist moved to the top left, clear of the build menu.
- Developer flag: `--build=N` opens Build mode on tab N (0 = Lot).

## Build 12 — Merge with the Gemini Edition (part 1)

- The Gemini Edition (a separate build of the same design doc) is being merged into this repo; this repo is the
  base. Plan, what's ported and what's left: [merge-from-gemini.md](merge-from-gemini.md).
- Rooms tab: drag a box to get the floor, walls all around and a door in one go (Office, Showroom, Garage,
  Back Room). All or nothing; R turns the door to another side. The preview shows the walls and the door.
- A new career starts with a free office trailer (a working sales office), three stalls and a light pole.
- Demolish on an empty tile takes up the floor (half its cost back), back to the ground the map started with.
- Developer flag: `--empty-lot` starts a new game without the starter lot.

## Build 13 — Drag to demolish (from Gemini)

- Demolish is now a drag tool. A click still removes one thing (object, stall, wall piece, or the floor of an
  empty tile). Dragging a box clears everything in it: objects and empty stalls touching it, walls, doors and
  windows on or inside its outline, and the built floor on tiles left empty. Stalls with a car on them stay.
- The preview shows the box, every wall that will come down and the total refund (half of what it all cost).

## Build 14 — Gemini's look

- Map palette in `game/data/visual_theme.json` (renderer only; falls back to the content's placeholder colors):
  Gemini's floor, wall, door and window colors, object colors by category, room tints per room type, role colors.
- Map drawing restyled after the Gemini Edition: tinted rooms with name pills, yellow stall lines (gold with a
  glow inside a showroom), shaded objects with short labels, lamp posts, potted plants and two-post lifts drawn
  as shapes, a curb line and dashed yellow center line on the road.
- Cars: drop shadow, glass, roof panel, headlights and taillights; price tags are pills that turn amber when a
  car is aged and red when its curtailment is due.
- People: Gemini's role colors (blue salespeople, orange porters, red recon techs, purple customers), shadows and rings.
- Passing traffic on the road (decoration; moves with game speed, stops when paused).
- Night: the map darkens from 6:30 pm to 8 am with a warm glow under each light pole (the same 9 m reach the sim
  uses for visibility and theft, now `Simulation.LightPoleRadius`).
- UI theme: slate panels with border and shadow, bordered buttons with amber hover and press, styled inputs,
  progress bars and separators.
- Camera: four zoom levels (0.5, 0.75, 1.25, 2); starts at 0.75.

## Build 15 — Visibility heatmap (from Gemini)

- V (or the Heatmap button) colors every lot tile by how easily customers would notice a car parked there
  (blue = hidden, amber = fair, green = best), rings each light pole's reach and shows each stall's score.
- It uses the sim's own formula: `Simulation.VisibilityAt`, which `StallVisibility` now calls, so the map shows
  exactly what customers react to (a test checks they agree).
- Passing traffic keeps one speed per lane with even spacing, so cars never drive through each other.
- Developer flag: `--heatmap`.

## Build 16 — Car pictures and the recon screen (from Gemini)

- The car card shows a side view of the car in its paint color: a three-box sedan, a hatchback with a sloped
  rear, or a pickup with cab and bed, with chrome bumpers and wheels.
- Recon screen (Recon button or K): every car in the recon queue with its tech, the current step (inspecting,
  fixing a named problem and how many are left, detailing) and a live progress bar, or why it's waiting
  (opening time, a free lift, no bay, no tech). Rows update in place, so nothing flickers.
- Sim: `Simulation.ReconStatuses()` and `StaffMind.TaskStarted` (live only, not saved).

## Build 17 — Trade-in choices and the soak test (from Gemini)

- A trade-in can now be declined, kept, kept and sent straight to recon, or wholesaled on the spot. The deal
  screen has a button for each and says what it means (for wholesale: what the wholesaler pays against the
  allowance). "Keep + recon" needs a recon bay and a tech. Deals you don't handle still follow the store policy.
- `WholesaleCarCommand` and the trade-in flip share `Simulation.WholesaleNow`.
- Soak test: a lot with 60 cars, 15 staff and 40 customers at 4x runs about 0.08 ms per tick (about 0.1 ms of a
  16.6 ms frame); the test fails above 2 ms per tick.
- The merge with the Gemini Edition is complete: everything on the list in `merge-from-gemini.md` is ported.

## Build 18 — Live auction

- The one sealed bid is replaced by live bidding (playtest: "you just guess a number"). Pick a car and bid live:
  two to four named rival dealers, each with a hidden limit (their own estimate of the car) and nerve. The price
  climbs in steps ($25 to $250 by price), the auctioneer calls going once, going twice, sold.
- Tells: each rival shows eager, thinking, hesitating or out. Near their limit they hesitate, sometimes long
  enough to miss the hammer. A jump bid (three steps) can make low-nerve dealers fold below their limit.
- Inspect a lot first ($60 cash): each problem the auction didn't announce is found 80% of the time, and the
  other dealers don't know it, so you can avoid the winner's curse.
- The old sealed bid stays as an absentee max bid. The game pauses while you're at the auction.
- Keys at the auction: Space or Enter bids, J jumps, X drops out; Enter (or double-click) on a car bids live.
- Sim: `Simulation.Auction.cs` (live sale, run in quarter-second beats by commands, so it replays exactly),
  `AuctionRival`, `AuctionRun`, `InspectLotCommand`; lots save their rivals (older saves get one rival).
- Balance: staff quit after 5 bad days (was 3) with a nightly warning naming the missing room; the starter trailer
  has a washroom; hunger drops 8/h (was 9). Balance reports for auction strategies and a new career's first weeks:
  bidding live up to book wins 43% of cars vs 32% absentee; inspecting first avoids most lemons; a sensible new
  player is $5k to $17k up after three weeks.
- Developer flag: `--live-auction` opens the auction with the first car on the block.

## Build 19 — Polish pass

- Controls: F1 (or the ? button) opens a Controls screen with every key and mouse action. Right-click closes the
  car card. Clicking the map takes keyboard focus away from text boxes, so game keys work again. Edge pan no
  longer fires over HUD panels at the window edge and can be turned off in the Menu (kept in `user://settings.cfg`).
  Speed keys can't unpause the game behind a live auction. Enter in a deal's price box counters. The Menu's
  out-of-date key list is replaced by a Controls button.
- UI: a PAUSED pill at the top; toasts sit top-center at a fixed wrapped width, above the checklist and clear of
  the car card; the hover readout names what's under the mouse (car, price and days in stock, stall visibility,
  object, room) and hides over nothing; the getting-started checklist follows the real first steps (auction,
  salesperson, prices, break room, first sale, grow); window panels are opaque.
- Balance (numbers from `BalanceReport`): walk-ins 1.0/hour (was 2.2); half of visitors are only browsing and
  rarely buy (good reputation converts more); customers skip cars priced over 6% above what they think they're
  worth (was 12%); default markup 8% (was 12%). Pricing is now a real trade: on the demo lot, guide price sells
  9 cars in 12 days, +16% sells 5 and leaves overpriced cars aging. A sensible new career is $2.5k to $9k up in
  equity after three weeks.
- Fix: recon no longer restarts from inspection every morning (a car with several problems could stay on the lift
  for days). Progress is kept on the car (`ReconInspected`, saved).

## Build 20 — Grid in Build mode only

- The tile grid is drawn only in Build mode, so the lot looks clean while playing. G still turns it off and on
  while building.

## Build 21 — HUD clean-up

- One bar across the top replaces four corner panels: date, time, open/closed and the speed buttons (with
  "PAUSED") on the left; cash and floorplan in the middle; Build and the screens on the right.
- Gone: the bottom-right bar, the floor buttons (Q/E still work; a floor label appears once there's more than one
  floor), the hover readout, the separate paused pill, and the build menu's duplicate cash and "paused" labels.
- The getting-started checklist is one line: the next step and how many are done.
- Notifications: bottom right, at most four, smaller, colour-edged (green good news, red trouble), and they step
  around the car card and the build menu. Store open/closed, the new day and each deal starting no longer get
  one (the bar and the deals list already show them).
- The car card sits on the right under the bar.
- The visibility heatmap (Build 15) is removed for now; `Simulation.VisibilityAt` stays (customers use it).

## Build 22 — A real HUD (Live/Build dock)

- Redesigned after Software Inc, The Sims and RimWorld (owner: the UI looked vibe-coded and wasn't intuitive).
- A dock along the bottom: a big LIVE / BUILD switch on the left (Tab still toggles); in Live mode the screens
  as tabs (Inventory, Auction, Staff, Recon, Finances), underlined while open; the clock (day, time, open or
  closed) and speed buttons (II ▶ ▶▶ ▶▶▶) on the right.
- Build mode: the build menu is a full-width tray sitting on the dock: categories in three columns on the left,
  item cards in the middle, details and how to use the tool on the right.
- One panel at a time opens above the dock on the left: a screen or the selected car's card (opening one closes
  the other). Panels have a plain title and a small ×.
- Money top left (cash, floorplan, reputation); ? and Menu top right; alerts down the right edge, newest on top;
  deals in progress above the clock with an amber Take over; the next tip as a slim strip top center.
- Flat theme: quiet panels with hairline borders, flat buttons, tabs with an amber underline, amber for the one
  main action (Bid, Bid live, Counter, Hire), consistent type sizes.

## Build 23 — Move things, Ctrl to demolish

- Build mode, no tool selected: hovering highlights the stall or object under the mouse; clicking picks it up.
  It follows the mouse in the way it faced; R turns it; a click puts it down (free, same placement rules as
  buying it); right-click or Esc leaves it where it was. A stall with a car parked on it takes the car along;
  a stall a car is heading to, or a lift with a car on it, can't move.
- Hold Ctrl in Build mode: any tool becomes Demolish (click one thing or drag a box) until you let go.
- Choosing a speed (Space, 1, 2, 3 or a speed button) in Build mode goes back to Live at that speed.
- Sim: `MoveObjectCommand`, `MoveStallCommand`; placement checks can ignore the item being moved.

## Build 24 — Movable, roll-up windows

- Windows work like Software Inc / RollerCoaster Tycoon: drag the title bar to move one (it stays on screen);
  the – button or a double-click on the title rolls it up to just its title bar, right where it is (□ unrolls);
  × closes it.
- Several can be open at once. A new one opens above the dock, to the right of those already there (sliding
  back on screen if it's too wide). Clicking a window brings it to the front. A screen's key or dock tab brings it
  forward, or closes it if it's already in front. Esc closes the front window; Ctrl+X closes them all.
- The car card is a window like the others. A live auction waits while its window is rolled up, and the
  auction's keys ignore Ctrl (so Ctrl+X doesn't drop you out).
- Developer flag: `--rolled-up` rolls up the windows opened with `--window=`.

## Build 25 — Architecture hardening

- Compiler-enforced read-only sim boundary: locked domain setters and collection mutators across `Car`, `ParkingStall`,
  `FloorGrid`, `World`, `StaffMember`, `Person`, `CustomerMind`, `StaffMind`, `Ledger`, `SimState`, `GameRules`,
  `AuctionHouse`, `AuctionLot`, `AuctionRun`, and `Deal` to `internal`, exposing `IReadOnly*` collections publicly.
- Replaced remaining direct cross-entity object references and closures with IDs: `SimState.AuctionCars` + `Simulation._tradeInCars`
  + `FindAnyCar(int)`, `AuctionLot.CarId`, `AuctionRun.LotId` / `LeaderBidderIndex`, `Deal.TradeInCarId`, and
  `Vehicle` (`CarId`, `VehicleVisual`, `VehicleTripKind`, `TargetStallId`). Save format bumped to version 3 (`AuctionCars` saved cleanly).
- Explicit lot slots and road nodes: added `StallRole` (`Display`, `ServiceQueue`, `DeliveryDropoff`), explicit
  `VehicleEntry` / `VehicleExit` nodes on `ScenarioMapDef` / `World` / `WorldSave`, and occupied-stall avoidance with
  aisle fallback in `NavGrid.FindPath(..., NavMode.Drive)`.
- Added `ArchitectureTests.cs` enforcing no `System.Random` in sim, no public mutators/mutable collections, IDs-only
  cross-entity links, deterministic populated save/load round-trip, and occupied-stall avoidance. All 136 tests pass.

## Build 26 — Procedural industry, engineering physics & 30-part car core

- **Industry & vehicle JSON data (`game/data/`):** Added `nations.json` (4 era-indexed national engineering profiles:
  `usa`, `japan`, `europe`, `emerging` entering 1986+), `company_names.json`, `body_archetypes.json`, `parts.json`
  (7 weighted vehicle systems and 30 replaceable parts matching `PartId` with `legacyDefectId` bridges),
  `quirk_templates.json` (14 hardware-gated procedural flaw templates), and `engineering_rules.json` (physics formulas,
  stress multipliers, cascade probabilities, and 6 prior-owner archetypes), all loaded and validated in
  `ContentDatabase` / `ContentValidator`.
- **Procedural `WorldCatalog` & physics (`src/DealershipTycoon.Sim/Catalog/`):** Added `WorldCatalog`,
  `WorldCatalogGenerator`, `EngineeringPhysics`, and `CatalogTypes`. Every new career simulates 1970–1985 industry
  history (Company DNA, shifting national profiles, shared engine/transmission/chassis families, 10 active makers +
  1 orphan maker at 1985, emerging entrants at 1986+, and 3-layer hardware-gated quirks with no stacked major
  powertrain flaws).
- **30-part `Car` & prior-life `CarFactory` (`Vehicles/`, `Inventory/`):** Added `PartState[30]` on `Car`, 7 system
  health rollups, derived `Car.Condition`, `ActualMileage` vs. `DisplayedMileage` (5-digit rollover tracking), and
  1–3 owner 10k-mile prior-life stepping with physical stress multipliers, quirks, failure cascades, preventive
  maintenance, and synchronized bridge `CarDefect`s.
- **Valuation, save v4 & tests:** Added orphan-brand parts-scarcity discount in `MarketGuide`, bumped `SaveData` to
  `v4` (`CareerSeed`, `CatalogYear`, `KnownIssues`, 30 `PartStateSave` entries, regenerated deterministic `WorldCatalog`),
  updated Godot UI lookups via `Simulation.GetModelInfo`, expanded `ArchitectureTests` / `ContentTests`, added
  `VehicleSimTests`, and verified the 10,000-car `BalanceReport.Vehicle_realism_audit_ten_thousand_cars` (Japan 80.3 >
  Europe 78.4 > USA 77.3 powertrain health, 3–5yr failing parts 0.46–0.79, recon/retail 5.7%–10.8%, cascade rate
  1.95%; 141/141 tests + headless Godot demo pass).

## Build 27 — Observable symptoms, upgraded MarketGuide, lot degradation & catalog hardening

- **Observable symptoms (`symptoms.json`, `SymptomEngine`):** Added 17 overlapping observable symptoms
  (`white_exhaust_smoke`, `milky_oil`, `engine_knock`, `trans_slip`, `oil_puddle`, `coolant_puddle`, etc.) validated in
  `ContentValidator` (`ValidateSymptoms`). Added `SymptomEngine` mapping failing/failed unpatched parts to active
  symptoms, observing them on auction previews (`AuctionSystem.PostList`, `InspectLot`), test drives (`SalesWork`), and
  lot stalls without leaking the hidden root part ID (`PartKnowledge.Suspected`).
- **Midnight lot degradation & jump-starts (`DailySystem`, `PorterWork`):** Cars parked on the lot increment
  `DaysSinceStarted`; weak batteries (`Health < 45`) go flat between days 14–21 (`BatteryFlat`), aborting test drives
  unless cleared by `JumpStartCarCommand` or an idle porter; leaky parts drop visible stall puddles (`oil`, `coolant`,
  `atf`); outdoor stalls weather paint (`0.05/day`) and subframe (`0.03/day`) while enclosed indoor stalls protect
  vehicles. Also hooked year-boundary `WorldCatalogGenerator.AdvanceModelYear` checks in `DailySystem`.
- **Upgraded `MarketGuide`:** Refines retail valuation using dynamic simulation year (`_yearProvider`), powertrain
  component health weighting, piecewise mileage bands, 5-digit odometer rollover (`DisplayedMileage` vs TMU wear
  suspicion vs `ActualMileage` wholesale appraisal), `Upgraded`/`QuirkCured` premiums (up to `+10%`), and a `$250`
  post-deduction salvage floor.
- **Claude Build 26 audit hardening (`T020`):** Made `WorldCatalogGenerator.Generate` iterate via per-year deterministic
  `AdvanceModelYear` (verifying `Generate(1985) + AdvanceModelYear(1986) == Generate(1986)`), added `SlotIndex` on
  engine/transmission families to preserve compact/mid/large lineups across retirements, unified engine-adjusted
  `CurbWeightLbs` for both 0–60 and brake stress, disabled manual transmission `TransCoolerFluid` overload, tuned
  `hpPerLiterBase` (`45.0`) / `lowPowerToWeightThreshold` (`34.0`), added sub-integer `PartState.ExactHealth`,
  persisted `ActiveQuirkIds` and keyed `PartStateSave` by `PartId`, aged quirks by `partMiles`, kept routine oil/ATF
  services from overwriting OEM hardware with `BudgetAftermarket`, replaced trademarked model/engine names in
  `company_names.json`, synced `ReconWork` repairs into `PartState` + `SymptomEngine.PruneResolvedSymptoms`, and
  upgraded `ArchitectureTests` to auto-discover domain types and verify full JSON save round-trip (`145/145` tests +
  6/6 `BalanceReport` + headless Godot demo pass).

## Build 28 — Diagnostics, misdiagnosis, bay tools, repair tiers, recon policies & Save v5

- **Bay diagnostic tools (`game/data/objects.json`):** Added 4 buildable indoor recon bay tools (`compression_tester`,
  `timing_light`, `exhaust_analyzer`, `obd_scanner`) with `diag_*` tags that boost `DiagnosticEngine` symptom
  accuracy when placed inside a recognized `recon_bay`.
- **Diagnostics, misdiagnosis & repair execution (`DiagnosticEngine`, `CascadeEngine`):** Added `DiagnosticEngine`
  computing per-symptom accuracy from clarity, tech skill/traits, bay equipment tags, `WorldCatalog.IsKnownIssue`, and
  optional `DeepTeardown` (+2h lift time, near-98% precision), plus "parts cannon" misdiagnosis replacing an innocent
  candidate while leaving the true failing root part broken. Implemented all 7 `RepairTier`s (`Skip`, `HackPatch`,
  `Salvage`, `BudgetAftermarket`, `Oem`, `Upgraded` with permanent `QuirkCured` flag, and `Rebuild`), `KnownIssues`
  discovery from genuine shop repairs, and non-exploitable `CarDefect` bridge synchronization. Centralized the 6-rule
  physical failure cascade graph in `CascadeEngine` (shared across `CarFactory` prior life, `SalesWork` live test-drive
  cascades, and daily `HackPatch` 2x decay/unmasking after 45 days or `ExactHealth <= 10`).
- **Store policies, commands & Save v5 (`ReconPolicies`, `ReconPlan`):** Added `ReconPolicies` across `Budget`
  (`< $4,000`), `Retail` (`$4,000–$10,000`), and `Premium` (`> $10,000`) bands with presets (`QuickFlip`,
  `StandardRetail`, `QualityBulletproof`, `ShadyBandAid`) and configurable auto-wholesale cutoffs (`ReconApprovalNeeded`,
  `SetReconPolicyCommand`, `SetReconPartTierCommand`, `ApproveReconPlanCommand`, `SendToReconCommand(DeepTeardown)`).
  Bumped `SaveData.CurrentVersion` / `OldestSupportedVersion` to `5` persisting `ReconPolicies`, `PatchedDay`,
  `DeepTeardownRequested`, and `ActiveReconPlan`. Verified with `150/150` tests (5 new Build 28 tests + expanded
  `ArchitectureTests`), `6/6` `BalanceReport` runs, and headless Godot demo (`19 objects`).

## Build 29 — Two-tier vehicle inspector, recon plan/policy UI, encyclopedia & lot puddles

- **Two-tier `CarCard` (`game/scripts/UI/CarCard.cs`):** Added mechanical specs line (displacement, layout, HP, MPG,
  drivetrain, transmission), orphan-brand badge, 5-digit odometer rollover cue, flat-battery warning + `Jump-start`
  button, stall drip alert, Tier 1 7-system health bars, collapsible Tier 2 30-part breakdown (`FaultState`,
  `QualityTier`, `Knowledge`), observed symptoms list, `AwaitingApproval` pause banner with quick `Approve recon`, and
  `Deep teardown` toggle.
- **Recon Plan & Policy UI (`ReconWindow.cs`):** Displays active bay diagnostic tools, per-car diagnostic `ReconPlan`
  items with projected retail ROI and inline repair tier cycling (`SetReconPartTierCommand`), cutoff pause approval
  controls, and 3-band store default policy toggles (`Budget`, `Retail`, `Premium`).
- **Automakers & Known Issues Encyclopedia (`CatalogWindow.cs`, `Hud.cs`, `AuctionWindow.cs`, `CarLayer.cs`):**
  Added `"Makers"` tab (`C`) to browse procedural manufacturers (DNA, engines, transmissions, specs) and shop-discovered
  `KnownIssues` (`+15%` diagnosis bonus). Surfaced auction preview symptoms in `AuctionWindow`, added event toasts in
  `Hud`, and drew elliptical lot stall puddles (`oil`, `coolant`, `atf`) plus `DEAD` battery pills in `CarLayer`.
- **Naming & visual audit fixes:** Replaced pool-exhaustion model fallback in `WorldCatalogGenerator` with generational
  reused nameplates (`II`, `III`, `DL`, `GL`, `SE`, `LX`, `GT`), aligned `MarketGuide.SalvageFloor` to `$300` across all
  appraisal methods, fixed initial `ReconWindow` signature state and `Auto-Cutoff` toggle clarity, widened
  `CatalogWindow` list column, and verified with `--write-movie` PNGs, `150/150` tests, `6/6` `BalanceReport`, and
  headless Godot demo.

## Build 30 — Phase 1 hardening (hidden inspection state, book/appraisal split & tighter architecture tests)

- **Hidden diagnostic & book-value integrity (`Car`, `CarCard`, `MarketGuide`):** Added
  `Car.PerceivedSystemHealth` (walkaround-visible `BodyFrameInterior` only; mechanical systems stay `?`/`Suspect`
  until diagnosed/verified), `Car.HasSuspectedPartInSystem`, and `Car.ShowsRolloverCue` (visible age/cluster/condition
  cues only, never leaking hidden `ActualMileage`). Updated `CarCard` Tier 1 bars and Tier 2 30-part list to mask
  uninspected parts (`?`/`Uninspected`, `~?`/`Suspected`). Split `MarketGuide.RetailBeforeDefects` so printed book
  `Retail` and `AuctionWholesale` never read hidden powertrain health or uninspected upgrades, added O(1)
  `WorldCatalog.FindSpec(modelId, year)` lookup, and clamped auction opening bids against `SalvageFloor - BuyerFee + 25`
  so floor-value junk lots cannot yield risk-free instant wholesale arbitrage.
- **Sim-side validation, deterministic ordering & UI cleanup:** Centralized `DiagnosticEngine.IsRepairTierAllowed` and
  `KnownIssueAccuracyBonus`, enforced valid repair tiers in `Simulation.SetReconPartTier` (`ReconWindow.NextValidTier`
  delegates to the same check), exposed `Simulation.DaysUntilNextAuction()`, fixed `StripGenerationSuffix` to preserve
  multi-word model names (`"Grand Marquis II"` -> `"Grand Marquis"`), switched `CatalogWindow` raw generator % readouts
  to qualitative descriptors with live `ObservedCases` change detection, cached `CollectBayToolTags` in `ReconWindow` by
  ground revision, and ordered `CustomerSystem` / `DailySystem.FlagAgedCars` / `SalesWork` dictionary iterations by ID.
- **Architecture & realism test hardening (`ArchitectureTests`, `VehicleSimTests`, `BalanceReport`):** Expanded mutable
  collection guards (`T[]`, `IList<>`, `ICollection<>`, `ISet<>`, `SortedDictionary<,>`, `Stack<>`), switched entity
  reference inspection to namespace auto-discovery, added `Save_load_preserves_full_simulation_trajectory_against_unsaved_original`
  (caught the unordered dictionary iteration drift cleanly), replaced vacuous `Assert.True(true)` checks in
  `BalanceReport` with numeric economic bounds, and verified `152/152` tests, `6/6` `BalanceReport`, `--write-movie`
  UI PNGs (`b30car`, `b30cat`), and headless Godot demo pass.

## Build 31 — Short-month calendar, moving market segments, 1985–1992 macro timeline & Save v6

- **Short-month `SimCalendar` & `GameClock` (`Core/`, `balance.json`):** Added configurable `time.daysPerMonth`
  (`8` default, persisted per career/save) and `SimCalendar` / `GameDate`. Removed `GameClock.Date` in favor of
  `CurrentDate` + `MonthIndex`, while keeping the 7-day `DayOfWeek` cycle independent for store hours and staff shifts.
  Shifted auctions to semi-monthly runs (short-month days `1` and `5`) exposed via `Simulation.DaysUntilNextAuction()`,
  kept operational store rates per-day, moved macro rates per-month/year with prime-rate scaling on floorplan interest,
  and looped `WorldCatalogGenerator.AdvanceModelYear` year-by-year in `DailySystem`.
- **Market segments, macro timeline & `MarketSystem` (`segments.json`, `timeline_1985.json`, `Market/`):** Added 18 fixed
  body × MSRP-tier × origin segments (`MarketPriceTier`, `MarketOriginGroup`) locked onto `ModelYearSpec.MarketSegmentId`,
  historical 1985–1992 macro keyframes (prime rate, gas index, confidence, import tariffs, news headlines), dedicated
  `MarketState.MarketRandom` stream, daily `WholesaleIndex` walks, monthly lagged `RetailIndex`, printed
  `PublishedBookIndex` snapshots (`MarketBookUpdated`, `MarketNewsPublished`), and gentle macro `ConsumerConfidence`
  scaling on customer arrivals.
- **Fractional-age nonlinear depreciation, collector floor & Save v6 (`MarketGuide`, `Save/`):** Replaced integer-year
  depreciation with continuous fall-launch `FractionalAgeYears` + nonlinear aging, smooth years-defunct orphan decay,
  and clean 20+ year collector appreciation (well below floorplan carrying cost). Split `Retail` (printed book),
  `TrueRetail` (live retail), and `Wholesale`/`AuctionWholesale` (both following live wholesale index to eliminate
  book-vs-live trade-in arbitrage). Added `Car.BookValueAtPurchase` and bumped Save format cleanly to `v6`
  (`OldestSupportedVersion = 6`, documented in `docs/decisions.md`). Verified `159/159` tests, `7/7` `BalanceReport`
  (including 96-day 1985→1986 sweep with `1.07%` max daily book step), and headless Godot demo pass.

## Build 32 — Phase 2 UI (Market screen, news ticker, short-month calendar HUD & CarCard trend)

- **`MarketWindow` (`M` dock tab & hotkey, `MarketWindow.cs`, `Hud.cs`, `WindowManager.cs`, `InputActions.cs`, `ControlsWindow.cs`):**
  Added `"Market"` (`M`) management window displaying macro conditions (Prime rate, Gas index, Confidence, Tariffs,
  days to next printed book), body/origin filters (`All`, `Sedans`, `Pickups`, `Hatchbacks`, `Domestic`, `Import`),
  a scrollable 18-segment table showing live `Wholesale` vs monthly printed `Book`, MoM delta, and 1-line demand
  driver, plus the chronological Market Wire & Macro News feed.
- **Short-month HUD clock, news ticker & `CarCard` / `FinancesWindow` / `CatalogWindow` updates:**
  Updated top-right dock clock to `Weekday · Mon YYYY · Day X/N` (`8` days/month), added a slim clickable
  `[Market M]` live prime + headline ticker inside the top-left panel and `MarketNewsPublished` / `MarketBookUpdated`
  event toasts, added fixed `Segment` and `Book at purchase` trend delta to `CarCard`, updated `FinancesWindow` to
  group monthly cash flows/disposals by `SimCalendar.MonthIndexOf`, and hooked `CatalogWindow` to dynamic
  `OrphanDiscountFor`. Verified with `159/159` tests, `7/7` `BalanceReport`, headless Godot demo, and `--write-movie`
  visual inspection (`b32mkt`, `b32fin`, `b32car`).

## Build 33 — Phase 3 Sim Core (Parts Market, Lead Times, Parts Room, Tech Specialties, Sublet Shops & Save v7)

- **Parts market content & state (`part_categories.json`, `objects.json`, `rooms.json`, `Parts/`):** Added 10 part
  categories mapped 1:1 from all 30 `PartId`s (`PartCategoryCatalog`), 3 new shop equipment items (`alignment_rack`,
  `tire_machine`, `paint_booth`), and `parts_room` (`+10` stock capacity per `parts_shelf`). Added `PartsMarketState`
  (`PartsRandom`) and `PartsMarketSystem` computing category price indexes (`[0.75, 1.65]`) from macro oil/tariffs
  plus bounded 6–10 day regional supply shocks (`PartsShockStarted`/`PartsShockEnded`) that dynamically raise both
  `MarketGuide` repair deductions and `DiagnosticEngine.EstimateItem` quotes.
- **Parts room stock, lead times, tech specialties & sublet shops (`PartsCommands`, `PorterAndReconWork`, `DailySystem`):**
  Added `BuyPartsStockCommand` to stock category kits and bypass OEM/Upgraded/shock lead times; unstocked backordered
  orders pause recon on-lot (`WaitingForPartsUntilDay`, `CarWaitingForParts` -> `CarPartsArrived`) while floorplan
  interest still accrues. Added `StaffSpecialty` (`Engine`, `Transmission`, `Electrical`, `Import`, `BodyPaint`) giving
  `+12%` diagnostic accuracy and `20%` faster repairs, plus matching shop equipment bonuses (`-15%` cost, `-25%` labor).
  Added `SubletCarCommand` (`CarStatus.Sublet`, `1.35x` live cost, off-lot `2–3` days, returns verified/OEM in `DailySystem`)
  and `MarketGuide.EstimateReconRoi`. Bumped Save format cleanly to `v7` (`OldestSupportedVersion = 7`) and verified
  `165/165` tests, `7/7` `BalanceReport`, and headless Godot demo (`22 objects`, `6 room types`).

## Build 34 — Phase 3 UI (Parts & Supply tab, sublet & ROI on the car card, parts toasts) + two Build 33 fixes

Started by Antigravity, finished by Claude after Antigravity hit its quota.

- **Market window Parts & Supply tab (`MarketWindow.cs`):** The `M` window now has two tabs. "Parts & Supply" lists the
  10 part categories with price index, lead time, Parts Room stock, supply-shock status, and `+1`/`+5` buttons to
  stock kits (disabled when there is no Parts Room or it's full). `--parts-tab` opens it directly for screenshots.
- **Car card (`CarCard.cs`):** Fix-vs-wholesale ROI line, four sublet buttons (Body, Trans, Engine, Tires) with quote
  and days in the tooltip, and lot notes for "waiting on backordered parts" and "at sublet shop, back in Nd".
  Wholesale is disabled while the car is away. `--card-bottom` scrolls the card down for screenshots.
- **HUD, staff and recon (`Hud.cs`, `StaffWindow.cs`, `ReconWindow.cs`):** Toasts for parts shocks starting/easing,
  parts ordered/arrived, and sublet out/back. Staff and candidates show their specialty ("Recon Tech · Body & Paint").
  The recon window lists the new shop equipment and Parts Room stock.
- **Fix: sublet quotes leaked hidden faults (`PartsCommands.cs`, `DailySystem.cs`).** `EstimateSubletCost` read true
  part fault state, so the enabled/disabled sublet buttons revealed hidden problems on uninspected cars. Quotes now
  use only known problems (suspected/diagnosed/verified-failing parts, or a known defect on the car's defect list);
  with nothing known the command refuses. The shop still fixes everything actually failing in its area on return and
  marks the suspicions it checked as verified. `SubletDays` is shared with the UI instead of being hard-coded twice.
- **Fix: ROI always said "Recon" (`MarketGuide.EstimateReconRoi`).** The projection added back 1.35× the repair bill
  + $180 on top of a value already floored at salvage. It now undoes exactly the guide's 1.2× known-defect deduction
  and caps the result at the car's clean guide value.
- Verified: `167/167` tests (2 new in `PartsAndSubletTests`), `7/7` `BalanceReport`, headless demo, and
  `--write-movie` frames of the parts tab, car card bottom, staff and recon windows.

## Build 35 — Audit of Builds 30–33: misdiagnosis no longer shows through

- **Fix: misdiagnosed parts showed their true health (`Car.PerceivedSystemHealth`, `CarCard.cs`).** A tech's wrong
  call marks a healthy part `Diagnosed`, and both the system bars and the 30-part list then showed its real health
  ("88% OK"), so the player could see the misdiagnosis and skip it, which defeated the parts-cannon mechanic.
  `Diagnosed` parts now show the tech's belief (bars use `Car.DiagnosedBelievedHealth` = 30; the part list says
  "bad? · Tech says replace"). True health appears once a part is `Verified` (deep teardown, repair, or sublet).
- Checked and left as is: per-item recon gains don't depend on hidden state; the recon window never shows
  `IsMisdiagnosis`. The instant wholesaler's offer still prices in half of the hidden defects (a deliberate Build 30
  appraisal choice, but it lets a sharp player infer hidden problems; revisit with Phase 4's "bid the car out").
- Verified: `167/167` tests (misdiagnosis case added to `VehicleSimTests`), headless demo.

## Build 36 — Phase 4 auctions: sell your cars with a reserve, fees by price, arbitration (Save v8)

- **Selling at auction (`Simulation.AuctionSelling.cs`, `ConsignCarCommand`, `WithdrawConsignmentCommand`):** From the car
  card, "Auction it (reserve = book wholesale)" or "No reserve" takes the car off the lot (`CarStatus.Consigned`, still
  floored and accruing interest). On the next sale day, before the new list posts, the same kind of rival dealers as
  on the auction's own lots bid on it (shared `AuctionSystem.MakeRivals`, each half-seeing hidden problems). It sells
  to the top rival at one step over the runner-up; under the reserve it's a no-sale (`noSaleFee`) and comes back.
  "Bring it back" withdraws it before the sale. Sales record the net after the seller's fee (`DisposalKind.Auction`).
- **Fees by price band (`balance.json` `buyerFeeBands`/`sellerFeeBands`, `Simulation.BuyerFeeFor`/`SellerFeeFor`):**
  $75-$200 to buy and $60-$175 to sell. Live bids, absentee bids and the anti-arbitrage opening floor all use the bands.
  Both purchase paths now go through `CompleteAuctionPurchase`.
- **Arbitration (`FileArbitrationCommand`, `Simulation.ArbitrableDefect`):** The auction remembers what it announced
  (`Car.AnnouncedAtSale`). For `arbitrationDays` (3) after buying, a known serious problem on `arbitrableDefects`
  (slipping transmission, rough engine, rust) that wasn't announced lights up "Arbitrate" on the car card: the
  hammer price is refunded and the floorplan paid off; the `arbitrationFee` ($150), buyer's fee, interest and any recon
  are lost (`DisposalKind.Returned`).
- **UI:** car card auction/withdraw/arbitrate buttons and "At the auction: sells in Nd" status; auction window lists
  your cars in the next sale, the fee range and the arbitration window; HUD toasts for consigned, sold, no-sale and
  arbitration; Finances counts auction sales and arbitration returns.
- **Fixes found on the way:** cars at a sublet shop were still drawn on their old stall (`CarLayer`); the wholesale
  command allowed selling a car that was away at a sublet shop. Codex's audit (AgentHub T022) found the inventory,
  auction and deal screens showing true mileage instead of the odometer; all three now use `DisplayedMileage`.
- **Save v8:** cars gained `AuctionReserve`, `ArbitrationUntilDay`, `AnnouncedAtSale`. v7 saves still load (defaults are right).
- Verified: `173/173` tests (6 new in `AuctionSellingTests`), headless demo, `--write-movie` frames of the car card and
  auction window.

## Build 37 — Fixes from Codex's audit of Builds 30-36 (AgentHub T022)

- **Hidden-state leaks closed:** `MarketGuide.KnownRepairCost` used to read the true fault state of unknown parts, so
  book prices quietly priced in faults nobody had found. It now counts known defects, parts a tech *diagnosed* (right
  or wrong, since the store can't tell), and parts *verified* failing. `DiagnosticEngine` no longer offers a hack patch
  on a part just because it is secretly failing; it has to be diagnosed or verified.
- **True repair cost:** the hidden-value side (`TrueRepairCost`) only counted legacy defects. It now counts every
  failing part too (deduped against the legacy list), so cars with procedural faults wholesale for what they're worth.
- **Stocked parts billed once:** a Parts Room kit is paid for when it is shelved. Using it on a car used to bill the full
  repair estimate again. The plan item now remembers the kit (`ReconPlanItem.StockKitCredit`, saved), and the repair
  bills labor plus anything over the kit. The car's recon total still counts the kit.
- **Parts arrival resumes cleanly:** arrival only re-queues a car that is still in recon, and retries the next day if
  it isn't. A car that comes back to recon by hand after its parts arrived doesn't order them again.
- **ROI:** the fix-vs-wholesale projection only counts plan items not yet done.
- **Rollover suspicion is smooth:** buyers' doubt about a low odometer used to switch on at a hard line. It now rises
  smoothly with age, low miles and poor condition.
- **Tests that tested nothing:** the parts-room stock test passed whether or not stock was used. It now checks the kit
  left the shelf, the repair used it and the car wasn't double-charged. New `Known_repair_cost_counts_what_the_tech_diagnosed_and_never_hidden_faults`.
- **Not fixed yet (follow-up):** legacy-defect repair costs are scaled by the *average* parts price index, so a shock
  in one category nudges unrelated repairs. Map each legacy defect to its part category instead.
- Verified: `174/174` tests, BalanceReport (7/7), headless demo.

## Build 38 — Phase 4 trade-ins: ACV vs allowance, the customer's own number, liens

- **Three numbers on every trade (`Deal.TradeInAcv`, `CustomerTradeNumber`, `TradeInPayoff`):** the store's appraisal
  (ACV = auction wholesale from what's known about the car), what the customer thinks it's worth (1.0-1.2× ACV), and
  for about one in four, what they still owe the bank. The default allowance is 95% of ACV.
- **The allowance is the negotiation (`SetTradeAllowanceCommand`, `Deal.EffectiveWalkaway`):** each dollar under
  their number takes 40 cents off what they'll pay for the car; a loan bigger than the allowance (upside down) comes
  off dollar for dollar; together capped at 30% of their limit. Cutting the allowance mid-deal sours their mood
  (raising it back doesn't undo that), and if their current offer is now over their limit they pull it back.
  Declining the trade removes all of it: they keep their car and their loan.
- **Salespeople work the trade too:** on deals they run themselves they bump the allowance 40-80% of the way to the
  customer's number (by skill) before pitching the price.
- **Liens:** the store pays off the lender out of the allowance; the ledger line says how much went to the bank.
- **Deal window:** ACV, their number, what you're giving, the loan ("upside down by $X"), an allowance box with
  "Their number" and "ACV" shortcuts, a line on how they feel about it, and the whole-deal profit at their offer
  (car + trade against ACV, or against the wholesaler's price if you're wholesaling it).
- **Balance:** at first (60% weight, no salesperson bump) BalanceReport showed auto-sales losing ~40% of two-week
  profit. With the numbers above, career equity over three weeks matched the no-penalty baseline. See decisions.md.
- **Dev flags:** `--take-trade-deal` opens the first deal that has a trade-in; `--seed=N` replays a game
  (`--seed=3 --fixed-fps 10 --quit-after 1000` reaches a trade deal on day 1).
- Deals are live-only, so no save change. Verified: `176/176` tests (2 new in `DealTests`), BalanceReport (7/7),
  headless demo, `--write-movie` frame of a trade deal.

## Build 39 — Plain words and summary first (approachability, part 1)

The owner's first look at Builds 18-38: too technical, too much like a real dealership, and the money side is
confusing. Direction: keep the deep sim, ease players into it (`docs/approachability-plan.md`). This build changes
only what's on screen; the sim, its names in code, and saves are untouched.

- **One plain vocabulary everywhere** (UI strings, toasts, ledger memos, rejection messages, content names):
  - Recon becomes "Fix it up", the Shop / Repair Shop, and Mechanic.
  - Wholesale becomes "Sell to a dealer" / "Dealer price".
  - Floorplan becomes "Car loan".
  - Book / guide becomes "Guide price".
  - Sticker becomes "Asking price".
  - Sublet becomes "Specialist".
  - Reserve becomes "Minimum price".
  - Arbitration becomes "Return it".
  - Segment becomes "Car type".
  - ACV becomes "Worth to you", and Allowance becomes "Your offer".
  - Prime becomes "Interest rate".
  - Curtailment becomes "early paydown".
  - Repair tiers and recon presets get plain names.
  - Dock tabs: Cars, Auction, Staff, Shop, Money, Makers, Market.
- **Glossary tooltips (`Glossary.cs`, `Ui.Term`, `Ui.Explain`):** every fact label with a glossary entry explains
  itself on hover (help cursor), in a sentence about what it is and why it matters.
- **Car card, summary first:**
  - The top shows the car in one line (paint, body, miles, shape, days on lot), then the asking price with
    nudges, then Cost so far / Guide price (and how far you are from it) / Profit at asking.
  - Below that, one suggested next step in plain words (fix it up, jump-start it, it's priced too high, it's
    sitting too long, sell it to a dealer, return it to the auction...).
  - The main buttons follow (Fix it up, Sell to a dealer, plus Jump-start / Return it / Bring it back when they
    apply), then the known problems.
  - Everything else (specs, health bars, 30 parts, cost breakdown, fix-or-sell estimate, full inspection,
    specialists, auction selling) is under "More ▸".
- **HUD:** "Car loan $X · can borrow $Y more" instead of floorplan of limit; the market line is just the latest news.
- **Money (was Finances):** opens with "March so far: +$X profit". That's the profit on cars gone this month after
  what they cost, minus wages, rent and running costs, with a hover note on what's counted. The cash-flow table
  follows with plain category names.
- **Dev flag:** `--card-more` opens the car card's More section for screenshots.
- Verified: `176/176` tests (4 message assertions updated), headless demo, `--write-movie` frames of the car card
  (summary and More), HUD, Money and Repair shop windows.

## Build 40 — Auction inspect fix; tips point at buttons

- **Bug (owner playtest):** after buying a car in a live sale, you couldn't inspect other cars. The finished sale stayed on
  screen until "Back to the list" was pressed, and clicking another car in the list didn't close it, so the details panel
  with the Inspect button stayed hidden. Picking another car now closes the finished sale (`AuctionWindow.SelectLot`).
- **Tips:** the getting-started steps point at buttons on screen ("click Auction at the bottom") instead of keys
  ("press U"), and read "Step 2 of 6".
- Owner feedback for the next build: the windows look fine from outside, but what's inside them is hard to navigate.
  A full rework of window contents is next (see `docs/approachability-plan.md`).

## Build 41 — Window rework pilot: Cars and Auction as list + details

The owner said the windows look fine from outside, but the contents are a mess to navigate. This build pilots one
shape for every list screen on the two windows used most. The owner plays them before the rest follow (Build 42).

- **The shape (shared helpers in `Ui.cs`):**
  - One plain sentence on top.
  - A short list on the left (`Ui.List`: few columns, no sideways scrolling).
  - The picked item's details on the right (`Ui.ListAndDetails`).
  - One suggested next step in a highlighted box (`Ui.Callout`).
  - The extras in collapsible sections that start closed (`Ui.Section`).
  - `Ui.Allow(button, whyNot, whatItDoes)` puts the reason in the tooltip when a button is greyed out. Buttons that
    can't apply to the item are hidden instead.
- **Car details (`CarDetails.cs`, new):** the car card's content as a reusable panel, shared by the floating card and
  the Cars window.
  - Order: name and one-line description, picture, the next step (with its own buttons when it has some: Return it,
    Approve repairs / Choose repairs), then Fix it up / Sell to a dealer / Jump-start / Bring it back.
  - Then the asking price with nudges, Cost so far / Guide price / Profit at asking, and Known problems.
  - Sections: Health and parts (with All 30 parts nested inside), Where the money went (with the fix-or-sell
    sentence), Other ways to fix or sell it (full inspection, specialists, auction), and Details.
  - `CarDetails.Advise` gives both the sentence and a short tag ("Fix it up", "Price too high", "Needs your OK",
    "Ready to sell"...).
- **Cars window:**
  - The top line reads "8 cars. 3 need something from you. You owe $X on the car loan."
  - The list has Car / Asking / Profit / Next step, and sorts the cars that need you to the top. Hovering the tag
    shows the full advice.
  - The details sit on the right. The bulk "guide +%" pricing moved into a closed "Price all your cars at once"
    section.
  - With the Cars window open, clicking a car on the lot shows it there instead of opening a second floating card
    (`WindowManager`, `CarCard.HandOff`).
- **Auction window:**
  - The top line reads "N cars for sale this week. You can spend $X with your car loan. New cars in N days."
  - The list has Car / Problems / Dealers pay / Status, and opens on the first car still for sale.
  - The details show the picture, Dealers usually pay / Guide price / Bidding opens at, known problems and whether
    it's been inspected, and a next step ("Nobody has inspected it. For $X your mechanic..."), then Bid live and
    Inspect.
  - Leaving a max bid and the fees/returns rules are closed sections. Your own cars in the sale are one line, with
    the list in its tooltip.
  - The live block now sits in the right-hand side: big price and call, who's winning, then Bid / Jump / Drop out,
    then the room and the auctioneer.
- **Key hints are gone from button labels** in both windows ("Bid live (Enter)" → "Bid live"); the tooltips name
  the shortcut.
- New glossary entries: Dealers usually pay, Bidding opens at, Grade.
- Dev flag fix: `--live-auction` lets the demo's queued bids land before it picks a car.
- Verified: `176/176` tests, headless demo, `--write-movie` frames of the Cars window, the Auction window (details and
  the live block) and the floating card with all sections open.


## Build 42 — World Wiki

- Replaced Makers with **Wiki** (same C shortcut and `catalog` window key): Back/Home, search, a browse tree and
  linked pages. Main sections stay visible until you expand makers or rivals.
- Makers show current/past lineups and a timeline of launches, discontinued models, published industry notices
  and closure. Models show yearly specifications, linked engines/transmissions, known problems, and your sales
  count, average profit and days to sell. Engine/transmission pages link back to their models.
- Deterministic recalls and trade bulletins derive from career seed and quirk ID without consuming any existing
  random stream. Major faults have a 60% recall chance 1–3 years later while the maker is in business; otherwise
  bulletin chances are 80%/50%/20% for major/moderate/minor faults, 2–5 years later.
- Notices become public on the first day of their month. New games and loads catch up silently. Current-month
  publications make news; public faults help diagnosis without inventing shop observations. **Recalls do not
  repair cars yet.** Unknown, unpublished faults stay hidden on every page and in search.
- The twelve existing auction dealers now have seed-derived profiles and saved records: purchases, spending,
  wins against you, your wins against them, purchases from your store, and the latest eight buys. Live, max-bid,
  consignment and unplayed-lot purchases are recorded. Unplayed lots settle when the next list posts, without
  RNG or changes to bidding. A player win counts against every rival on that lot; rival wins against you count
  on lots you enter. Profiles do not introduce bidding personalities or a simulated rival inventory.
- Save v9 (still reads v7/v8): rival records and model IDs on disposals. Historical sales without model IDs stay
  unattributed; zero-observation bulletin knowledge now restores exactly. Saved records use separate DTOs.
- Page builders are plain C# and linked into the test project to check hidden-state behavior without Godot.
  Coverage also checks deterministic notices, catalog/RNG stability, publication timing, all purchase paths,
  capped history, save round-trip and v7/v8 migration. The existing shop-discovery test now selects an unpublished
  fault, since some faults are already public at the start of a career.
- Balance: all gameplay numbers from the seven pre-existing BalanceReport scenarios match the same-seed baseline.
  Added a paired diagnosis sample (1,000 cars, 40 with published active faults): correct diagnoses 997 → 996,
  misdiagnoses 227 → 227, planned repair costs $229,544 → $229,395 (−0.065%). Successful diagnoses change later
  random draws, so individual paired totals are not monotonic despite the +15 percentage-point accuracy bonus.
- Rendered and inspected Home, maker, model, engine, transmission, rival, notices, findings and search pages.
  Reproduce with `--window=catalog --wiki-page=home|maker|model|engine|trans|rival|notices|findings`; a full page
  address or `search:Halden` is accepted too. Screenshots are in ignored `build/wiki-*` folders.
- Remaining window rework moves to Build 43; autopilot/unlocks to Build 44; first-week goals to Build 45.
- Verified: `dev.ps1 check` passed (build with no warnings, **185/185** tests including ArchitectureTests, headless
  demo). The existing two ambient-audio ObjectDB leak warnings remain at Godot shutdown.

## Build 43: Clear specialist repair choices

- Replaced the Body / Transmission / Engine / Tires button strip with separate repair options in the shared car
  details panel (floating card and Cars window). Each shows its coverage, up-front quote and days away alongside
  an explicit "Send for ... repairs" button.
- Explain on screen that payment is immediate and the car leaves the lot and cannot be sold while away.
  Unavailable options show the reason without hovering, including missing known problems or insufficient cash.
- Quotes still use only known problems; specialist repair coverage, prices and turnaround are unchanged.
- Verified: `dev.ps1 check` passed (185 tests and headless demo), final UI build had zero warnings/errors,
  and rendered car-card frames were inspected. Dev flag `--card-specialists` opens the relevant section.
- Remaining window rework moves to Build 44, autopilot/unlocks to Build 45, first-week goals to Build 46.

## Build 44: Clear layouts for the remaining management windows

- Staff: select an employee or candidate from a compact list. Job, daily pay, skill, needs and next action appear
  together on the right. Personality and dismissal details start closed. Live updates retain the selected row and
  action controls instead of rebuilding them as employees work or take breaks.
- Shop: select one car and review its repair plan beside the queue. Approval requests sort first. Progress,
  mechanic, bill and approval action stay visible; repair methods and store defaults use explicit dropdown menus.
  Equipment, parts stock and spending rules are collapsible sections inside the scrolling detail panel.
- Money: a profit headline and five focused pages (overview, cash in/out, cars sold, recent payments and policies).
  Full payment descriptions wrap instead of being truncated. Remaining borrowing capacity is stated directly.
  Month changes, car disposals, inventory changes and save/load replacement invalidate cached totals correctly.
- Market: select one car type or part category to see the price explanation, stock and order wait. Part purchase
  buttons show the full cost for one or five units; cash/storage limits are explained inline. Economy and news
  start closed. Relevant facts change with the selected tab; lists and actions stay stable during updates.
- Deal: offer, mood, whole-deal profit, counteroffer and acceptance stay together. Trade choices, loan information
  and the offer for their car occupy a separate scrolling panel; price details start closed. No negotiation,
  repair, market, save-format or balance rules changed.
- Added dev render options: `--staff-candidates`, `--shop-settings`, `--money-page=Cash in and out` (or another
  Money page title), and `--demo --preview=shop|deal|trade`. Preview advances the real simulation through normal
  commands to a populated state and pauses; normal play does not use it.
- Verified: full build, 185 tests and headless demo via `dev.ps1 check`; rendered and inspected employees,
  candidates, empty/populated Shop, spending settings, Money overview/cash/policies, both Market tabs, and
  negotiations with/without a trade. Render files live under ignored `build/b44-*`.

## Build 45: Comprehensive live Wiki database and world history

- Replaced the small browse tree with a sortable database beside linked encyclopedia pages. Fourteen categories:
  models; model years/trims; makers; engines; transmissions; chassis; rivals; current owned/auction cars; staff and
  candidates; parts/supply; car markets; published notices; shop findings; world log.
- Search within a database, combine maker/body/year/current-or-historical filters, and click column headings for
  numeric or text sorting. Results paginate in batches of 100. Model rows use the latest specification through
  the selected ending year; the model-year table shows each version separately. Invalid year ranges explain why
  no results are shown. Back restores page, category, filters, sorting and result page.
- Expanded pages cover complete model-year factory specs and sales volume, hardware links, dimensions, weight,
  engine materials/fuel/valvetrain/timing/compression/redline, transmission torque ratings, chassis sharing,
  affected models for known issues, individual car knowledge, staff profiles, parts and market history.
- Added a permanent public career journal: acquisitions, repairs, specialists, discoveries, hiring/leaving,
  candidate profiles, rival purchases, market news, parts disruptions and monthly market/supply snapshots.
  Price-guide snapshots keep the public values rather than only announcing that a new book appeared.
- World log merges that journal with reconstructed maker/dealer founding, maker closures, model/hardware launches,
  model-year updates, production endings, published recalls/bulletins and saved car disposals. Links connect the
  log to model/maker/rival/specification pages; related pages show recent history and the home page shows updates.
  Industry dates known only to the year are displayed as years rather than invented precise dates.
- Save v10 maps journal entries through separate DTOs and still reads v7/v8/v9. Retained news is archived on load;
  lost old stories cannot be recreated. Earlier industry history and saved sales remain available. Detailed career
  journaling begins with this build. The journal is not pruned when the ticker or rival recent-buy list rolls over.
- Queries/pages read fresh state while open, including new model years, notices, findings, purchases, sales,
  staffing and supply changes. Preserve selection and reading position during updates. No new random draws,
  bidding changes or balance effects. Unknown faults, hidden odometer mileage and future entities stay hidden.
- New `WikiDatabaseTests` cover numeric sorting, combined filters, year-limited specs, every category's visibility,
  read-only queries, live 1986 additions, exact journal save round-trip, retention beyond recent-list limits,
  immutable market snapshots, global archive search and v7/v8/v9 migration.
- Verified: `dev.ps1 check` (zero build warnings, **194/194 tests**, headless demo); final targeted Wiki/architecture
  checks 23/23. Inspected database and specification/chassis/model/log/notice renders, including a 1280x720 launch.
  One initial render hit a native Godot finalizer crash at exit; after avoiding internal Tree scrollbar wrappers,
  five repeated page renders exited normally. Existing two ambient-audio ObjectDB warnings remain.
- Dev renders retain `--window=catalog --wiki-page=...`; new `--wiki-category=Models|ModelYears|WorldLog|...`
  selects a database. Artifacts and logs are in ignored `build/b45-*` and `build/check45*.log`.
- Autopilot/unlocks move to Build 46; first-week goals to Build 47.

## Build 46: Repair requests show their progress

- Fixed completed repair work resetting `ReconInspected` to false, which made a finished car still look untouched
  and repeatedly suggested another inspection. Explicit new repair requests still start a fresh inspection.
- Successful requests publish `ReconQueued`, show a confirmation and open Shop focused on that car. The car panel
  distinguishes waiting for opening time, a free bay/mechanic and active work. Paused time is stated explicitly.
- Explicit show-window requests bring Shop forward without toggling it closed. Existing estimates and parts
  orders cannot be silently erased by another Fix it up / Full inspection click.
- Verified: `dev.ps1 check`, 196 tests and headless demo; regression tests queue before opening, observe real
  completion and retained inspection state, and protect approval/parts waits. Main menu/scenarios follow in Build 47.

## Build 47: Main menu, three playable scenarios and factory-new cars

- The game now opens on a title screen (`scenes/FrontEnd.tscn`): New Game, Load Game (lists saves with date, cash
  and car count), Scenarios, Settings (fullscreen, volume, edge-pan; saved in `user://settings.cfg`) and Quit to
  Desktop. In game, Menu > Main menu asks before leaving; Menu > Settings opens the same panel. `GameLaunch` passes
  one request from the menu to `GameRoot`; no simulation exists until a game is chosen. Dev args (`--demo`,
  `--scenario=`, `--window=`, `--empty-lot`) skip the menu; `--menu-page=new|load|scenarios|settings` renders a page.
- Scenarios (`game/data/scenarios/*.json`, `layout` field, built by `Building/PlayableScenarios.cs` through normal
  commands): **Route 9 Motors** (early: used lot like the demo, 8 cars, 1 bay, 3 staff), **Crossroads Auto** (mid:
  26 cars incl. 8 factory-new, showroom, 2 equipped bays, 7 staff), **Regional Auto Center** (late: 60 cars incl.
  24 new, large showroom, 6 equipped bays, 15 staff, 100+ spaces). Starting stock carries normal car loans.
  Customers still pay cash or use their own bank; in-house (buy-here-pay-here) lending is not simulated yet.
- Factory-new stock: `OrderNewCarCommand` buys a current-year model at 88% of sticker on the car loan plus $150
  cash delivery (mixed/large scenarios and sandbox only). `CarFactory.CreateNew` makes zero-mile, inspected cars
  that can still carry latent model faults. `Simulation.CurrentFactoryLineup()` is shared by the scenario builder
  and the new Order factory-new cars window (Cars > Order factory-new cars), which shows sticker, invoice,
  delivery, profit at sticker and on-screen reasons when ordering is blocked. Save v11 adds `Car.IsFactoryNew`.
- Verified: `dev.ps1 check`, 200 tests; `PlayableScenarioTests` cover facilities, staff, stock and save round-trip
  for each scenario plus factory order costs and RNG-safe rejections. Rendered menu pages and all three scenarios
  in game (ignored `build/b47/`).

## Build 48: Staff get their breaks

Owner report: staff had rough days complaining of no break room in a store that had one. A 4-day probe of the
demo and the three scenarios found three causes, all fixed:

- **Blocked doors.** Route 9 Motors' restroom door opened onto a light pole, sealing the room. Nothing stopped
  building an object on a tile touching a door, so a player's own store could do the same. New rule
  (`BuildRules.BlocksDoor`): no object on either side of a door ("Keep the space in front of a door clear").
  Scenario light poles are placed only where the rules allow.
- **The walk spiral.** Walking is about 1.2 m per game minute, so on a big lot a trip to the break room took 30-90
  game minutes each way while needs kept draining (and low needs slow walking). Needs now pause while staff are on
  a break or walking home; lunch includes a coffee (every break room has a machine); staff heading back after a job
  go straight to a break if they need one; idle staff take a break before the next job once a need is under 50
  (threshold 35 + 15), so a long customer job doesn't drain them to empty. A far break room still costs working
  time, which is the fair lesson.
- **Misleading words.** The end-of-day message blamed "no break room" for any low hunger. `StaffPayroll.BadDayReason`
  now says "no break room" only when there is none; otherwise "the break room is a long walk from their work, or
  they were too busy for a break". A room that exists but can't be reached says "can't get into the break room:
  check nothing blocks its door".
- Regional Auto Center gets a second restroom and break room behind the showroom.
- Old saves keep any object already blocking a door; the new message points the player at it.
- `StaffNeedsTests`: demo and all scenarios run 4 days with no unmet needs or bad days; door rule; reason wording.

## Build 49: Systems introduce themselves

The unlock half of the approachability plan. (The autopilot half already existed: repairs run on a standard policy
with no approval step unless the player turns on a cost cutoff, parts are ordered automatically, and salespeople
handle trade-ins unless the player takes over.)

- `Systems/Unlocks.cs`: `market` (first month ends), `parts_waits` (a repair waits for parts), `auction_selling`
  (a car sits on a stall 10+ days), `trade_ins` (first customer with a trade). Checked daily (trade-ins when the
  deal starts); state reads only, no randomness. `SimState.Unlocked` is saved (Save v12); older saves load fully
  unlocked. Each first unlock publishes `SystemUnlocked`.
- Applies to New Game only. The demo store and the three scenarios start fully unlocked with no cards.
- Scope kept deliberately small so nothing the owner already uses disappears: only the Market tab, its ticker and
  its M hotkey wait for the unlock ("The Market screen opens after your first month"). A parts wait opens it too,
  since parts stock lives there. Everything else stays visible and just gets its intro card.
- `IntroCards`: one card at a time under the tips line, with an Open button for the relevant screen and Got it.
  Wording uses the real button names (Other ways to fix or sell it, Auction it, Take over).
- `UnlockTests`: locked start and single Market unlock at month end; established stores unlocked with no cards;
  save round-trip and old-save migration; no randomness used.

## Build 50: First-week goals

The last approachability build. Six goals teach the loop to a New Game player and replace the old one-line tips:
buy 3 cars, hire a salesperson, build a break room, fix up a car, sell a car for a profit, make $2,000 profit on
car sales.

- `Systems/Goals.cs`: `GoalsSystem` checks once a game minute (state reads only, no randomness); fixing a car up is
  recorded when a repair finishes. A goal stays done once reached, even if that car later sells or the salesperson
  quits. Each publishes `GoalCompleted` (with `AllDone` on the last). `SimState.CompletedGoals` is saved (Save v13);
  older saves load with every goal done.
- `Simulation.MarkEstablished()` (renamed from `UnlockAll`) unlocks every system and completes every goal for the
  demo and the three scenarios, so established stores show no goals or intro cards.
- `GoalsPanel` (top center, replacing `GettingStarted`): the next goal, how to do it in plain words and a Show me
  button (opens Auction, Staff, Cars, Build on the Rooms tab, or starts time); All goals expands the list with Done
  and Now markers; – shrinks it to one line. The profit goal shows progress. Hidden once all six are done; a toast
  announces each goal and the finish. Intro cards (Build 49) moved to the middle of the screen so the two never
  overlap.
- `GoalsTests`: fresh career has none; goals record from real state once and stay done; a finished repair completes
  Fix up a car; established stores and old saves are all done; save round-trip.

## Build 51: Tone pass

Owner feedback: the Money pages read like baby talk (explaining profit and cash). Lower the barrier, not the bar.

- Money > Overview is now "This month at a glance": this month against last for profit, cars sold to customers,
  profit per car, days to sell, dealer/auction sales, car-loan interest, wages and running costs; then stock count,
  money invested, cars over 30 days and car-loan use. One muted line notes that construction and loan paydowns move
  cash, not profit. The headline detail is one line.
- Glossary keeps only trade terms, rewritten short and using the trade word ("Floorplan: a credit line..."). Removed
  everyday entries (Cash, hp, mpg, Paid, Repairs, Where, Lineup, Transmission, Mechanic, Bidding opens at), which also
  drops the help cursor from those labels.
- Trimmed lines that explained the obvious: Market multipliers, staff needs ("higher numbers mean..."), Deal
  guidance and the Accept/Walk explanation, Shop repair-method instructions. The trade-in policy line now states
  what Off actually does.
- Tone rule added to approachability-plan.md.

## Build 52: Bulk actions

Owner request: act on several cars at once, starting with queuing them all for inspection and repairs.

- Sim: `Commands/BulkCommands.cs` with `SendCarsToReconCommand` (fix up or full inspection), `ApproveReconPlansCommand`,
  `PriceCarsAtGuideCommand`, `WholesaleCarsCommand` and `ConsignCarsCommand` (auction value as the minimum, or none).
  Each runs the single-car rule for every car, carries on past cars that can't take it, and reports once:
  `BulkActionStarted`, the usual per-car events, then `BulkActionFinished` with the count done and each skipped car's
  reason. Only an empty list or a bad markup is refused, so a bulk action never raises a `CommandRejected` toast.
- Cars window: a tick-box column (header click ticks all or none), quick picks All / Not fixed up / None, and
  Ctrl-click to toggle or Shift-click to tick a range. With any car ticked, a panel under the list offers Fix up N,
  Full inspection, Approve repairs (only if some wait for an OK), Guide price +% for the ticked cars, Auction N and
  Sell N to dealers. Selling to dealers asks for a second click that shows the total price and profit. Button counts
  only include cars that can take the action; disabled buttons say why.
- Shop: "Approve all N ($X)" next to the summary when two or more plans wait for an OK.
- HUD: per-car alerts inside a bulk action fold into one toast ("Queued 5 cars for inspection and repairs. Skipped 2:
  It's already in recon (2 cars)."); dealer sales total the price and profit.
- Dev: `--pick-cars` ticks every car when the Cars window opens (`--window=inventory`), for headless checks.
- `BulkActionTests`: partial success with reasons, duplicates ignored, approve only waiting plans, reprice only the
  picked cars, wholesale and auction several, empty pick refused.

## Build 53: Bulk bidding at the auction

Owner request: bulk bidding at the auction too.

- Sim: `PlaceBidsCommand(lotIds, pctOfDealerPrice)` leaves an absentee max bid on each lot at a percentage of what
  dealers usually pay (`Guide.AuctionWholesale`), rounded to $25 and never under $100 (`MaxBidFor`). Lots resolve in
  order through the single-lot `PlaceBidCommand`, so a car loan that runs out partway skips the rest with the reason.
  Reports through the Build 52 bulk events; `BulkSkip.CarId` is now `Id` (a car or a lot).
- Auction window: tick-box column on cars still for sale (header ticks all or none), quick picks All / No known
  problems / None, and a panel under the list: max bid on each as a % of what dealers usually pay (default 100%), the
  total if you won every one at your max plus fees, what the car loan has left, and Leave max bids on N. Disabled
  while a car is on the block.
- HUD summary: "Left max bids on 5 cars: you won 3 for $X, other dealers outbid you on 2."
- `--pick-cars` also ticks every lot when the Auction window opens (`--window=auction`).
- `BulkActionTests`: bids on several lots with a closed one skipped, wins never above the max; rounding and range.

## Build 54: Shift- and Ctrl-click picking

Owner bug report: holding Shift and clicking the top and bottom car did nothing. Owner also asked for no tick boxes.

- Cause: Shift-click only ranged from a car ticked earlier, and clicking the already-selected top row raised no
  selection event, so nothing was ever ticked.
- `UI/MultiPick.cs` replaces the tick-box column in Cars and Auction. It reads clicks from the list's `GuiInput`
  (before the list's own handling), like a file list: click picks one row, Ctrl-click adds or removes, Shift-click
  adds every row from the last one clicked (with no earlier click it picks that row). Picked rows are tinted; the
  bulk panel shows once two or more are picked. The quick picks (All / Not fixed up / No known problems / None) stay.
- The Cars list keeps the shown car highlighted in place instead of rebuilding on every click, so picking a car low
  in a long list doesn't reset the scroll.
- Verified headless by sending real click events through the list's input signal (Shift top, Shift bottom = all 8
  picked and the panel shown; Ctrl toggles; plain click resets). Headless viewports don't route pushed mouse input,
  so drive `GuiInput` directly in such probes.

## Build 55: More bulk actions

Owner: keep working (on bulk actions where they make sense).

- Auction: with two or more cars picked, Inspect N ($total) inspects every picked car not yet inspected
  (`InspectLotsCommand`). The summary says how many turned up problems nobody announced.
- Cars: the bulk panel adds Jump-start N (only when some picked cars have a flat battery; `JumpStartCarsCommand`
  skips good batteries with "Its battery is fine") and Take back N from the auction (only when some are consigned;
  `WithdrawConsignmentsCommand`).
- Factory: a How many box (1-20) next to Order. `OrderNewCarsCommand` places that many single orders and keeps the
  ones that fit; the screen says ahead of time when parking or the car loan covers fewer ("You'd get 3: only 3 free
  parking spaces.").
- HUD summaries for each. `BulkActionTests` cover all four.

## Build 56: Buyers Guide and comebacks (Phase 5 begins)

Owner: keep adding features. First piece of roadmap Phase 5 (full-game-plan.md section 10). The ethics layer (hiding
known problems, odometers) waits for the owner's answer to open question 5.

- Every used car has a Buyers Guide: As Is or the store's 30-day warranty (`Car.BuyersGuide`). New stock gets the
  store default (`GameRules.DefaultBuyersGuide`); change one car in its details or several from the Cars bulk panel
  (`SetBuyersGuideCommand`, `SetBuyersGuidesCommand`). Factory-new cars carry the maker's warranty.
- Customers value a warranty car 5% higher (`Comebacks.WarrantyPremium`).
- At a retail sale `Comebacks.RecordSale` keeps what can bring the buyer back (`MarketGuide.HiddenProblems`): defects
  nobody found and undiagnosed failing parts (60% chance within 30 days), patched parts (50%), and on a warranty sale
  worn parts too (8%). Known problems were priced in and shown, so they never come back.
- Daily: a problem that shows up is a comeback. Under warranty the store pays (ledger category `Comebacks`,
  reputation +0.003). As Is: paid as goodwill up to `GameRules.AsIsGoodwillLimit` (default $250, reputation +0.005),
  otherwise refused (reputation -0.03). Sales are forgotten after 30 days.
- UI: Buyers Guide buttons in car details and the bulk panel; Money > Store policies sets the default guide and the
  goodwill limit; Money shows comeback costs (in profit, and an Overview row); a toast per comeback; a one-time
  Comebacks intro card (`Unlocks.Comebacks`); glossary entries Buyers Guide and Comeback.
- Save v14: car guide, store policy, pending sales (`SoldCars`). Older saves load As Is with defaults.
- Balance (`BalanceReport.Buyers_guide_as_is_vs_warranty_over_six_weeks`, 6 seeds, demo store, 42 days): a warranty
  adds about $70-125 a sale and costs about $65-105 a sale in comebacks: roughly even on average, so it pays on clean
  cars and loses on tired ones. Fixing cars up first cuts As Is comeback costs from $26 to $15 a sale.
- `ComebackTests`: what a sale remembers, wear only under warranty, warranty pays, goodwill and refusal, window,
  defaults, save round-trip.

## Build 57: Disclosure and its consequences

Owner answer to open question 5 (hide known problems?): "Yes, with consequences".

- Each used car has a disclosure choice in its details: Tell buyers (default) or Keep quiet (`Car.DiscloseProblems`,
  `SetDisclosureCommand`). It shows when the store knows about a problem.
- Customers value a car through `MarketGuide.BuyerValue`. When the store tells them, that is the normal guide price
  with known repairs taken off. When it keeps quiet, buyers value the car as if it were clean.
- On a test drive a customer can still find a known defect the store kept quiet about (the defect's normal
  find-on-test-drive chance). They take 1.5 times the repair off their limit, reputation drops 0.01, and the HUD
  says so (`ConcealedProblemSpotted`).
- At the sale, known problems the store didn't mention join the comeback list as `Concealed` (60% chance within 30
  days).
- As Is doesn't cover a concealed problem that comes back: the store pays 1.5 times the repair for the repair and
  the buyer's costs, and reputation drops 0.04.
- 40% of those buyers complain to the state. The fine is $750 times the number of complaints in the last year, and
  the third complaint suspends the dealer licence for 7 days, with no customers until it ends (`ComplaintFiled`,
  `LicenceSuspended`, `Comebacks.Suspended`).
- Money's summary line shows complaints this year or the suspension. There is a HUD toast for each consequence.
- Save v15 adds car disclosure, complaint days and the suspension end day. Older saves load with every car told and
  no complaints.
- Balance (`BalanceReport.Disclosing_vs_hiding_known_problems_over_six_weeks`, 6 seeds, 42 days):
  - Keeping quiet on every car earns about $430 more in sale profit per run.
  - It costs about $940 per run in comebacks and fines, against $260 when the store tells buyers.
  - It brings about 2 complaints per run, and reputation ends at 59% against 63%.
  - So hiding loses money on average, and is a gamble on single cars.
- `DisclosureTests`: buyer value, what a sale remembers, the 1.5× payout even As Is, fines of 750/1,500/2,250 then a
  suspension, complaints expiring after a year, no customers while suspended, save round-trip.

## Build 58: Staff needs fix and the game log

Owner: "make sure we have thorough logging of everything in game. We're still having problems with our staff not
taking care of their own needs."

- **Game log.** `Simulation.Log` (`Core/SimLog.cs`) records:
  - every event and every command, including refused commands and the reason;
  - each staff task change, with the person's needs and how far they are walking;
  - each person's lowest needs and breaks taken at the end of the day;
  - a daily summary: cash, car loan, cars, the shop queue, staff, reputation and the day's charges.

  The last 20,000 lines stay in memory. It never reads randomness and isn't saved. The game streams the log to
  `user://logs/game-<time>.log`, keeping the newest 10 files (`GameLogWriter`; the path is printed at start). On
  Windows that's `%APPDATA%/Godot/app_userdata/<project>/logs`.
- **What the log showed.** Staff did take breaks, but walks of 40-120 m took 30-100 game minutes each. People walk
  at an on-screen pace while the clock runs fast. In the large store a salesperson spent hours a day walking, and
  their needs drained all that time; one took 2 hours to walk a customer to the office and finished the day with
  bladder 15.
- **Fix 1:** needs only run down while staff are standing at something. They pause on any walk, not just the walk
  to a break.
- **Fix 2:** a mechanic in the middle of a long timed job (inspecting, repairing, cleaning) who drops 15 under the
  break threshold now puts the job on hold, takes the break, walks back and finishes it (`StaffTask.ReturningToJob`,
  `StaffMind.ResumeTask`). Before, a long car meant no break all day. At closing the lift is freed as before.
- Staff window: "Back to work".
- `StaffNeedsTests`:
  - The no-bad-days check now covers 7 store/seed combinations, including three seeds of the large store, and
    explains a failure from the log.
  - New: a mechanic's mid-job break, and the log contents.

## Build 59: Trims

Owner: "the trims are partially implemented. i dont see trims detailed in the wiki?" Before this build, every model
year was a single "Base" spec.

- **Trim count.** Each model year now comes in 1 to 4 trims (new content file `game/data/trims.json`).
  - Hatchbacks have 1-3, sedans 2-4, pickups 2-3.
  - Orphan and emerging makers have one fewer.
  - Seed 7 in 1985: 8 models with one trim, 6 with two, 15 with three, 1 with four.
- **Trim levels.** A level sets the price over the base car (+9%, +20%, +36%), its share of sales and its standard
  equipment. There are 18 items, each with a first year and the bodies it fits; for example, the trip computer
  arrives in 1980 and the vinyl roof is sedan-only.
  - The top level gets the next bigger engine.
  - About a third of models with 2+ trims get a sporty top trim (GT / Sport): a bigger engine, a manual gearbox,
    sport equipment and +18%.
- **Badges.** Badges come from a ladder for the maker's nation and body (US "Custom / Brougham / Limited", Japan
  "DX / LX / SE", Europe "L / GL / GLS"). The base car is often unbadged.
- **Badges stay fixed for a model's whole run.** Trims use their own random stream, seeded from the career and the
  model. Adding them leaves the rest of the catalog unchanged: base specs keep their ids (`..._base`), engines and
  prices. Existing saves load with every car as its model year's base trim.
- **Each trim is its own `ModelYearSpec`** (`TrimLevel`, `SportTrim`, `Equipment`), so everything that already
  values cars by spec picks it up with no extra code: used stock, auction lots, the price guide and factory orders.
  - `WorldCatalog.FindSpec(model, year)` returns the base trim; `TrimsOf(model, year)` lists them all.
  - The model's sales are split between its trims.
- **Names.** A car's name now includes the trim badge ("1983 Halden Corsa GL").
- **Wiki.**
  - Each model page has a Trims section for its latest year: price, power and standard equipment per trim.
  - Specifications are grouped by year, with every trim's engine, gearbox, power and price.
  - Each trim's page has "Trim and equipment" (which trim it is, its standard equipment, and links to the other
    trims that year).
  - A car's own page lists its trim and equipment.
  - The model-year database lists each trim. The world log notes each model year once, not once per trim.
- **Car details:** the spec line ends with the trim and its equipment.
- **Not yet:**
  - per-car options beyond the trim's standard equipment;
  - buyers preferring equipment by segment (a stripped luxury car is hard to sell);
  - A/C and power windows as failure points;
  - picking a trim when ordering from the factory (each trim is listed separately).
- `TrimTests`: trim counts, base first and cheapest, badges stable across years, equipment year and body rules,
  deterministic, names, higher trims worth more used. `BalanceReport.Trim_lineup_sample` prints a lineup.
- `DealTests.A_counter_within_their_limit_is_accepted` now counters at the effective limit: the new random sequence
  gave its seed a trade-in deal, where the buyer's limit is lower.

## Build 60: A fix-up checks every part

Owner: "how do we even inspect and learn these part's conditions? we need it to when we run a fix on cars, they do a
full inspection or something." Before this build the inspection only recorded parts it found failing, so every
sound part stayed "Not checked" for good, even after a Full inspection.

- Every inspection now takes a reading of each part it didn't flag (`DiagnosticEngine.RecordReadings`):
  - A regular fix-up inspection gives the mechanic's reading (`PartKnowledge.Checked`, `PartState.CheckedHealth`,
    rounded to 5). On a sound part it lands within about ±4 for a skilled mechanic and ±14 for a novice.
  - A fault nobody flagged reads 55-75: it looks fine, which is what a missed problem is.
  - Parts already suspected from symptoms stay "Might be bad".
  - A Full inspection measures every sound part exactly (`Verified`).
- Car details: "~70%  Looks OK" or "Looks worn" for a reading, and a line above the list explaining "~" and Full
  inspection. System health bars count readings.
- Save v16 adds `CheckedHealth`. Older saves keep their parts as they were; the next inspection fills them in.
- `InspectionReadingTests`: no part left unchecked and readings close to the truth; a Full inspection is exact;
  missed and suspected parts; save round-trip.

## Build 61: Generation labels

Owner wanted vehicle generations separated like Wikipedia, without Roman numerals in the model name.

- Models keep the plain name across generations. The Wiki subtitle reads, for example,
  "Second generation (TH20; 1981–1987)", with "present" while the generation is current.
- Each model page links every generation of that maker's nameplate and body style. Database model and
  model-year rows, model links and model search results add "(2nd gen.)" when needed to tell generations apart.
- Platforms use a chassis code: maker initial, name initial and generation times ten ("TH20 platform").
  Nameplates sharing an initial use a second letter, extending further only if those still collide.
- Display metadata is rebuilt after each model year. `VehicleModel.CatalogName` preserves the old unique name
  for seeded name selection and IDs; random draws, model IDs and specs are unchanged. No save migration.
- `GenerationLabelTests` compares model IDs and full specs against snapshots captured from Build 60 for three
  seed/year pairs (including 2005), and checks generation order, incremental generation, chassis codes, ordinal
  words, dates, Wiki links and database badges.

## Build 62: More names across careers

- New careers draw fictional manufacturers and engine badges from regional word lists. Sedans, pickups and
  hatchbacks have separate nameplate pools. Each nameplate carries through to its later generations.
- Engine badges are unique within a career, and transmission families have individual codes alongside their
  gear counts and type. Rival dealers get seeded businesses, owners and towns. Auction bidders come from the
  career's rival roster. Hiring candidates also draw from a larger pool of first and last names.
- Across 24 test careers, two careers shared an average of 0.62% of engine badges (with displacement removed),
  0.45% of vehicle nameplates, 0.20% of manufacturer names and 0.15% of rival dealership names.
- Save v17 records the naming revision. Existing careers continue on their original name lists and keep their
  rival and auction history. Catalog IDs and specs stay deterministic. Future pool edits require a new naming
  revision so saved careers can keep rebuilding their original names.

## Build 63: Mixed parts orders

- In Market > Parts and stock, select a part type and set Units to order. The list shows each quantity under
  To buy, and the checkout button shows the total. Buy 1 and Buy 5 still work for quick purchases.
- A mixed order checks cash, shelf space and the displayed price again at checkout. If the purchase cannot
  go through, cash and stock stay intact, and the draft remains available to edit. A successful order places
  all kits on the shelves, posts one Shop expense, and clears the draft. No save migration is needed.
- Tested mixed orders, cheaper live prices, rejected orders with insufficient space or cash, invalid lines,
  price increases and saved stock. The Market checkout also passed a headless UI check.

## Build 64: Move several cars on the lot

- In Cars, pick multiple cars and click Move. The window closes so you can choose the first empty parking
  space on the map. Hovering shows the proposed spaces. Right-click cancels and keeps your selection.
- Cars go into the chosen space and then the nearest empty spaces of the same type on that floor. Reserved
  spaces and spaces vacated during the move are excluded. Cars that cannot move, or that run out of spaces,
  are listed in the summary. A porter on shift handles the reserved moves; otherwise the cars are parked
  immediately. Queued moves follow the existing save behavior and return cars to their previous stalls on load
  when those stalls are still available.
- Tested destination shortages, an occupied destination, skipped cars, and porter completion. The Cars-to-map
  workflow passed a headless UI check.

## Build 65: Right-click actions

- Right-click a car on the lot or a row in Cars for relevant actions such as opening details, parking,
  repair work, jump-starting, and guide pricing. Right-click a picked row to act on the picked group, or a
  different row to act on that car alone. The selection stays intact.
- Right-click an Auction row to view the lot, buy an inspection at the shown price, or open live bidding.
  Right-clicking a picked lot offers inspection for the group. Closed lots offer viewing only.
- Menus share a single HUD popup, accept keyboard navigation, and use the same simulation commands as the
  panels. Escape dismisses the menu. Right-click still cancels parking placement and Build mode tools.
- Verified the lot, Cars and Auction workflows in headless Godot, including menu dismissal and activation.

## Build 66: Context actions across the game

- Context menus now cover lot cars and people with available actions, placed objects and parking spaces,
  idle Build mode walls and tools, and rows in Cars, Auction, Shop, Staff, Market, Factory orders, Wiki and
  Money. Deals link to their car details and offer a confirmed Walk away action.
- Cars keeps Fix up, Move and adjustable bulk pricing visible. The Actions button and right-click share
  the secondary actions, including full inspection, repair approvals, warranty changes and selling. Car
  details, Staff and Market also offer an Actions button, so the moved controls are reachable without a mouse shortcut.
- Selling to dealers, dismissing employees and removing placed items ask for confirmation. Market quick
  buys honor the displayed price, and quick adds go into the existing mixed order. Right-click still cancels
  an active placement or build tool. No save-format change.

## Build 67: Return to the car or auction lot

- A won auction lot can open its purchased car in Cars. Car details and context menus open the specific
  repair plan or Wiki article. Auction lots also link to their Wiki specs, and owned-car articles link back
  to Cars. The destination title bar has a return button for the panel you came from.
- Returning restores the selected item, list and detail scroll, and the origin's sort, filters, picks or bid
  draft where applicable. Links can be followed several steps deep, so returning from Shop to Cars still
  leaves the original auction return link. An expired lot opens the current auction instead.
- Headless Godot exercised the nested auction, car, Shop and Wiki links and restored a changed Wiki search
  filter, row selection and nonzero scroll positions. Navigation state belongs to the open UI session.

## Build 68: Keep your place in live lists

- Cars, Auction, Shop, and Wiki preserve the first visible row and its vertical position when their lists
  refresh. At the top of a list, new top rows remain visible. A new auction week starts at the top.
- Selecting another auction lot updates the details without rebuilding the list. Opening a linked car or
  repair plan scrolls its selected row into view. Return links still restore the position you left.
- Headless checks selected and inspected a lot without shifting the list, opened an off-screen car from
  a won lot, and sold a car above the viewport while keeping the same Cars row in view.

## Build 69: Find cars and people and skip the night

- Double-click a row in Cars, Shop, Staff, Wiki or an active deal to find the corresponding car or person
  on the lot. The camera switches floors if needed, zooms in and briefly highlights the target. Windows roll
  up so the lot is visible, and off-lot targets show a message. Double-clicking an open auction lot selects
  it for viewing. Use Enter or the bid button to enter the live auction.
- Added 8× speed on 4. Next day (N) and optional Auto skip advance to the next scheduled opening after the
  store closes and the lot clears. Skip can be stopped mid-way and respects days the dealership is closed.
  Ordinary simulation ticks still run overnight, including the 2 a.m. theft check. The opening message
  reports cars stolen during the skip. Auto skip starts off each session. No save-format change.
- All 294 simulation tests passed. Headless Godot checks covered locating a car, a staff member and a
  customer, selecting a lot without entering live bidding, 8× speed, and both manual and automatic skip.

## Build 70: Dealership Desk

- Open Desk from the dock or with O. Needs attention brings together active negotiations, pending repair
  approvals, parking shortages, flat batteries, ageing stock, staff problems, and financial warnings. Its
  filters narrow the queue. Actions open the exact record, and double-click or right-click can locate cars
  and people on the lot. Back to Desk restores the filter and selection.
- Trading history shows retail units sold, gross profit on those sales, and net cash movement for the last
  seven days. Choose a day for sales, thefts and payments. History is read from the saved dealership ledger.
- The game builds with zero warnings. Headless Godot checked live-deal and Money links, their return paths,
  and populated day and transaction tables.

## Build 71: Find and work on matching stock

- Cars can search by year, maker, model, trim and body style. Status filters cover stock that needs attention,
  display cars, shop work, parking, off-site cars and ageing inventory. Ctrl+F focuses the search box.
- All shown picks only matching rows. Cars leaving the results leave the bulk selection, and fleet-wide
  pricing stays hidden while only part of the fleet is visible. Exact links still reveal their target, and
  returning to Cars from a linked panel restores its original filters.
- Headless Godot verified search focus, matching model years, bulk repricing only on visible results,
  empty-result handling, and opening a won auction car through an incompatible filter.

## Build 72: Named saves and Continue

- Menu → Save game creates a named checkpoint. Existing names prompt before replacement, including case
  variants. F5 and F9 keep a separate quicksave slot. Save writes stage a temporary file next to the target
  and move it into place only after the write completes. Existing save formats still load.
- The title screen's Continue button opens the newest readable save. Load Game lists saves from newest to
  oldest and shows their dealership, date, cash and stock before loading.
- An isolated headless session created two named saves and a quicksave, canceled and confirmed replacement,
  verified the quicksave was untouched, and resumed the newest valid save with a newer damaged file present.

## Build 73: Keep the Dealership Desk within reach

- The full **Dealership Desk** button sits beside Live and Build and stays clickable in both modes.
  Opening it while building leaves the clock paused. The dock now reserves enough height for both rows
  of time controls, keeping the buttons and windows clear of the bottom edge.
- Jump-start a car directly from a Desk row or start every flat battery in the current queue results. Theft
  alerts open the exact day in Trading history, repair alerts open the relevant plan in Shop, and parking
  alerts open the affected car.
- A headless check sent mouse clicks to the dock in Live and Build, verified Build kept the clock paused,
  cleared flat batteries from the queue, and opened a real theft record from its alert.

## Build 74: Resizable panels, display settings, and automatic mornings

- Drag the lower-right grip of a panel to resize it. Contents scroll when the panel is smaller than its
  layout. Rolling it up preserves its expanded size, and detached panels are fitted back on screen after
  a display change.
- Settings → Display offers windowed presets from 1280×720 to 3840×2160, including 2560×1440 and 3440×1440.
  Fullscreen follows the monitor resolution, and a separate game and UI scale applies to both modes.
  Preferences are stored in `user://settings.cfg`.
- The game automatically skips to the next scheduled opening when the store is closed and the lot is clear.
  The Next day and Auto skip controls were removed. Pause and Build still stop time, and theft and other
  overnight events run normally.
- Headless checks exercised the 1440p preset, scaling, dragging to shrink and grow a panel, scrolling and
  rolling it up, fitting it after a display resize, and automatically reaching the next opening with a
  seeded overnight theft included.

## Build 75: Active sales floor and a clearer Desk

- Salespeople approach shoppers before they finish browsing. They prioritize customers already waiting for help,
  then greet new shoppers and walk them to reachable cars of the desired type and within their price range.
  Customers still decide whether to test-drive and buy. If a recommendation falls through, they can resume browsing.
- Staff walking has its own pace. Even when tired, staff walk faster than customers. Porters with more moves queued
  can start their next job after dropping off the previous car, without walking back to their post.
- The Desk shows current visitors, retail units sold today, and salespeople on shift at a glance. Needs attention
  lists owner actions with category counts. Sales floor shows what visitors are looking for, their progress and
  who's helping them, with map shortcuts and links to open negotiations. Trading history remains available.
- Shop is now **Repairs** in the dock, its panel, and linked actions. K still opens it. No save-format change.
- The full headless check passed all 298 tests. A separate UI check opened the Desk during a negotiation,
  located the assigned salesperson from Sales floor, and opened Repairs from the dock.

## Build 76: Close the deal when its salesperson is let go

- Review of Build 75 found no problems in the new sales floor logic. It did turn up an older bug: letting a
  salesperson go during a negotiation left the deal open with nobody to sign it. The deal stayed in the Deal
  window and on the Desk indefinitely, and a second salesperson could open another deal for the same car.
- `FireCommand` now closes the salesperson's open deal and publishes `DealFellThrough` before returning the
  customer to the queue. New test `Letting_the_salesperson_go_mid_deal_closes_the_deal` fails without the fix.
- The full headless check passed all 299 tests. No save-format change.

## Build 77: Give staffed lots room to earn a profit

- Route 9, Crossroads and Regional have local traffic and shopper budgets that fit their stock. Bigger
  selections still attract more shoppers beyond 24 parked cars, with diminishing returns. The Market
  shows the typical shopper budget, and the default starter market keeps its existing traffic and budget.
- Daily interest starts at 0.22% before market adjustments. The existing aging and loan paydown dates
  still apply, so slow stock remains expensive.
- The starter goals teach selling a car before taking on payroll and explain when a salesperson is worth hiring.
- Headless tests cover buying and restocking profitably on the default three-space lot, the first
  eight days of each premade business, and four short months of restocking the flagship. In additional
  48-day runs, a managed flagship gained about $9,900 to $59,100 in equity across three fresh seeds.
  Restocking and repricing to 25% above guide lost about $65,000 to $89,000 across the same seeds.
- Saved games keep their scenario and use its current market settings. No save-format change.
- The full project check passed 306 tests. The default career and the Regional Market launched headless.

## Build 78: Finish long repairs and review expensive estimates

- Mechanics pick up inspections, repairs and cleaning where they left off after closing or loading.
  A repair longer than one shift can finish and bill once. Save format v18 records the current shop
  step and its remaining work. Older saves load with queued work starting at the next unfinished step.
- New stores ask for approval when a repair plan costs more than 25% of the car's guide retail value.
  Players can set another limit in Repairs. Saved stores keep their repair policies.
- The car card compares an immediate dealer sale with customer sales at guide, with and without repairs.
  Repair estimates include cleaning and carrying cost. The warranty description distinguishes what a
  buyer might offer from the asking price the player sets.
- Across three 48-day Route 9 runs, fixing overnight progress changed two losses from repairing every
  used car into gains. Reviewing estimates above the new cutoff, repricing after work, and passing on
  poor repairs increased ending book equity in all six paired Route 9 and Crossroads runs.
- In six fresh 64-day comparisons, the approval policy improved equity in five and all six stores gained
  equity. All 309 simulation tests passed, and Route 9 launched into Repairs in headless Godot.

## Build 79: Show what a trade leaves in cash

- The Deal window shows the cash change at the quoted price after repaying the car loan on the sold
  car and paying for the trade-in. Players can compare keeping the trade and selling it to a dealer
  at that same price. The cash quote is separate from the deal's estimated profit.
- In all three 64-day Crossroads comparisons, wholesaling every trade earned less equity than keeping
  accepted trades. On a Route 9 stress test with starting cash reduced from $25,000 to $6,500, selling
  trades whenever a dealer offer would cross the zero-cash line helped one seed and sent another into
  bankruptcy earlier. Salespeople still keep accepted trades by default. Owners can make the choice
  on each deal with the cash comparison.
- Regression cases check the actual cash from signing against the quote for keeping, wholesaling and
  declining a trade, including a sandbox sale. All 313 simulation tests passed, and the trade-in preview
  launched headless. No save-format change.

## Build 80: Warn about upcoming bills and honor markdowns

- Money estimates the next seven days of wages, upkeep, interest, and scheduled car-loan paydowns at
  today's costs. When cash is positive but those bills exceed it, the HUD and Dealership Desk link to
  Money. Sales, purchases, and surprise expenses can move the balance before the bills arrive.
- Deal calls out a negative cash balance after signing. Dealer-sale confirmations show what the
  dealer pays and what cash changes by after the loans are paid off.
- Salespeople honor an owner-posted price below cost, including when the former negotiation minimum
  was higher than the buyer's budget. They stop discounting at that posted price.
- In the weakest 64-day Route 9 run with $6,500 starting cash, markdowns when bills exceeded cash
  lifted retail sales from 27 to 51 and reduced the equity loss from about $13,200 to $2,400.
  Another seed earned more by holding its prices. A thin balance is a signal to review stock and
  deals, and prices still require the owner's judgment.
- All nine managed 48-day runs across the three premade lots gained equity on their shipped starting
  balances. All 315 tests passed, and the Money screen and trade-in preview launched headless.
  No save-format change.

## Build 81: Fair repair quotes for outsourcing and your own bay

- A specialist's quote no longer prices every part that might cause a broad known symptom. "Engine
  runs rough" was quoted as seven candidate parts ($3,522); it now uses one symptom estimate ($567)
  unless the mechanic has diagnosed the exact part, which takes precedence. Hidden faults still never
  affect the quote. Outside shops keep their labor charge and 35% markup.
- Your own mechanic is paid through payroll, so in-house repair estimates now charge parts only
  (previously parts plus $20 an hour on top of wages). A Parts Room kit is charged once. Repair plans
  approved in an older save keep the bill they were approved at. No save-format change.
- A successful outside repair completes the starter goal "Fix up a car", and the goal and car card
  explain the specialist option.
- 128-day starter careers that fund their own growth: all six outsourcing runs reached 12 spaces and
  gained $8.6k–$43.1k book equity. Before the fix, three of six careers that built an early $6,940
  bay were stuck at 6 spaces and lost $5.3k–$15.5k; afterwards all six reached 12 spaces and gained
  $12.7k–$36.9k. Outsourcing still earned more in four of six seeds at 12 spaces. Over 176 days at
  24 spaces, a bay and outsourcing finished within about $9k of each other and the bay won two of
  five comparable seeds, so a bay pays off at volume rather than as a first purchase. Outsourcing lots
  paid more for comebacks over those 176 days ($17k–$20k against $7k–$16k with a bay). This is
  because a specialist only works on its own area, while a fix-up checks every part (see Build 82).

## Build 82: Say what a specialist doesn't check

- Confirmed over ten 176-day careers: cars sent to a specialist came back about as often as untouched ones
  ($104–$242 of comeback cost per sale, against $48–$136), while cars fixed up in your own bay almost never did
  ($0–$8). Shocks and exhaust are the usual culprits. A specialist only repairs its own area.
- The tradeoff against a mechanic's wages is intended, so no numbers changed. The car card and the Specialist
  glossary entry now say that nothing else gets checked.

## Build 83: Flag stale prices on the Desk

- Stale asking prices quietly strangle a lot. Over 1,000 days at Crossroads Auto, a scripted owner who bid at
  auction but never repriced ended with $11.7k cash and 1,204 sales. Bulk-pricing at guide +8% every 8 days
  ended with $2.16M and 3,744 sales.
- The car card already said "Price too high" (over 12% above the guide), but the Desk's Needs attention list
  only showed cars once they had aged. It now lists "Priced above market" for used cars on a stall past the
  same 12% line, with the asking price, the guide and days in stock. One car gets one of the two items.
- The item has a "Price at guide +8%" button, and "Price N shown" reprices the whole filtered list.
  Factory-new cars are left out; they open at sticker price. No save-format change.
- Checked headless with a save holding four overpriced cars: four items appeared and the bulk button
  cleared them.

## Build 84: Take a waiting car back out of the repair line

- A car goes off sale the moment it is sent to the shop, including while it waits its turn, and nothing could
  call it back. One bulk "Fix up" could pull much of a lot off sale for days.
- Cars no mechanic has started on can now come out of the line: from the car card, the car menu (one or many),
  and the Shop window ("Take N out of line"). Work that has started stays. No save-format change.
- The bulk button, the "Fix it up" explanation and the queued-car text now say waiting cars are off sale.
- Measured at Crossroads Auto (8 seeds, 96 days, sending every used car and leaving estimates over the
  sign-off line alone): a long line averaged about 4 cars in the shop and $119k equity gain, a two-car line 0.6
  and $136k, and letting the mechanics go $174k. Repair numbers are unchanged; whether fix-ups should earn
  more, or waiting cars should stay on sale, is open for the owner.

## Build 85: Cars stay on sale while they wait for a mechanic

- Owner's call. A queued car now stays parked, visible to shoppers and sellable until a mechanic reaches it.
  It goes off sale only when work starts. This also applies to approved estimates and parts that have arrived.
- A car with a shopper at it (waiting, with a salesperson, in a deal) is left in line and the mechanic takes the
  next one. A car that sells, or is wholesaled, consigned or sent to a specialist, leaves the line.
- Half-done cars stay in the shop overnight and through a save. Loading an older save puts cars that were only
  waiting back on sale. No save-format change.
- Taking a car out of the line now just cancels the repair. Approving an estimate for a car that is at auction
  or a specialist is refused; before, it pulled the car into the shop.
- Sending every used car at Crossroads Auto (24 seeds, 96 days, long line): equity gain went from $118k to
  $140k. Having no mechanics averaged $175k, so fixing everything still does not pay.
- Repairing only recommended cars showed no clear change (Route 9, 48 seeds: +$1.4k ± $5k; Crossroads,
  24 seeds: -$9k ± $11k). More cars now sell before their repair (Route 9: 31% of those sent, up from 20%).
- 48 random-action careers found no new problems.

## Build 86: Start auction bids at 110% of the dealer price

- Owner's call. The bulk "max bid on each" field and the single "Leave max bid" field started at what dealers
  usually pay. A limit there mostly wins the cars other dealers passed on: 31% of lots, paying 127% of true
  retail, against 99% and 95% for live bidding up to 10% over (`BalanceReport.Auction_strategies`).
- A scripted owner leaving max bids at 100% instead of 110% gained $36k against $77k at Route 9 (24 seeds) and
  $30k against $189k at Crossroads Auto (12 seeds) over 96 days. 105% gave $75k and $126k.
- Both fields now start at 110% (`PlaceBidsCommand.DefaultPctOfDealerPrice`). The player can still change them,
  and a max bid still pays one step over the next-best dealer, not the limit. No save-format change.

## Build 87: Say what bankruptcy does

- A bankrupt store gets no more shoppers, but the only message said the bank had stopped lending for cars.
- The alert, the line under cash in the HUD, the Desk and Money now say customers have stopped coming. The Desk
  item gives the ways on: load a save, start a new career, or turn on Sandbox in Money.
- Text only. Checked headless with a saved bankrupt store. No rule or save-format change.

## Build 88: A repaired car's price goes up with it

- Owner's call. A finished repair left the old sticker in place, so most of the value it added was never asked for.
  Now, when a repair finishes (our shop or a specialist), the price rises to keep the markup or markdown it was set
  with, applied to what buyers think the car is worth now. It never comes down on its own, and factory-new cars are
  left alone. The alert says "Price up from $X to $Y".
- Each car records what it was worth when priced (`Car.PricedAtValue`, save v19). Older saves have no record, so a
  car keeps its price after repair until it is priced again.
- Measuring the markup when the shop started instead was tried and rejected: a fault found on a test drive leaves the
  sticker high against the value, and multiplying that took a $1,595 car worth $1,775 to $9,395.
- 24 seeds, 96 days, prices also refreshed to guide + 8% every 8 days, against no mechanics. Recommended repairs only:
  Crossroads -$16k to +$21k (±$10k), Route 9 -$9k to -$1k (±$6k). Every used car: Crossroads -$9k to +$8k (±$14k),
  Route 9 -$22k to -$4k (±$7k). About 4% of recommended repairs still end more than 12% over the guide.

## Build 89: Light the premade lots' parking

- Owner's call. The premade stores put their light poles at the first legal spot, mostly along the road:
  Crossroads Auto's six lit none of its 36 parking spaces, Route 9 lit 8 of 10 and Regional 56 of 128.
- Poles now stand in the gaps beside each parking row until every outdoor space is lit: Route 9 has 2, Crossroads 8,
  Regional 32. Upkeep is $3 a pole a day, so $6, $24 and $96. New careers only; existing saves keep their poles.
- Thefts over 96 days without restocking (8 seeds): Crossroads 3.9 to 0.9, Route 9 0.6 to 0.3, Regional 3.0 to 2.0.
  With restocking (24 seeds) Crossroads ends about $21k ahead and Route 9 is unchanged.

## Build 90: First playtest fixes

- Owner's playtest report. Space now pauses even when a list or button has focus or the auction window is in front.
  It still types in text boxes, and still bids while an auction is running (a bid pressed just as the sale ends is
  ignored for 1.5 seconds instead of unpausing).
- The mouse wheel over a window no longer zooms the map when a list is already at the end of its scroll. Lists no
  longer jump to rows as you type, which swallowed game shortcuts.
- A middle-mouse drag that starts on the map keeps moving the camera while the pointer crosses a window.
- Double-click a car's picture to find it on the lot. Double-clicking a car's name or row now opens its details.
  People have no picture, so their names still find them.
- Finding something no longer minimizes the windows. The camera aims at a part of the screen they do not cover.
- Presentation only; no rule or save-format change. Checked headless with injected input.

## Build 91: Take cars off sale

- Owner's request. Parking spaces are now marked For sale (every existing space), Waiting for repair, or Off sale.
  Shoppers and salespeople only deal in cars parked in a For sale space and not taken off sale
  (`Simulation.IsForSale`). Off-sale cars draw no visitors and still cost loan interest.
- "Take off sale" and "Put back on sale" work on one car or a group, from the car card, car menu and Cars window.
  A porter moves the car to a space that fits if one is free. If none is, it stays and an alert says so.
  A car someone is already buying cannot be taken off sale. Moving a car into a For sale space puts it on sale.
- A car off sale and in line for the shop waits in a repair space. Other queued cars stay on sale, as before.
- Build mode's Lot tab marks spaces by click or drag. The map tints repair and off-sale spaces and tags their cars.
  The Desk lists cars sitting in a space where they cannot be sold although nobody took them off sale.
- Moving a parking space now keeps what it is for. Save v20; older saves load with every car on sale.

## Build 92: Sortable lists, exact numbers, and Space from any window

- Owner's playtest requests. Click a column title to sort any list: up, down, then the usual order again.
  Column widths were measured against their contents; long car names are shortened ("'81 Maker Model") and
  the full text is on hover. The Desk's payments show the car and what the money was for.
- Number boxes take any whole number, such as a 108% auction bid. Their arrows still step in larger amounts.
  Auction maximum bids still round to the nearest $25.
- Ctrl+A picks every row shown in Cars and Auction, the two lists with group actions. Ctrl no longer pans.
- A search box kept the keyboard until you clicked the map, so Space typed instead of pausing. A click anywhere
  else now leaves a text box, an empty box lets Space pause, and Enter leaves the Cars search.

## Build 93: Supply grows with the store; shoppers seek help

- Owner's requests. The auction list grows from 12 cars with for-sale spaces and cars sold (the Regional lot
  starts at 71, cap 90). The hiring list grows from 9 applicants the same way (cap 24), at least three per job.
  Walk-ins rise by up to half as cars are sold, and large lots hold up to 70 shoppers. All in `balance.json`;
  the auction numbers are provisional until there are several auction houses.
- A shopper who finds a car at a price they'll pay, or finishes looking, goes to a free salesperson, who comes
  partway. With everyone busy they wait in the showroom (or sales office), and still catch whoever frees up on
  the way. A lot with neither has them wait by the car, as before.
- Ten-seed first month, before and after: Route 9 +$3.6k to +$4.9k (losing starts 2 of 10 to 0), Crossroads
  +$13.2k to +$14.2k, Regional +$34.8k to +$32.4k.

## Build 94: What may be on sale

- Owner's requests. A car in the repair line, waiting for the owner's OK or waiting for parts is off sale and moves
  to a repair space if one is free. This reverses Build 85, where queued cars stayed on sale.
- **Skip repairs** drops a plan that is waiting for an OK or for parts, on one car or several.
- New arrivals (auction, trade-in, factory excluded) below the store's standard are held off sale. The standard is
  set in Cars under New arrivals: a minimum condition (starts at 50, "fair") and, optionally, no known problems.
  Held cars go on sale by themselves once repairs bring them up to it, or when the standard is lowered.
- A scenario's starting stock is on sale as it is. About 7% of auction cars fall below the default.
- A car a shopper is in the middle of buying can't be sent to repairs.
- Save version 21.

## Build 95: Drag a box and act on it

- Owner's request, after Software Inc's box select. In Live mode, drag from empty ground (or Shift-drag from
  anywhere) to select the parking spaces and cars in a box; right-click inside it for the actions. The menu narrows
  to **only parking spaces** or **only cars**. Spaces can be marked For sale, Waiting for repair or Off sale;
  cars get the same bulk actions as in the Cars window. Esc or a click elsewhere drops the box.
- People, furniture and walls are not selected.
- A car standing in an Off sale space now reads "Off sale" and is offered only "Put on sale", and the Desk no
  longer lists it as a problem.

## Build 96: Design the living industry, charts and car history

- Design only, for the owner's approval: [living-industry-design.md](living-industry-design.md). Rival dealers and
  manufacturers with real books that can fail, records and charts for your own and other companies, and VINs with
  ownership and damage history hidden as it was in the era.

## Build 97: The auction lists more cars than the lot holds

- Owner's rule: the weekly list is 125% of the store's parking spaces of every kind, rounded up, never under 12
  and never over 500. It replaces Build 93's growth for the auction; cars sold no longer lengthens it. New spaces
  count from the next weekly list.
- Regional goes from 71 to 160 cars, Crossroads lists 45, Route 9 13.
- Measured, not changed: nothing stops a bid when there is no space. Bidding on every car at the 110% starting bid
  won all of them in 8 of 9 seeded starts (the ninth ran out of loan for one), and no car was outbid.

## Build 98: No bidding without a parking space

- Owner's call: the auction refuses a bid once every parking space is spoken for. This covers a max bid, a bulk bid
  and bidding live, including when a trade-in takes the last space while a car is on the block.
- Every car you own takes a space, wherever it is (parked, in a bay, at a specialist or waiting off site). A car
  sent to auction to be sold does not.
- The auction window says how many more cars you can park. A bulk bid says when more cars are picked than there is
  room for, and stops once the spaces are filled.
- Trade-ins and factory orders are not limited. They, and an unsold car coming back from auction, can still leave
  a car waiting off site.

## Build 99: Bulk actions work down the list as you sorted it

- A bulk bid, repair order or other bulk action from the Auction or Cars list now goes in the order the list shows.
  With room for two cars, "select all" and bid buys the top two of your sort, not the first two the game happened
  to hold.
- A bulk summary with a single skip reason no longer counts the skipped cars twice.
- The auction window said a new list comes every week; it comes twice a month.

## Build 100: Time can't run out from under a live sale

- Found by a random-action soak run: if days passed while a car was on the block, the new auction list replaced the
  car's lot and the game crashed when that sale ended. In the game this took starting a live sale from Build mode
  and then leaving Build mode, which restarted the clock.
- The clock now stays paused for as long as a car is on the block, and a new list settles any car still up first.

## Build 101: The other dealers sometimes outbid you

- A rival's limit varied 8% either side of their estimate, so the auction's 110% starting bid won every lot (600
  lots checked). It now varies 12%: 110% wins about four in five, 115% still wins everything, and 100% about three
  in ten. You still pay only one step over the next-best dealer.
- Over 24 new careers of three weeks, bidding at 110%, results were no worse (mean equity gain $6,004 against
  $5,878 before; one store ended slightly down). One number in `balance.json` (`rivalBidSpread`) reverses it.

## Build 102: Say what a bulk action will cost you

- With more auction cars picked than you can park, the panel starts with the room you have and totals only that
  many.
- Sending several cars to repairs now says they're off sale until the work is done.

## Build 103: Selling at auction pays more than a dealer's offer

- Auction selling averaged exactly what a dealer would pay that day, after days of waiting and the chance of no
  sale, so a dealer sale was always the better choice.
- On a car the store sends in, the room now bids 8% above its usual limits (`consignmentPremium` in
  `balance.json`). Measured over 1,440 cars it nets about 1.1x the dealer's offer. Buying lots and sending them
  straight back still loses money ($138 a car at the starting bid), and a seeded test holds both.

## Build 104: A shop cleaning counts once

- Nothing stopped a car going back to the shop again and again, and each visit's cleaning added condition for $40.
  A tired car with nothing to repair could be washed up toward near-new value.
- A cleaned car now remembers it (save v22). Another cleaning adds nothing and costs nothing until repairs have the
  car's condition reassessed.
- The repair estimate on a car now counts what the cleaning adds to its price, as well as what it costs.

## Build 105: Shoppers can be seen deciding, and say why they leave

- A shopper shown a car they didn't want decided in the same instant and walked off. With spaces next to the
  sidewalk they disappeared right after "Let me show you the...".
- They now look the car over before answering, and anyone leaving stands a moment first.
- The Desk's Sales floor tab counts why shoppers went home today (no car of the kind they wanted, over their
  budget, asking price too high, just looking, and so on). The count is for the day and isn't saved.

## Build 106: The Demolish tab picks up the tool

- Opening Demolish only showed its page. The tool was a second click on the card, so clicking the map did nothing
  and holding Ctrl seemed to be the only way to delete.
- The tab now picks the tool straight up, and the dock says how to use it and how to put it away.
- Switching Build tabs puts away whatever was in hand, so a tool can't stay armed with nothing highlighted.

## Build 107: Make a room bigger

- There was no way to enlarge a room short of demolishing it and building again.
- With a room tool, drag a box that overlaps a room and reaches outside it. The room grows to cover the box: the
  new part takes the room's own floor, walls go round the new outline and the ones left inside come down for half
  their price back. A box over two rooms and open ground joins them.
- A door is added only if the room would lose its way out. Outdoor items in the new part have to be moved first.
- While dragging, the preview names the room and the cost, with the walls coming down drawn in red.
- A box wholly inside or wholly beside a room still builds a separate room, as before.

## Build 108: Fix it up is offered only when the shop can still do something

- A car that had been through the shop looked no different, so the same button invited a pointless second visit.
- A car now remembers how closely your shop has been over it (save v23). Fix it up is hidden once there's nothing
  left that the store knows about, and the car card says so. Full inspection stays offered until it's had one.
- A known problem or an unexplained symptom brings the offer back; a newly noticed symptom also clears the record.
  Hidden faults make no difference to what's offered, so the buttons give nothing away.
- Bulk fix-ups skip cars with nothing left to do. A factory-new car with nothing wrong is offered a full inspection but not an ordinary fix-up.

## Build 109: The starting lots rebuilt

- The premade lots had no Repair or Off sale spaces, and their rooms were separate boxes scattered over the asphalt.
- Each premade store is now one building (showroom, staff rooms, parts and repair bays sharing walls), cars for sale
  out front by the road, repair spaces beside the shop and off-sale parking behind it. Early: 14 for sale, 3 repair,
  5 off sale. Mid: 36, 6, 8. Late: 128, 9, 18.
- A new career gets one lit off-sale space beside the trailer, next to its three spaces for sale.
- Every map is wider, with open ground around the lot. `LotPlan` writes a premade lot in lot coordinates.
- Tests check that every space can be driven to and every room walked into from the road.
- Saved games keep their old layout. The new lots need a new game.

## Build 110: Buy land beside the lot

- There was no way to get more room to build on.
- Build mode has a Land tab. It offers a strip 8 m deep to the west, north or east (the road is south), drawn on the
  map with its price. Clicking a card or a strip asks first. Land costs $20 a square meter (`landCostPerTile`),
  comes as grass and can't be sold back.
- Premade lots can grow three times on each side. A new career has room to the east, one strip to the north and a
  half strip to the west.
- Visibility is now measured against the depth the store started with, so land bought at the back doesn't make
  every car easier to see.
- Balance check (seed 3, Crossroads): a space on bought land, paved, costs about $737; a sale there earned $1,049.

## Build 111: Spaces side by side, and staff rooms with indoor doors

- Premade rows left a gap between every space. Spaces now touch; the only gaps are where a row's light pole stands.
  The number of spaces is unchanged, so the rows are shorter and sit centred in front of the building. Cars on the
  showroom floor stay spread out.
- Break rooms and restrooms opened straight outdoors in places. Every one now opens off the showroom, a hall or the
  shop, and the parts room has a door through to the break room. The new career's washroom opens off the office.

## Build 112: Widen a room by one row

- Your starter game's log showed a two-by-one drag over a room's wall refused with "Drag at least 2×2 tiles",
  followed by demolishing the room and building it again.
- The two-by-two minimum now applies only to a new room. A box that overlaps a room and reaches outside it can be
  any size, so a single row or column can be added.

## Build 113: Say what the pricing buttons did

- Your logs showed "Apply to every car" pressed five times in a row, and "Price at guide" three times on the same
  car. Neither said anything, and when the price already matched, nothing on screen changed.
- "Apply to every car" now says how many cars it repriced, or that they were all priced that way already. "Price at
  guide" on one car says the new price, or that it already matched, and adds that the car isn't on sale yet when it
  isn't.

## Build 114: Drag a row of parking spaces

- Your starter game's log showed parking spaces laid one click at a time, up to eight in a row.
- Drag with the Parking Stall tool to lay a row of touching spaces toward the cursor; a click still places one.
- While dragging, spaces that will be built are shown with the count and total cost, and anything in the way gets a
  red outline. Spaces that don't fit, or that cash no longer covers, are left out.

## Build 115: Say "parking space" everywhere

- Screens said "stall" in some places and "space" in others. Player-facing text now says parking space throughout.
- The new-game message still promised three stalls, even on a stocked premade lot. It now matches the lot started.

## Build 116: Small restrooms, with the break room wrapped around them

- The premade lots' restrooms were as long as the break rooms: Route 9's was 12 by 4 meters.
- Every premade restroom is now 3 by 3 meters, built into a corner of the break room, which is L-shaped around it.
- Rooms can already be any shape in your own builds: a room box dragged wholly inside a room makes a room of its own
  in that corner, and a box that overlaps a room and reaches outside makes it bigger.
- Premade saves keep their old layout; start a new game to see it.

## Build 117: Land strips come back when Build is reopened

- Closing Build mode on the Land tab and opening it again showed the tab but no strips on the map: leaving Build
  empties your hands, and only a tab click picked the Land tool up again.
- Reopening on Land picks it up. Reopening on Demolish goes to the Lot tab instead, so the tab never shows a
  wrecking tool you aren't holding, and you're never handed one unasked.
- The "build rooms" goal opens the Rooms tab the same way a click would.

## Build 118: Room names stay inside odd-shaped rooms

- A room's name was placed at its average position along the top of its bounding box. In a room that isn't a
  rectangle that spot can be outside it, for example inside a restroom cut out of a top corner.
- The name now drops to the first row that is part of the room there.

## Build 119: A big demolish drag asks first

- One drag could take down a whole building, with half the cost back and no way to undo it.
- A box that would remove more than twenty things (wall pieces, items, parking spaces) now says what will go and
  what you get back, and waits for OK. Smaller drags and single clicks work as before.

## Build 120: Search the auction list

- Your Route 9 log had 24 shoppers leave for want of a sedan or a pickup, and the auction list (up to 160 cars) had
  no way to find them.
- The Auction window has the same search box as Cars: year, maker, model, trim or body style, Ctrl+F. "All",
  Ctrl+A and bulk bids act only on the cars shown.

## Build 121: From "No sedan for sale" to the sedans at auction

- The Desk's Sales floor tab counted shoppers who left for want of a body style but offered nothing to do about it.
- Under that count there is now a button for each missing style, such as "Find a sedan at auction". It opens the
  auction searched for it, with "Back to Desk" to return.

## Build 122: Go back to a looked-at car, and type its price

- Once the shop had looked at a car, its card could still show worn parts with no button to act on them, and the
  full inspection was only in the car's menu. The card now has **Full inspection** after an ordinary fix-up, and
  **Choose parts to replace**, which lists what the shop noted, with prices, without inspecting again. Bad parts
  start picked; worn ones start on Skip, because in a five-seed check replacing them cost about $900 a car and added
  about $170 to the guide price.
- The value estimate in Repairs no longer counts a part that still works as if it had been broken.
- A full inspection now settles parts that an earlier look only suspected or estimated.
- The asking price on a car's card is a box you can type in. The step buttons stay.
- Fix it up says why it's unavailable while a shopper is buying the car.

## Build 123: Start with something to sell

- The new career opened with no cars, and the premade lots drew their used stock at random, so a lot could open with
  no sedan or no pickup (a Route 9 log had 24 shoppers leave for want of one).
- Every starting lot now has one used car of each body style, in fair shape and priced where a typical walk-in can pay.
  The new career gets three, on car loans like the premade lots' stock, and its first-week list starts at selling one.
- Waiting alone in 12 test careers, the first sale came within a day in 5 and within five days in 11.
- The starter economy test now expects three purchases instead of four, since three replaces the whole opening stock.

## Build 124: Six kinds of buyer

- The 18 body-by-price-by-origin market segments are gone; six of them never contained a car. Cars and demand are now
  sorted into six buyer demographics: Commuter, Family, Premium, Sport, Utility and Off-road.
- A car's demographic comes from how it left the factory. The car card says which buyers it suits, and the Market
  screen lists the six with their price movement.
- Imports still move with import taxes, as a small factor of their own.
- Family sedans were only about 6% of the cars the game generated, so used-car supply is now weighted: more family and
  premium sedans turn up, and fewer commuter hatchbacks. Factory catalogs are unchanged.
- Save version 24. Older saves keep their cars; the market history restarts at normal.
- Shoppers still ask for a body style until Build 125. The starter economy test is marginal on one seed (2 bought,
  2 sold) until shoppers and starting stock are tuned.

## Build 125: Shoppers shop by kind of buyer

- A shopper now comes for a kind of car (a family car, a work truck, a 4x4 and so on) in place of a body style, or is
  open to anything, as 3 in 10 still are.
- Who walks in follows demand: when a demographic's price index rises, more of its shoppers turn up. The Market
  screen shows the share of shoppers after each one.
- Shoppers say what they're after, salespeople only show cars that suit them, and the Desk says why they left, such as
  "no family car for sale", with a button that opens the auction showing those cars.
- Auction and stock searches also match the kind of buyer: "family", "4x4", "work truck".

## Build 126: Start with the cars shoppers come for

- A new career's three cars are now a commuter car, a family car and a work truck. Premade lots open with all six
  kinds of car on the lot, then whatever else came along.
- A seeded balance report compares the used cars on offer with the buyers who want them.
- Measured on the same seeds as before the change: the premade lots sell as much or more (Route 9 went from 2, 7 and
  7 sales in the first month to 6, 7 and 9). The starter test now asks for two purchases and three sales, because one
  seed sold four cars and bought two.

## Build 127: Family and premium buyers bring more money

- Every shopper drew from the same budgets, so on the starter lot only 15% of used premium cars and 34% of family cars
  were within reach of the people who came for them (69% for commuter cars).
- Family shoppers now bring 35% more than a typical walk-in and premium shoppers 80% more (`budgetFactor`). On the
  starter lot that makes it 48% of premium cars and 52% of family cars; larger lots are higher still.
- The Market screen gives each kind of buyer's typical budget. Starting cars stay cheap enough for any walk-in.
- A seeded balance report requires at least 35% of each kind of car to be within its buyers' budgets.

## Build 128: Shoppers go to the cars they came for

- A shopper after a kind of car still wandered the lot almost at random. With six kinds, many looked at a few wrong
  cars and left while a suitable one sat there. They now look at their kind first.
- The auction card and the factory order screen say which buyers each car suits, so there's no need to search to find
  out. The factory list shows it as a column.
- The Market screen no longer shows "Not applicable" rows.
- Over 96 starter careers the change made no clear difference to sales; the bigger test lots sold a little more. The
  starter economy test now judges twelve careers together, since one career's month is mostly luck.

## Build 129: Buy Here Pay Here, the first part

The store can now lend buyers the money ([plan](bhph-design.md), approved by the owner).

- **Money has a Store loans page.** Turn lending on, choose the weakest credit you'll take (Fair, Shaky or Bad) and
  the smallest down payment (5% to 50%). The page lists every loan: buyer, car, credit, payments made, money still
  owed, next due date and whether it's late. Lending starts off, and a store that never turns it on plays as before.
- **Loan buyers are extra shoppers.** Those outside your terms are turned away at the door, and the Desk's Sales floor
  tab counts why. Those inside shop like anyone else, take any kind of car, look at dearer ones than their budget would
  buy outright, and don't haggle or trade in.
- **The loan** is the asking price plus 10%, then 8% on the money borrowed, in six payments four days apart. The bank
  is paid for the car the day it leaves, so a salesperson won't write a loan your cash can't cover.
- **Late payers:** two missed payments bring a repossession ($200). Six times in ten the car comes back, worn, and can
  be sold again. Otherwise the money still owed is written off.
- **The books** count the whole loan as the sale; write-offs show up when they happen. Save version 25.
- Balance, over 1,500 loans of each kind on typical used cars (a cash sale clears about $720): Fair credit earns
  $1,100 to $1,250, Shaky $520 to $970 and Bad from a $190 loss at 10% down to $690 at 30% down.
- Lending doesn't sell more cars by itself. On a scripted Route 9 (10 careers, 48 days) the store sold about as many
  cars as it could get in, so loan buyers mostly took cars cash buyers would have bought: 33.7 sales with no lending,
  32.1 with Fair lending (8.4 of them on loans). Loan buyers also bring no trade-in, which is one less way cars come in.
  Counting money still owed at 90%, lending still earned more ($12.7k against $9.8k). Two more salespeople alone did
  not help (their wages ate the profit). With them and four more cars of stock, lending sold 42.2 cars against 39.7 and
  earned $12.2k against $7.3k. Over the first 24 days lending is behind, because the money is still out.
- Not built yet: choosing what to do about a late loan, selling loans for cash, and Route 9 starting as a lending lot.

## Build 130: Store loan fixes

From a check of Build 129 while the owner was away.

- A repossessed car no longer shows its new damage as known. The shop keeps what it already knew was bad, and the rest
  has to be inspected again.
- A lost car says it couldn't be found, where the books said a car taken back was worth $0.
- A repossession reads as one in the car's history, with what it is worth, where it said what you "paid" for it.
- The Desk calls a car you got back a repossession, and Money counts "store loans that went bad", where a good
  repossession read as a write-off that made money.
- A written-off loan no longer counts as another car toward the "buy three cars" goal.

## Build 131: Say who can meet your loan terms

- The Store loans page says how many loan shoppers can meet the terms you've set, so a strict setting shows its price.
- The smallest down payment now stops at 40%. No loan shopper ever has more, so 41% to 50% turned everyone away.

## Build 132: Buttons on bad news

- Notices about a problem now take you to it. A car that has sat too long, a failed auction sale, a problem found on a
  test drive, a car held off sale on arrival and a car with no space to move to have an **Open car** button.
- Negative cash and bankruptcy have an **Open Money** button.
- Not seen on screen: built while the owner was playing something else.

## Build 133: Nothing down

- The smallest down payment can now be 0%. The buyer pays nothing at the door and you carry the whole price. Measured
  over 1,500 loans per credit grade: Fair buyers at 0% down still earn about $990 a loan (a cash sale clears about
  $720); Shaky earn about $280, less than a cash sale; Bad lose about $640. More money down always did better.
- A test caught that "0%" still took $5, because prices round up to the nearest $5; it is now truly nothing.

## Build 134: Store policies in one window

- A new **Policies** window (dock tab, **P**) holds every rule for the whole store: trade-ins, the default Buyers Guide
  and goodwill limit, store loan terms, the standard for new arrivals, the default repairs and spending limits, and
  the sandbox switch. Money, Cars and Repairs no longer carry their own copies; each points to Policies.
- The trade-in switch was already in Money, Store policies; it is now in Policies, Selling, with a line saying what
  it does when off (nobody can trade a car in).
- Money's Store loans page now shows the terms in a line with a **Change terms** button.
- Not seen on screen.

## Build 135: Details for what you select

- **Desk, Trading history:** picking a car sale or payment shows a card under the list: the car, what kind of sale,
  receipt, what the car cost, profit and days on the lot. A loan sale, a loan payment, a repossession fee or a
  write-off also shows the loan: buyer, credit, down payment, payments made and missed, what is owed, what happens
  next, and an **Open loan** button.
- **Money, Store loans:** picking a loan shows the same card. The card never says whether a buyer has quit for good.
- Sales and write-offs now record which loan they belong to (`CarDisposal.LoanId`; older saves match by car and day).
  No save version change.
- Check it with `--scenario=route9_early --window=finances "--money-page=Store loans" --preview=loans` (opens the first
  loan) and `--window=desk --select-transaction` (opens the history tab with a row picked).
- Not seen on screen.

## Build 136: Tow trucks and rough handling

- A repossession now costs a tow company's $300 (it was $200) and the car reaches the lot 2 days later. The loan
  shows **Being towed** until then, and a notice says a tow company is on its way.
- **Buy a tow truck** in Policies, Store loans: $3,000 once. Repossessions then cost about $50 and the car is back
  the same day. It pays for itself after about 12 repossessions.
- A car taken back may come back wrecked or stripped, well beyond ordinary wear: about 1 in 12 from Fair credit
  buyers, 1 in 7 from Shaky, 1 in 4 from Bad. One major part (engine, transmission, frame or axle) can be gone, and
  the tires and battery may be sold. Nothing says so until the shop looks the car over.
- Money's Store loans page has a **Show** filter, including *Watching: behind or being towed*, and says what a
  repossession costs.
- Saves: `OwnsTowTruck` and a loan's `PickupDay` are optional fields, so no save version change.
- Measured, over 1,500 loans per grade: Bad credit at 10% down earns about -$260 a loan with a hired tow and -$66
  with your own truck; 0% down Bad credit about -$800. Fair credit still beats a cash sale at every down payment.

## Build 137: Staff at a glance

- Staff, both your employees and the people you can hire, show **skill as a coloured bar and a number** (1 to 5, with
  a word: poor, weak, average, good, excellent), the specialty, and every personality trait, all on show with
  nothing folded away. Green is good, yellow is mixed or middling, red is bad: a trait that only helps is green, one
  that only hurts is red, and one that does both (Honest sells less but earns better reviews) is yellow.
- The list gains a **Skill** column; for candidates the last column shows their specialty, tinted by their traits.
  Employees' energy, food and restroom comfort are tinted by how urgent they are.
- Not shown: **experience**. A candidate has no work history in the game yet, so showing a number would be made up.
  See [ui-overhaul-design.md](ui-overhaul-design.md) section 4.
- Not seen on screen (headless runs only).

## Build 138: Policies in tabs, trade-in terms

- **Policies** is now five tabs: Selling, Trade-ins, Store loans, Buying and Repairs. Each tab has a heading per
  group, in plain words.
- **Trade-in terms** (Trade-ins tab): what you offer as a percentage of the guide value (60% to 110%, was always
  95%); what happens to an accepted car by default (keep it, keep it and have it fixed, or sell it to a dealer at
  once; the deal window can still override); and which cars you turn down: below a condition, above a mileage
  (100,000, 150,000 or 200,000 miles), or still owing more than they are worth. A turned-down trade is declined as if
  trade-ins were off, so some buyers walk over it. The defaults behave exactly as before.
- The **sandbox** switch moved to Settings, under Game mode.
- The Desk's tab strip now uses the dock's look (it was Godot's stock one).
- Saves: five optional fields in the rules record (no save version change). Six tests.
- Not seen on screen.

## Build 139: Spreadsheet lists

- **Shift-click column titles to sort by several columns at once.** The first title you click comes first, a tie in
  it is broken by the next ("Condition", then "Asking"). Each title shows an arrow and a small number for its place.
  Clicking a title that is already in the sort reverses it, and a third click takes it out. A plain click still sorts
  by that column alone. This works in every list that can be sorted.
- **Right-click a column title to show or hide columns.** The menu stays open so several can be changed in one go, and
  has "Back to the usual columns". The choice is remembered between sessions (`user://columns.cfg`).
- **Cars** gains Condition (shown by default, coloured), Miles, Days, Cost, Worth, Buyers and Body. **Auction** gains
  Miles, Year, Buyers and Body; there is no Condition there because the game does not tell you a lot's condition.
  Miles and Days sort as numbers; Next step sorts most urgent first.
- The Cars list's own sorting was replaced by the shared one. Changes you may notice: the first click on any column
  now sorts it ascending (Asking and Profit used to start with the biggest), and a list with more than four columns
  scrolls sideways when it does not fit.
- Not seen on screen, and the sort was only checked by reading the code and headless runs of both windows.

## Build 140 — An article-first World Wiki

- The wiki opens in reading view with global search and Back/Home navigation. **Show database** opens the sortable
  table and its filters on the left. **Hide database** gives that space back to the article and keeps the database
  selection and filters. Links to a database category open the sidebar automatically.
- The home index, maker lineups, model-year comparisons, factory specifications, vehicle details, staff profiles,
  and recent events use linked article tables.
- Individual cars show the same top-down artwork and paint as on the lot. Model and trim articles show the model
  in a neutral color. Employee and customer portraits are a future feature.

## Build 141 — Factory orders and manufacturer franchises

- Open **Factory & franchises** from Cars. Set a quantity for each trim to combine up to 20 cars in one order.
  The order shows the invoice financed on the car loan, the cash delivery charge, and available parking.
  The full order must fit before any cars are delivered.
- Preview a maker's models and franchise prices from a used-car lot before signing. Sign one manufacturer for
  two in-game years to unlock direct factory orders. While signed,
  factory orders are exclusive to that maker and receive 4% off the standard invoice, rounded to the nearest $25.
  Used-car purchases and existing stock remain available. At expiry, choose another maker, renew, or go independent.
  The agreement ends early if the maker closes.
  Mixed and flagship scenarios can still buy factory stock as independent dealers.
- Save format 26 stores the maker and agreement expiry. Older saves load as independent dealers.

## Build 142 — Recover an empty sales floor from the Desk

- When shoppers have no cars to browse, **Desk → Needs attention** shows the next stock decision. Set up
  For Sale parking if there is none. Review a car already in stock before buying more. When the lot is out of
  stock, open the auction from the Desk and see how many lots are left and how much credit is available.
- The existing single-lot balance checks passed. Eleven of twelve default lots gained equity over 24 game days,
  and all three Crossroads runs gained equity over the first short month.

## Build 143 — Cash recovery in Money

- When the seven-day bills forecast falls short, Money suggests a car to review for a dealer sale. It shows
  the cash freed after the car loan, the profit or loss on the sale, and whether that would cover the gap.
  A car already being bought, moving, on a test drive, or away from the lot is skipped.
- Added a seeded single-lot check for the default lot and Crossroads. It trades through a market update,
  saves and reloads, verifies a dealer sale during a cash squeeze, and returns to auction buying and retail selling.

## Build 144 — Prioritize the repair line

- The Repairs window shows waiting cars in shop queue order. Select an unstarted car and choose **Move to front**
  to put it ahead of the other unstarted jobs. Mechanics keep their assignments, and the queue order survives a save.
- **Take out of line** is visible for the selected waiting car. Cars on a parts wait show the remaining wait
  in the detail card.

## Build 145 — Submit the typed offer

- **Ask this price** and **Offer this** now submit the amount you typed, even while the field still has focus.
  Pressing Enter uses the same submission path.

## Build 146 — Comeback history in Money

- **Money → Comebacks** records warranty repairs, goodwill payments and refusals, concealed faults, state fines,
  and licence suspensions. Refused claims show the repair quote and the goodwill limit in use at the time.
- Comeback and complaint notifications open the history. Review Selling policies from the same page.
  Incident history starts in this build and is saved with the career.

## Build 147 — See the full auction cost

- Live bids, jump bids, and single max bids show how much would go on the car loan and what you would pay
  in cash. The quote compares the landed price with the public guide before repairs and other costs.
  Buttons indicate credit and cash limits, and clicking Leave max bid uses the amount entered.
- Buyer fees on new auction purchases count toward the car's invested cost and its profit when sold.
  Arbitration refunds the hammer price. The return result includes both fees in the recorded loss.
- Save format 27 records new buyer fees per car. Earlier saves retain their recorded purchase costs and payments.

## Build 148 — Keep live auction commitments

- While your bid is highest, you can browse the dealership. Changes elsewhere wait until the room outbids
  you or the sale finishes. Your cash fee, credit and parking stay available for the purchase.
- **Let the sale finish** settles the auction without submitting another bid. Your high bid stands if you
  close the auction window. Bid shortcuts only apply when the auction window is in front.
- Save and quicksave are available once the live sale settles. The existing save format records the result.

## Build 149 — Compare cash sales and store loans

- **Policies → Store loans** compares a cash sale at asking price with a store loan for any car on sale.
  The estimate shows the car loan payoff, what reaches or leaves your bank balance today, and which payments
  arrive later if the borrower pays in full.
- The comparison updates with the lending terms, shows the estimated risk for the weakest credit you accept,
  and flags extra cash needed to write the loan.

## Build 150 — Keep recent shopper departures in Desk

- **Desk → Sales floor** shows why shoppers left without buying today or over the last seven in-game days.
  The auction shortcuts follow the chosen period, so recurring gaps in stock are easier to act on.
- Departure totals survive saving and loading. Earlier saves start counting from their next recorded departure.

## Build 151 — Show what is holding up repairs

- **Repairs** counts free lifts in working bays. The queue distinguishes a lift in use, a mechanic who is
  unavailable, a car still tied up, and a repair paused for its mechanic's break.
- **Cars** shows the same reason for a queued car. Repairs links to Build or Staff when the selected job
  needs a working bay or a mechanic. Parts orders and spending approvals still show their own status.

## Build 152 — Report what the shop actually did

- Shop completion distinguishes cleaning from repairs, keeps the count of completed repairs across work
  assignments and reloads, and still shows any asking-price increase. Open the finished car from the notification.
- The starter and Crossroads headless runs bought inspected stock, priced it, traded through the April price
  guide update, reloaded with matching cash, stock and prices, then bought another car.

## Build 153 — Playtest controls and trade-in arrivals

- Drag any multi-column list header divider to resize that column. In Cars and Auction, drag a header's middle to
  reorder columns too; widths, order, and chosen columns are saved per list. Clicking still sorts, and right-clicking
  in Cars or Auction still chooses visible columns.
- Long vehicle names wrap within their column in Cars, Auction, Repairs, Factory & franchises, and Store loans.
- Accepted trade-ins follow the condition threshold in Buying and stay off sale when they have known problems.
  Trade-in Policies still sets offers and acceptance limits, and the deal window shows where the car will go.
  Save format 30 tracks whether a car arrived as a trade-in; v29 saves load cleanly.
- Type exact whole values in SpinBox inputs (including trade-in offer percentages, goodwill limits, minimum down
  payments, asking prices, and pricing markups); arrows still step by 5 on percentage fields, and switching tabs,
  closing Policies/Car details, or clicking apply/dropdown controls commits typed values reliably.

## Build 154 — Direct policy, market, and loan links with return trails

- Links from Cars, Repairs, Money (Store loans and Comebacks), Policies, and unlock cards now open the exact
  destination tab (Selling, Store loans, Buying, Repairs, or Parts and stock) and show a return link back to the
  previous screen and tab/page.
- Repairs adds a direct shortcut to Market → Parts and stock under Shop tools and parts stock once parts or the
  market are unlocked.
- Missed-payment, towing, and written-off loan notifications jump directly to that loan on Money → Store loans.

## Build 155 — Desk stall and loan alerts, direct hiring views, and Auction color fix

- Desk → Needs attention now surfaces stalled repair shops (no repair bay or no mechanic), overdue store loans,
  and auction buys eligible for arbitration return, and links suspended-licence items straight to Money → Comebacks
  and overdue loans straight to Money → Store loans.
- Hiring shortcuts from Desk, Repairs (missing mechanic), and first-week goals open Staff directly on People you
  can hire and preserve the tab across return links.
- Finished lots in Auction now mute the Car cell by column title so reordered Status columns keep their colour.

## Build 156 — Consigned-car guards, clearer deal copy, complete return trails, and actionable toasts

- **Sim & Cars:** Cars currently away at the auction (`Consigned`) reject individual repricing and are skipped by
  bulk guide-pricing commands; Cars bulk pricing counts only cars on the lot, and Car details shows a direct
  **Take back from auction** button plus keeps **Choose repairs** accessible when an arbitrable car has a pending
  repair plan.
- **Deal copy:** Cash change lines distinguish unfloored cars from floored stock (`Cash from this sale` /
  `Cash change after the trade-in`), declined trade-ins without a loan omit "(and their loan)", and guidance
  text avoids a leading space when no trade-in is present.
- **Return trails & notifications:** Staff, Market, Factory & franchises, Money → Store policies, and Deal → Open car
  details links now attach full return trails, and actionable toasts (store loans, paid-off loans, queued repairs,
  parts arrivals/waits, specialist returns, job candidates, auction lists, staff alerts, monthly results, parts
  shortages, price guide updates, and industry notices) offer one-click shortcuts to the relevant screen.

## Build 157 — Repairs arbitration alert, Store loans fixes, and multi-floor car filter

- **Repairs:** When a car in Repairs is still eligible for auction arbitration, its repair plan header highlights
  **Return it to the auction** above repair approval and the queue context menu offers **Return to auction**.
- **Money → Store loans:** Loans due on the current day now show **Today** instead of **Tomorrow**; deep links
  from toasts or Desk automatically reset an excluding loan filter to **All loans**; repossessed loans still
  in stock offer **Open repossessed car in Cars** with a **Back to Money** trail restoring the selected loan.
- **Lot rendering:** `CarLayer` filters cars, price/status pills, and driving-away sold vehicles by the active floor.

## Build 158 — 0–100 staff skills, role-scoped traits, interviewing, and skill growth (Save v31)

- **0–100 skill scale & sub-skills:** Staff members now carry `1..100` primary `SkillScore` plus role sub-skills (`SellingSkill`, `NegotiationSkill`, `DiagnosticsSkill`, `RepairSkill`, `DrivingSkill`), `ExperienceYears`, and `CarsRepaired` / `CarsMoved` counters wired into sales haggling, customer reviews, recon diagnostics/repairs, detailing condition bonuses, and porter speed/lot care.
- **Role-scoped impactful traits:** `TraitDef.Roles` validates against known roles in `ContentValidator`; `game/data/traits.json` defines 17 role-scoped traits (`closer`, `honest`, `people_person`, `silver_tongue`, `pushy`, `sharp_appraiser`, `master_diagnostician`, `perfectionist`, `shade_tree`, `parts_whisperer`, `heavy_handed`, `hustler`, `white_glove`, `lead_foot`, plus shared `workhorse`, `lazy`, `frugal`) wired into `HagglePower`, `DiagnosticAccuracy`, `RepairQuality`, `NeedDrain`, `WageDemand`, and `CarefulHandling`.
- **Resume range & interviewing:** Un-interviewed applicants show a noisy `~low–high` resume estimate and hide their second trait until `InterviewCandidateCommand` runs from the Staff window or context menu (`SaveData.CurrentVersion = 31` with legacy v30 load fallback).
- **Skill growth over time:** Closed deals, completed shop repairs, and porter car moves/jump-starts increment `SkillProgress` and raise role sub-skills over time (`StaffSkillImproved` event + toast).

## Build 159 — Real owned tow truck (Save v32)

- **Real service vehicle:** Buying a tow truck in **Policies → Store loans** now offers **Rough (`$1,800`)** or **Good (`$3,600`)** used trucks added directly as `IsServiceVehicle` (`ServiceRole = "tow_truck"`) vehicles on the lot (`SaveData.CurrentVersion = 32`).
- **Not for retail sale:** Service trucks stay out of customer browsing, sticker pricing, consignment, Buyers Guides, aging alerts, and cash-recovery alerts, while supporting shop inspections, repairs, jump-starts, specialist sublets, stall moves, and dealer resale.
- **Porter dispatch & breakdown fallback:** Working tow trucks roll same-day repossessions (adding mileage, light wear, and porter `CarsMoved` + skill experience); if down with a flat battery, shop visit, low condition (`<25`), or failed running gear, `StoreLoans` logs `TowTruckUnavailable` and falls back to the `$300` hired tow company.
- **UI integration:** Added **Service vehicles** filter in `InventoryWindow`, tow-truck status banners & resale controls in `CarDetails`, breakdown callouts in `DeskWindow` and `FinancesWindow`, and repair alerts in `Hud`.

## Build 160 — Business credit score, bank loans, realistic APR, customer credit, and bankruptcy Game Over (Save v33)

- **Business credit & dynamic floorplan:** `Ledger.CreditScore` (`300..850`, scenario-calibrated start) scales `FloorplanLimit` around `BaseFloorplanLimit` and drives `BankLoans.FloorplanApr` alongside `Market.PrimeRate`. Timely bank loan payments (+2), payoffs (+15), and profitable weeks (+1) build credit; negative cash days (-4/day), missed payments (-20), defaults (-60), and licence suspensions (-35) drop it (`SaveData.CurrentVersion = 33`).
- **Bank loans:** Owners can borrow fixed-term (6–36 month) **Construction**, **Expansion**, or **Working capital** term loans at credit-adjusted APR (`TakeBankLoanCommand`, `PrepayBankLoanCommand`), managed in **Money → Credit & bank loans**.
- **Customer credit scores:** All walk-in customers carry 300–850 credit scores (640–835 prime/near-prime shoppers; 380–659 BHPH buyers by tier), feeding loan default calibration and shown in `Store loans` and `LoanDetails`.
- **True Bankruptcy Game Over:** Exhausting `BankruptcyDaysNegativeCash` shuts down daily charges/wages, blocks operational commands, clears walk-ins, and presents a **BANKRUPT — GAME OVER** modal in `Hud`.

## Build 161 — Interconnected People Wiki, person profiles, car ownership history, age & income (Save v34)

- **Persistent People Directory (`PeopleRegistry`):** Staff, hiring applicants, rival dealer owners, and transacting/returning customers carry persistent `PersonProfile` dossiers (`BirthYear` / `Age`, `Occupation`, `Hometown`, `AnnualIncome`, `CreditScore`, `OwnershipHistory`, `RivalDealerId`), saved in `SaveData.CurrentVersion = 34` with clean v33 legacy backfill.
- **Bidirectional Car Title History (`Car.TitleHistory`):** Used cars record prior owners (`CarTitleEntry`), retail buyers, store-loan borrowers, trade-in sellers, and repossessions, linking directly between `person:<id>` and `car:<id>` Wiki pages.
- **Returning Shoppers & UI Cross-Links:** ~20% of walk-ins draw from past local buyers in `PeopleRegistry`; added **People directory** (`WikiCategory.People`), `person:<id>` dossiers, buyer demographics on `DealWindow`, and **View in Wiki** buttons in `StaffWindow` and **Money → Store loans** (preserving hidden skills/traits on un-interviewed applicants).

## Build 162 — Full-suite release-gate stabilization

- **Staff & sales polish:** Raised the porter walk-speed lower multiplier bound to `0.80` in `StaffSystem.WalkSpeed` so tired/low-morale porters still outpace browsing customers, and added a `+0.25` close-chance boost on deep owner markdowns (`price <= effectiveMax * 0.6`) in `SalesWork.Negotiate`.
- **Cash outlook test stability:** Enclosed the outdoor test stall in `InventoryTests.Cash_outlook_matches_a_week_of_bills_with_a_closed_day_and_a_loan_paydown` so overnight theft cannot skew deterministic 7-day bill verification (`509/509` Sim tests passing).

## Build 163 — Returning buyer continuity, credit coherence, and cash-rescue bank loan flow

- **Returning buyer memory & trade-in continuity:** Excluded defaulted/repossessed borrowers from the returning buyer pool (`PeopleDirectory.CreateCustomerSeed`), blended returning buyer budgets with stored annual income, boosted loyalty mood and patience (+15m), matched returning trade-ins to their previously purchased model (`CarFactory` `preferredModelId`), and closed prior ownership records (`"Traded in toward next car"`) when traded back in.
- **Applicant privacy & cash-recovery links:** Decoupled staff/applicant Wiki credit scores from hidden un-interviewed `SkillScore` (`PeopleDirectory.EnsureStaffProfile`), wired `GameSession.ShowCredit()` into cash-negative toasts and Desk money alerts (including missed bank-loan payment alerts and remaining borrowing headroom), and added **Open Credit & bank loans** to Money's cash-recovery callout.

## Build 164 — Store-loan APR policy, table layout polish, tow truck art, lot inspection, and Car → Wiki links (Save v35)

- **Configurable Store-loan APR (`Save v35`):** `SetStoreLoanAprCommand` (`0–100%` APR) lets players set their own Buy Here Pay Here rate in **Policies → Store loans**, storing `SalePrice` and `Apr` per loan contract (`SaveData.CurrentVersion = 35` with v34 legacy migration) and surfacing APR/interest breakdown in `LoanDetails`.
- **Responsive tables & number inputs:** Upgraded `ColumnChooser`, `Ui.List`, `MultiPick`, and table views across Cars, Auction, Repairs, Staff, Money, Market, and Wiki with `SetLayout` widths, wrap support, and `NumberBox` inputs.
- **Tow truck visuals:** Added dedicated flatbed rails, A-frame wrecker boom, rear warning bumper, and amber cab lightbar to top-down lot rendering (`CarArt` / `CarLayer`) and side-view cards (`CarSideView` / `CarDetails`).
- **Lot people & Sales floor dossiers:** Marked returning buyers on the lot with a subtle gold ring (`PeopleLayer`), added right-click shortcuts on staff and customers (**Open Wiki dossier**, **View on Sales floor** via `GameSession.ShowSalesFloor`), and surfaced customer age/occupation/hometown/income/credit/returning status + **View buyer in Wiki** in **Desk → Sales floor**.
- **Car history shortcuts:** Added the **History** summary line and **View car & history in Wiki** (`car:<id>`) directly in `CarDetails` and the car right-click context menu (`CarActions`).

## Build 165 — Credit panel restoration, HUD alerts, Staff & Deal bars, and Wiki filters

- **Credit & bank loans (`FinancesWindow.Credit`):** Restored the **Purpose** selector (`Construction`, `Expansion`, `Working capital`) so Construction/Expansion loans quote and issue with their lower APR spread, added a 300–850 business credit progress gauge, and restored the **Purpose** column and breakdown in the bank-loans table/details.
- **HUD clarity:** Added a clickable **Credit** pill (`300–850` score + rating) opening **Credit & bank loans**, fixed `_cashWarning` to surface red negative-cash countdowns (`In the red · Xd to bankruptcy`) as well as upcoming shortfalls and `BANKRUPT — GAME OVER`, kept the floorplan credit line limit synchronized, and added an urgent item count badge on **Dealership Desk**.
- **Staff, Deal & Wiki polish:** Replaced the 5-star Unicode bar in `StaffWindow` with a 0–100 skill `ProgressBar`, XP-to-next-point tracker, and color-coded `Energy` / `Food` / `Restroom` progress bars; added a direct **View buyer** Wiki link, mood word indicator, and self-hiding guidance box in `DealWindow`; added a **People** role filter (`Employees`, `Applicants`, `Customers`, `Rival owners`), `Open in Staff` shortcut, and tow-truck wrecker preview in `WikiWindow` / `WikiPages`.

## Build 166 — Bankruptcy load routing, FrontEnd credit previews, build loan hints, and glossary/controls polish

- **Bankruptcy Game Over modal:** Fixed **Load a save** in `Hud` to transition cleanly to **FrontEnd → Load Game** (`GameAction.LoadMenu`, `FrontEnd.InitialPage`), added direct **Quickload (F9)**, and let **Main menu** exit directly without a save confirmation dialog once bankrupt (`GameRoot.ConfirmMainMenu`).
- **FrontEnd & Build hints:** Added starting business credit previews to `FrontEnd` New Game, Scenarios, and save-slot summaries (`Credit` and `BANKRUPT` flags); `BuildCatalog` now surfaces available Construction / Expansion bank loan capacity whenever an unaffordable build item or land expansion is hovered/selected.
- **Glossary, Controls & Goals:** Added plain-English `Glossary` entries (`Business credit`, `Bank loan`, `APR`, `Tow truck`, `History`, `Interview`), documented lot person right-click shortcuts in `ControlsWindow`, and updated `GoalsPanel` hiring guidance to highlight interviewing.

## Build 167 — Tow truck lot pills, Auction spread & rival links, Market APR, and Factory Wiki shortcut

- **Lot status pills (`CarLayer`):** Service tow trucks render a distinct **TOW · READY** (amber) / **TOW · DOWN** (red) pill instead of generic `Off sale`, and cars queued for repairs show a distinct slate **Shop line** pill.
- **Auction depth (`AuctionWindow`):** Added **Prior owners** and color-coded **Est. spread** (after buyer fees, before repairs) to every auction lot, a direct **Wiki** (`car:<id>`) button on the lot header, and right-click context shortcuts to view the car (`car:<id>`) or winning rival dealership (`rival:<id>`) in the World Wiki.
- **Market & Factory links (`MarketWindow`, `FactoryStockWindow`):** Economy details now display both the macro prime rate and your credit-adjusted floorplan APR alongside a **Credit & bank loans** shortcut button; Factory orders adds a direct **View specs in Wiki** (`spec:<id>`) button beside the trim title.

## Build 168 — Software Inc–style Analytics & Reports (Save v36)

- **Persisted daily financial & operational history (`DailySnapshot`, Save v36):** `SimState.DailyHistory` records cash, inventory cost & retail value, car-loan & bank-loan debt, store-loan receivables, business credit score, reputation, stock/staff counts, daily sales/disposals, gross/net profit, operating costs, and shopper walkouts each midnight (`DailySystem.RunDay`) and at career start (`Simulation.NewGame`). Legacy `< v36` saves deterministically reconstruct daily cash & flow trajectories (`DealershipAnalytics.BackfillLegacy`) while keeping v36 saves byte-exact on round-trip.
- **Pure-C# analytics engine (`DealershipAnalytics`):** Computes rolling KPIs (`14d` / `30d` / `90d` / `All`), multi-month P&L & Cash Ledger spreadsheets with TSV export, expense & revenue mix breakdowns, grouped monthly comparisons, shopper conversion funnels & walkout reasons, body-segment profitability tables, BHPH store-loan portfolio health, live Assets vs Liabilities balance sheets, and staff productivity/estimated net contribution (without leaking hidden traits or applicant internals).
- **Interactive Godot vector charts & infographics (`AnalyticsCharts`):** Added custom `Control` renderers matching `UiTheme`: `SparklineControl`, `LineChartControl` (area fill, zero baseline, series toggles, mouse hover crosshair + floating value tooltip), `BarChartControl` (horizontal funnel/segment breakdown & grouped monthly comparison bars), `DonutChartControl`, and `StackedBalanceBarControl`.
- **Analytics & Reports window (`AnalyticsWindow`, hotkey `Y`):** Added a 4-tab window (**Overview & Trends**, **Financial Sheet**, **Sales & Funnel**, **Credit, Loans & Staff**) with sortable spreadsheets, clipboard TSV export for Excel/Google Sheets, Wiki/Staff deep-links, dock tab tightening so all dock controls fit inside 1280×720 (`UiTheme.Tab` / `Hud`), and cross-links from **Money** (`FinancesWindow`) and **Dealership Desk** (`DeskWindow`).
- **Verification:** Added 5 unit tests in `AnalyticsTests.cs`; full `DealershipTycoon.Sim.Tests` passed **523/523** (0 failed, 0 skipped), `DealershipTycoon.csproj` built with 0 warnings/0 errors, and headless Godot `probe_b168.gd` verified 1280×68 dock fit and all 4 tabs cleanly.

## Build 169 — ISO 3779 VINs, Unrounded Odometers, and Rich Ownership & Incident History (Save v37)

- **Realistic VINs (`VinGenerator`):** Every vehicle now carries a persistent `Car.Vin` — a genuine 17-character ISO 3779 VIN with NHTSA Mod-11 check digit (`pos 9`), standard model-year letter/digit code (`pos 10`), nation/maker WMI, body/drivetrain/engine VDS, and 6-digit production serial for 1981+ models (plus 13-character serials for pre-1981 classics), deterministically hashed without extra `SimRandom` draws.
- **Specific unrounded odometers:** Removed `/ 100 * 100` odometer rounding across `CarFactory.Create` and `CreateTowTruck` (while keeping `ActualMileage = 0` on factory-new cars), ensuring cumulative simulated owner mileage matches `ActualMileage` to the exact mile.
- **Detailed ownership, mileage & crash/incident history (`CarTitleEntry`, `Save v37`):** Prior owners, trade-in sellers, and defaulted BHPH borrowers now record `MilesDriven`, `OdometerAtEnd`, `IncidentSummary` (minor scrapes/hail, road-salt rust, documented prior part replacements, front/side/rear collisions, rebuilt or flood claims, rough-handling repossessions — without leaking uninspected hidden internal parts), and `TitleStatus` (`Clean`, `Accident reported`, `Rebuilt`, `Flood history`) rolled up to `Car.TitleBrand`. Includes automatic `< v37` legacy save backfill (`PeopleDirectory.BackfillLegacyHistory`).
- **UI integration:** Replaced raw `Individual car #id` labels with VIN + title status and expanded mileage/incident history across World Wiki (`WikiPages.Database`, `WikiDatabase` VIN/brand search), Car Card (`CarDetails`), `AuctionWindow`, and `Glossary`.
- **Verification:** Added 4 tests in `VinAndHistoryTests.cs`; `DealershipTycoon.csproj` built with 0 warnings/0 errors; full `DealershipTycoon.Sim.Tests` passed **527/527** (0 failed, 0 skipped); headless Godot `probe_b169.gd` verified VINs and expanded history columns across Cars, Auction, and World Wiki.

## Build 170 — Uncapped Numeric Controls & Predatory Store-Loan Mechanics

- **Predatory In-House Lending (`StoreLoans`, `CustomerSystem`, `SalesWork`):**
  - Raised `StoreLoans.MaxApr` from `1` (`100%`) to `100_000` (`10,000,000%` APR) and overflow-clamped `TermsFor` financed totals so players can configure absurd or ultra-predatory terms.
  - Added deterministic buyer psychology above `60%` APR (`StoreLoans.PredatoryAcceptChance` & `IsSuckerForPredatoryLoan`, zero `SimRandom` draws): most customers walk out (`"Predatory store loan APR"`, slight reputation sting at `>= 100%`), while a small trickle of desperate/naive buyers still sign and default at elevated rates (`StoreLoans.StopChance`).
- **Free Reign on Player Numbers Across Sim & UI:**
  - Uncapped store-loan down payment (`0–100%`, keeping `MaxShopperDownPercent = 40%`), trade-in offer percent (`0–10,000%`), sticker prices & counter-offers (`$1–$1B`), bulk/fleet markups (`-99%..+10,000%`), auction absentee & bulk max bids (`$1–$1B` / `1%..10,000%`), goodwill limit, and trade-in counter allowance (`$0–$1B`).
  - Enabled `AllowGreater = true` on `Ui.MoneyBox` (while keeping bank-loan borrowing bounded by the bank's line limit in `FinancesWindow.Credit`) and all policy/pricing `NumberBox` fields; `PoliciesWindow` surfaces estimated sucker acceptance and default odds when predatory APRs are active.
- **Verification:** Added `Predatory_store_loan_apr_is_allowed_turns_away_most_buyers_but_some_suckers_bite_with_higher_default_risk` and updated cap assertions in `StoreLoanTests`, `TradeInTermsTests`, and `BulkActionTests`; `DealershipTycoon.csproj` built with 0 warnings/0 errors; full `DealershipTycoon.Sim.Tests` passed **528/528** (0 failed, 0 skipped); headless Godot `probe_b170.gd` verified `500%` APR & `75%` down in `PoliciesWindow`.

## Build 171 — Parallel City, Demographics, Road Traffic & Municipal Economy Simulation (Save v38)

- **Parallel Municipality & 6-District Model (`CityModels`, `CitySystem`, Save v38):**
  - Added a 2-layer hybrid municipality engine running in parallel under `< 2.0 ms/tick` soak budgets using an isolated deterministic `CityState.CityRandom` stream (`SimState.Random` untouched): **6 regional districts** (`Crossroads`, `Millbrook`, `Oakridge`, `Riverbend`, `Cedar Falls`, `Pinehurst`) tracking population, median income, employment rate, car ownership, road corridor traffic volume, fleet share, sentiment, and distance from the home corridor (ready for future multi-store expansion).
  - Simulated a persistent **240-household resident cohort** (`CityCitizen`) across all districts with age, occupation, income, FICO credit band, preferred segment, daily commute mileage, vehicle ownership status (`NoCar`, `PrivateCar`, `DealershipCar`, `RivalCar`), odometer/condition wear, `InMarketNeed`, and `DealershipSentiment`. Daily midnight ticks accumulate commute miles and replacement need, churn non-lot shoppers to rival dealers/private sales, drift district demographics with macro confidence and dealership staffing, and record `CityDailySnapshot` history (`MaxHistoryDays = 730`).
- **Live Feedback Loops Across Customers, Loans, Road Traffic & Economy:**
  - `CustomerSystem.ArrivalsPerHour` incorporates O(1)-cached `CitySystem.TrafficArrivalMultiplier(sim)` driven by hourly commute/rush peaks, weekend patterns, population growth, city buyer need, and sentiment (remaining fixed at `1.0` when `FreezeMarket` is enabled).
  - `PeopleDirectory.CreateCustomerSeed` draws real in-market `CityCitizen` residents matching prime cash (`640–835`) vs BHPH store-loan (`380–660`) credit bands and links their `PersonProfile` on purchase. Deals update district & city fleet share, log buyer-paid 6% municipal sales tax generated (`CumulativeMunicipalTax`) and local staff payroll injected (`CumulativeLocalPayroll`), while predatory loan defaults/repossessions (`>= 60%` APR) and concealed comebacks visibly damage borrower credit and home-district sentiment.
  - Upgraded `game/scripts/Rendering/TrafficLayer.cs` from fixed ambient cars to dynamic 2–16 passing vehicles scaled by live `CurrentRoadTrafficPerHour(sim)` and spawning dealership-sold models in proportion to `OverallDealershipFleetShare(sim)`.
- **City & Demographics Graphing (`CityAnalytics`, `AnalyticsWindow` Tab 5, `WikiPages`):**
  - Added pure-C# `CityAnalytics` aggregations and a dedicated **City & Demographics** tab (`Tab 5`) in `AnalyticsWindow` (`Y`) featuring 6 KPI sparkline cards, an interactive multi-mode trajectory `LineChartControl` (`Population`, `Traffic & Shoppers`, `Fleet Share %`, `Tax & Payroll`), demographic histograms (`Age`, `Credit`, `Income` via `BarChartControl`), a City Vehicle Fleet `DonutChartControl`, a sortable **Districts & Municipal Impact** table with Copy TSV export, and a filterable **Simulated City Residents** cohort table with Wiki dossier deep-links; enriched `WikiPages.Database` `Person` dossiers with city district, daily commute, household car state, and sentiment.
- **Save v38 Migration & Guardrails:**
  - Bumped `SaveData.CurrentVersion` to `38` with full `CitySave` round-trip (`SaveMapper` / `SaveMapper.Gameplay`) and deterministic `< v38` legacy backfill (`CitySystem.BackfillLegacy`), and added `DealershipTycoon.Sim.City` to `ArchitectureTests`.
- **Verification:** Added 6 tests in `CitySimulationTests.cs`; `DealershipTycoon.csproj` built with 0 warnings/0 errors; `DealershipTycoon.Sim.Tests` passed **534/534** across the full suite (**9/9** in `ScenarioEconomyBalanceReport` + `PerformanceSoakTests` including `used_lot_1985` seed 4 and 4× soak in `938 ms`, plus **525/525** across all remaining unit/guardrail/balance tests, `0` failed, `0` skipped); headless Godot `probe_b171.gd` verified Tab 5 (6 district rows, 120 initial / 20 filtered resident rows, chart mode toggles) and `TrafficLayer` with exit code `0`.

## Build 172 — Actionable Late-Loan Management, Mid-Deal Warranty Closer & Negotiation/Desk UX Polish (Save v39)

- **Actionable Store Loan Management (`StoreLoans`, `StoreLoanCommands`, `Save v39`):**
  - Added four direct owner actions on open/behind Buy Here Pay Here loans: **Grant grace (+4d)** (`ExtendLoanCommand`, one-time per loan, reduces `PaymentsMissed`, extends `NextDueDay`, can stabilize a stopped borrower, and boosts borrower/district `CitySystem` sentiment), **Order repo now** (`RepossessLoanCommand`, immediate repossession dispatch after 1+ missed payments), **Sell note** (`SellLoanCommand` using credit-, miss-, and predatory-APR-adjusted `StoreLoans.BuyoutValue(loan)` with new `LoanStatus.Sold`), and **Write off** (`ForgiveLoanCommand`).
  - Bumped `SaveData.CurrentVersion` to `39` with `LoanSave.GraceUsed` round-trip and `LoanPortfolioSummary.Sold` tracking in `DealershipAnalytics` / `AnalyticsWindow`.
- **Mid-Deal Warranty Closer (`Deal`, `OfferWarrantyInDealCommand`):**
  - During player-run negotiations on an As Is used car, owners can now offer a **30-day store warranty** (`OfferWarrantyInDealCommand`), flipping `Car.BuyersGuide` to `Warranty30`, raising the buyer's hidden limit by `WarrantyBonus`, boosting mood (`+0.14`), and lifting their live offer immediately once per deal.
- **Deal, Store Loans & Desk UI Polish (`DealWindow`, `FinancesWindow`, `LoanDetails`, `DeskWindow`):**
  - `DealWindow`: Added styled mood progress fill (`StyleBoxFlat`), buyer district & local city sentiment readout, quick counter chips (`Split diff`, `-$100`, `-$250`, `Guide`), and the **Include 30-day warranty** closer button.
  - `FinancesWindow` & `LoanDetails`: Surfaced outside buyout offers, borrower district tags, **Finished** filter support for `Sold` notes, and live **Grant grace (+4d)**, **Order repo now**, **Sell note ($X)**, and **Write off** buttons.
  - `DeskWindow`: Replaced the single generic `"Loans behind"` aggregate row with individual per-loan **`WorkKind.Loan`** alert rows under `All work` and `Money`, linking straight to `ShowLoan(loan.Id)`.
- **Verification:** Added 6 tests in `StoreLoanAndDealPolishTests.cs`; `DealershipTycoon.csproj` built with 0 warnings/0 errors; `DealershipTycoon.Sim.Tests` passed **540/540** (**531/531** unit/guardrail/balance tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `probe_b172.gd` verified both `--demo --preview=deal` and `--demo --preview=loans` cleanly (`exit code 0`).

## Build 173 — Local Advertising & District Marketing Campaigns + Cross-Window City Integration (Save v40)

- **Marketing & Advertising Campaigns (`CityModels`, `CitySystem`, `MarketingCommands`, Save v40):**
  - Added four local advertising channels: **Highway Billboard** (`$85/day`, ongoing, `+15%` walk-ins), **Radio & Newspaper** (`$160/day`, ongoing, `+24%` walk-ins + city mood lift), **District Flyers** (`$95/day`, `7d`, `+10%` walk-ins + `2.5×` shopper weighting & targeted sentiment boost in the selected district), and **Weekend Blowout Sale** (`$240/day`, `3d`, `+38%` walk-ins + `+0.06` buyer arrival mood).
  - Daily midnight ticks bill active campaigns to `LedgerCategory.Advertising`, retire expired fixed-duration campaigns, update district/resident sentiment, and include active ad spend in 7-day `CashOutlook` and `DealershipAnalytics` P&L, `ComputeDayFlows`, `BuildExpenseBreakdown` (`Advertising`), and `MonthlySpreadsheet`.
  - Bumped `SaveData.CurrentVersion` to `40` with `MarketingCampaignSave` serialization and backwards-compatible `null` default for `< v40` saves.
- **Cross-Window City & Marketing UX (`Hud`, `PoliciesWindow`, `AnalyticsWindow`, `MarketWindow`, `DeskWindow`):**
  - `Hud` & `GameSession`: Added a live clickable **`City XX.Xk · XXX/hr road`** readout under Money opening `AnalyticsWindow` directly on Tab 5 (`City & Demographics`).
  - `PoliciesWindow`: Added a **Marketing** tab to launch/cancel metro or district-targeted ad campaigns alongside live traffic/ad-lift telemetry, cross-linked from Analytics Tab 5 (`Manage Marketing Ads`).
  - `MarketWindow`: Added a live city corridor & fleet-share line under Economy + a **City & Demographics** shortcut button.
  - `DeskWindow`: Added a 4th top KPI card (**Road traffic / hr**) and enriched **Sales floor** (`DeskWindow.Sales.cs`) with **District** and **Mood** columns for every active shopper.
- **Verification:** Added 3 tests in `MarketingCampaignTests.cs`; `DealershipTycoon.csproj` built with 0 warnings/0 errors; `DealershipTycoon.Sim.Tests` passed **543/543** (**534/534** unit/guardrail/balance tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `probe_b173.gd` verified HUD City pill → Analytics Tab 5 → Policies Marketing campaign creation/rendering → Desk & Market integration (`exit code 0`).

## Build 174 — Tactile Lot Hover/Click UX, Car Deal/Warranty Pills, Inventory VIN/Title Search & Glossary/Controls Polish

- **Lot People Inspection & Direct Clicks (`PeopleLayer`):**
  - Hovering any customer or staff member on the lot in Play mode (when not over UI) draws a highlight ring and a zoom-aware floating tooltip card showing their name, city district, live shopping stage or staff task, store-loan tag, mood or break warning, and click hints.
  - Left-clicking a person on the lot now jumps straight to their open negotiation (`DealWindow`), **Sales floor** row, or **Staff** card (while preserving right-click context menus).
- **Lot Car Hover Outline & Active Status Pills (`CarLayer`):**
  - Added a subtle stall hover outline for un-selected lot cars in Play mode.
  - Upgraded zoomed-in windshield price pills to highlight cars in active negotiations (`· DEAL`, amber pill) and used cars carrying the 30-day warranty (`· 30d`), while keeping `DEAD` flat-battery alert priority.
- **Inventory VIN & Title Search + Columns (`InventoryWindow`, `CarActions`):**
  - Added optional **VIN** and **Title** columns to the `Cars` list (`ColumnChooser`) and expanded the search bar (`CarActions.Matches`) to filter by `Car.Vin` and `Car.TitleBrand`.
- **Controls & Glossary Completeness (`ControlsWindow`, `Glossary`):**
  - Documented lot person hover/left-click and the clickable HUD City pill in `ControlsWindow` (`F1`), and added plain-English `Glossary` definitions for **Advertising**, **Loan buyout**, **Grace extension**, **Road traffic**, **Fleet share**, and **30-day warranty**.
- **Verification:** `DealershipTycoon.csproj` built with 0 warnings/0 errors; full `DealershipTycoon.Sim.Tests` passed **543/543** (**534/534** unit/guardrail/balance tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `probe_b174.gd` verified `ControlsWindow` rows, `InventoryWindow` VIN/title filtering, HUD City pill → Analytics Tab 5 → Policies Marketing, and `PeopleLayer`/`CarLayer` Play-mode ticks (`exit code 0`).

## Build 175 — Bulk Multi-Select Quantity Entry for Factory Orders

- **Multi-Select Quantity Application (`FactoryStockWindow`):**
  - Attached `MultiPick<string>` (`Shift`-click, `Ctrl`-click, `Ctrl+A`, plus `All` / `None` quick-pick buttons) to the factory lineup table alongside context-menu bulk actions (`Add 1 to N selected trims`, `Clear quantity (N selected)`).
  - Updated the quantity `NumberBox` (`_count`) label to highlight `"Quantity for N selected trims"` when multiple rows are picked and wired `TextChanged` + `ValueChanged` through `ApplyQuantity` so typing any quantity (or clearing to `0`) applies to every selected trim simultaneously.
  - Added direct list-focus numeric typing (`OnListGuiInput`): pressing digits (`0–9` / Numpad) or `Backspace`/`Delete` while rows in the lineup table are selected immediately focuses the quantity box, sets the typed digit across all selected trims, and continues multi-digit entry cleanly without triggering global `1–4` speed hotkeys.
- **Increased Factory Batch Ceiling (`BulkCommands`):**
  - Raised `OrderNewCarsCommand.MaxCount` (shared by `PlaceFactoryOrderCommand`) from `20` to `500` so bulk multi-trim factory orders are bounded by real lot spaces, floorplan credit, and delivery cash rather than an arbitrary 20-car cap.
- **Controls (`ControlsWindow`):**
  - Updated `Ctrl+A in Cars, Auction or Factory` shortcut documentation.
- **Verification:** Added `Bulk_factory_order_above_twenty_cars_succeeds_when_parking_and_credit_allow` in `FactoryOrderTests.cs`; `DealershipTycoon.csproj` built with 0 warnings/0 errors; full `DealershipTycoon.Sim.Tests` passed **544/544** (**535/535** unit/guardrail/balance tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `probe_b175.gd` (`--scenario=crossroads_mid --seed=3`) verified `[All]` selection across 68 trims, bulk typing `'2'` (`136` cars), clearing, `Ctrl`-click 2-trim multi-selection, and direct digit typing (`1` → `12`) onto selected rows only (`PROBE_B175_PASS`, exit code `0`).

## Build 176 — Trade-In Off-Sale Policy Fix, Immediate Policies Typing, Large-Lot Pacing & Auction Inspect Guardrail

- **Fixed Trade-In Off-Sale Policy Override (`Simulation.OffSale`, `PoliciesWindow`, `InventoryWindow`, `TradeInTermsTests`):**
  - Removed the hardcoded `car.IsTradeIn ||` bypass in `Simulation.MeetsSaleStandard` so **Buying → Known Problems** (`HoldKnownProblems`) governs trade-ins and auction buys uniformly: selecting `"Sell cars with known problems"` now puts incoming trade-ins straight on sale as long as they meet the condition floor.
  - Updated misleading copy in `PoliciesWindow` (`Trade-ins` and `Buying` tabs) and `InventoryWindow` to match actual policy behavior.
- **Immediate Policies Typing & Live Repair Rules (`PoliciesWindow`):**
  - Added live `TextChanged` handlers (guarded against overwriting active focus) on Trade-in Offer %, As-Is Goodwill limit, Store-Loan Min Down %, and Store-Loan APR % so typing applies immediately without hitting Enter or clicking away and updates `"who qualifies"` / sample loan quotes in real time.
  - Updated `RefreshRepairs` event handlers to read the current live `ReconPolicyRule` for the band instead of stale closure snapshots.
- **Large-Lot Balance & Salesperson Dispatch (`SalesWork`, `CustomerSystem`):**
  - Excluded disqualified store-loan shoppers (`StoreLoans.WhyNot != null`) from salesperson greeting queues and prioritized nearest shoppers by distance so salespeople on large lots stop making 100m wasted trips across the lot.
  - Dampened the >24-car stock walk-in multiplier tail (`0.65 * extraStock / (24 + extraStock)`) and added a crowded-lot closing taper (`CustomersOnLot >= 8`: 50% arrivals at 45–65m left, cutoff at 45m) while keeping small lots (`used_lot_1985`) on the original 30-minute cutoff.
- **Auction Cash-Drain Guardrail (`AuctionWindow`):**
  - Added a `ConfirmationDialog` guard whenever bulk auction inspection (`_bulkInspect`) costs `$1,000` or more, plus explicit `"New cars arrive tonight at midnight."` expiry warning when `daysToAuction <= 1`.
- **Verification:** Expanded `TradeInTermsTests.Accepted_trades_go_on_sale_only_when_they_pass_arrival_checks` and added `ShopperHelpTests.Disqualified_loan_shoppers_are_not_greeted_by_salespeople`; `DealershipTycoon.csproj` built with 0 warnings/0 errors; full `DealershipTycoon.Sim.Tests` passed **546/546** (**537/537** unit/guardrail/balance tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `probe_b176.gd` (`--scenario=regional_late --seed=3`) verified live `PoliciesWindow` typing, updated trade-in copy, and the `$11,640` Auction bulk inspect `ConfirmationDialog` (`PROBE_B176_PASS`, exit code `0`).

## Build 177 — Structured Balance, Funnel, UI/UX, Perf & Error Telemetry Logging + `tools/analyze_log.py`

- **Sim Telemetry & Clean Formatters (`SimLog`, `SimLogFormatter`, `SimTelemetry`, `DailySystem`, `Simulation.OffSale`, `StaffSystem`, `StaffMind`):**
  - Extended `SimLog.Categories` with `economy`, `funnel`, `loans`, `city`, `policy`, and `diag`.
  - Added `SimLogFormatter` so bulk commands (`PlaceFactoryOrderCommand`, `InspectLotsCommand`, `PlaceBidsCommand`, `PutCarsOnSaleCommand`, `MoveCarsCommand`, etc.) and `BulkActionFinished` log counts, sampled IDs, and grouped skip reasons (`Reason xN`) instead of raw CLR type names (`System.Collections...` / `System.Int32[]`).
  - Added `SimTelemetry` (zero saved state, zero randomness, no-op when `!Log.Enabled`) emitting daily reconciled `[economy]` cashflow waterfalls (`In=[...]`, `Out=[...]`, `Delta`, `Equity`, `Floorplan`, `BankDebt`, `Credit`), `[funnel]` conversion & walkout/stock/space diagnostics, `[loans]` store + bank loan health, `[city]` traffic/fleet-share/tax/payroll/advertising metrics, `[policy]` snapshots on start and after policy changes, and `[diag]` `HoldOffSale` reason traces.
  - Enriched end-of-day `[needs]` lines via `StaffShiftStats` with walk count, total/max meters walked, and idle hours (`Walks: N (Xm, max Ym), idle Zh.`).
- **Presentation, UI/UX Clipping, Perf & Exception Logging (`GameSession`, `GameLogWriter`, `WindowManager`, `ContextMenu`, `AnalyticsWindow.Tabs`):**
  - `GameLogWriter` (rotating newest `15` logs) now emits `[session]` hardware/viewport/lot headers, `[ui]` window open/close/clipping (`clipped=True/False`) and `ConfirmationDialog` actions, `[toast]`, `[ux]` repeated-command friction alerts (after a 1.5s startup grace period), daily `[perf]` + slow-frame `HITCH` diagnostics (`openWindows=[...]`), `[error]` unhandled/unobserved exceptions, and a session-end summary footer; fixed `:0.1` literal digit format bugs across `GameLogWriter` and `AnalyticsWindow.Tabs` Tab 5 fleet share labels.
- **Companion Log Analyzer (`tools/analyze_log.py`):**
  - Added a standalone Python CLI (`python tools/analyze_log.py [log_path] [--days N]`, auto-selecting newest `game-*.log` when omitted) that aggregates economy cashflow waterfalls, funnel conversion/walkouts, loans, city/ads, policy history, `[diag]`/`REFUSED`/`[error]`, UI clipping/hitches, and per-staff walking bottlenecks across both Build 177+ and legacy logs.
- **Verification:** Added `LoggingTelemetryTests.cs` (`3/3` passing, including byte-exact determinism check with `SavedAtUtc` normalized); `DealershipTycoon.csproj` built with 0 warnings/0 errors; full `DealershipTycoon.Sim.Tests` passed **549/549** (**540/540** non-soak unit/guardrail/balance tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `probe_b177.gd` (`--demo --preview=loans --seed=3`) verified live log output end-to-end through `python tools/analyze_log.py` (`PROBE_B177_PASS`, exit code `0`).

## Build 178 — Window Auto-Fit & Anti-Clipping Fix, Default Pricing Markup Policy (Save v41), High-Rep Balance & Deeper Telemetry

- **Anti-Clipping Window Auto-Fit (`HudWindow`, `WindowManager`):**
  - Updated `HudWindow.FitAfterViewportChange()` to evaluate both current `Size` and `GetCombinedMinimumSize()` against the available viewport above the bottom dock (`Hud.DockHeight`), automatically detaching, enabling scrollbars (`EnableBodyScroll()`), and clamping wide/tall panels (`Wiki`, `Repairs`, `Market`, `Factory`, `Auction`, `Cars`, `Analytics`, `Policies`) inside any viewport (`>= 1280×720`) while keeping docked panels off the top/dock edges.
  - Updated `WindowManager.Show` deferred layout pass and `_Process` loop so dynamic tab growth (such as `Policies → Store loans`) immediately re-fits without clipping.
- **Default Pricing Markup Policy (`GameRules`, `SetDefaultMarkupCommand`, `Policies → Selling`, Save v41):**
  - Added store-wide `GameRules.DefaultMarkup` (`EffectiveDefaultMarkup`) used across new auction acquisitions, trade-ins, and repossession returns, editable live in `Policies → Selling` (**Default pricing**) with an `"Apply to current stock"` shortcut button; raised `SetSalesPolicyCommand` goodwill upper validation to `$1B` to match the UI box.
  - Bumped `SaveData.CurrentVersion` from `40` to `41` with full `RulesSave.DefaultMarkup` serialization and backwards-compatible `< v41` loading (`null` → balance default `+8%`), logged in `[policy]`.
- **High-Reputation Balance (`Simulation.People`, `Simulation.Loans`):**
  - Applied diminishing reputation returns per sale (`+0.3%` at `>= 85%` reputation vs `+1.0%` below `85%`) so high-volume dealerships no longer sit permanently pinned at `100%` while absorbing dozens of refused comebacks.
- **Save/Loan/Diagnostic Telemetry & Analyzer (`GameRoot`, `SaveWindow`, `SimTelemetry`, `tools/analyze_log.py`):**
  - Added `[save]` telemetry on quicksaves/quickloads and slot saves/loads, concise `[loans]` event traces (`MissedPayment`, `LoanPaidOff`, `Repossessed`, `LoanCarLost`), and `[diag]` traces for `CarStolen` and `LicenceSuspended`.
  - Upgraded `tools/analyze_log.py` to summarize `[save]` events and emit a day-by-day `Cash / Delta / Arrivals / Sold / Walkouts` table when `--days N` is supplied.
- **Verification:** Added `Default_markup_policy_prices_new_arrivals_persists_in_save_and_logs_policy` and `High_reputation_sales_gain_uses_diminishing_returns_above_85_percent` in `LoggingTelemetryTests.cs`; `DealershipTycoon.csproj` built with 0 warnings/0 errors; full `DealershipTycoon.Sim.Tests` passed **551/551** (**542/542** non-soak tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `1280×720` audit (`probe_b178.gd`, `--resolution 1280x720 --demo --seed=3`) opened all 12 HUD windows with **0 clipped opens** (`ClippedWindows=0`) and verified live `DefaultMarkup=+15%` + `tools/analyze_log.py` cleanly (`PROBE_B178_PASS`, exit code `0`).

## Build 179 — Autonomous Headless Playtest Fixes: FrontEnd Sizing, `Ctrl+X` Focus Trap, Large-Lot Closing Pacing & BHPH Equity Telemetry

- **FrontEnd Viewport Fit (`FrontEnd`):**
  - Replaced hardcoded `670×480` panel / `640×450` scroll minimums with viewport-responsive sizing (`FitViewport()`, updated on `Resized`) so the title menu, Save loader, Scenario picker, and Settings panels adapt cleanly without clipping on compact screens (`720p`) while preserving full sizing on larger displays.
- **`Ctrl+X` Global Close-All Input Trap (`WindowManager`):**
  - Intercepted `Ctrl+X` in `WindowManager._Input` before `LineEdit`/`TextEdit` widgets consume it blindly when no text is selected (`!HasSelection()`), so typing inside numeric `SpinBox`es (`FactoryStockWindow`, `PoliciesWindow`) or search bars (`InventoryWindow`, `WikiWindow`) no longer prevents `Ctrl+X` from closing open HUD panels.
- **Large-Lot Browsing & Closing-Time Stranding (`CustomerSystem`, `SalesWork`):**
  - Added distance-weighted car selection on large lots (`LotBounds.Width >= 70 || Height >= 60`, leaving starter lots untouched) via `(0.15 + visibility)^2 / (1.0 + dist / 45.0)` so shoppers tour nearby visible rows instead of crisscrossing `120×80m` lots repeatedly.
  - Added an earlier closing arrival cutoff (`60` min, `0.45x` taper at `60..85` min) on busy lots (`CustomersOnLot >= 12`), and updated `SalesWork.UpdateOnLot` to only abort `GoingToCustomer` at closing time while allowing already-engaged `Talking` and `ShowingCar` interactions to finish naturally (cutting `regional_late` 32-day `They're closing` walkouts by **37%**, from `658` down to `414`, and lifting conversion from `21.5%` to `23.9%`).
- **BHPH Equity Telemetry Reconciliation (`SimTelemetry`):**
  - Included active (`Open` / `Towing`) `StoreLoans` receivable balance (`Financed - Collected`) in daily `[economy]` `Equity=` so BHPH log summaries align with `DailySnapshot.NetWorth`.
- **Verification:** Added `Daily_economy_equity_includes_active_store_loan_receivables` (`LoggingTelemetryTests.cs`) and `Busy_lots_stop_new_arrivals_an_hour_before_closing_and_engaged_showings_finish` (`CustomerTests.cs`); `DealershipTycoon.sln` (`Sim`, `Game`, `Sim.Tests`) built with `--no-incremental` at **0 warnings, 0 errors**; full `DealershipTycoon.Sim.Tests` passed **553/553** (**544/544** non-soak tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot playtest suites across `FrontEnd.tscn` and `Main.tscn` (`1280×720`, `1920×1080`, `deal`, `trade`, `shop`, `loans` previews) + `tools/analyze_log.py` completed with exit code `0`, `0` errors, `0` refused UI commands, `0` clipped windows, and confirmed `Ctrl+X` closes panels immediately after `SpinBox` focus.

## Build 180 — Price-Outlier Traffic Isolation, Defect Price-Shock Notice & Session Telemetry Accuracy

- **Outlier Sticker Isolation in Foot Traffic (`CustomerSystem.ArrivalsPerHour`):**
  - Clamped each car's individual sticker-to-guide ratio to `[0.70, 1.60]` before averaging across for-sale stock so a single car whose guide dropped sharply after a test-drive defect (`3x–5x` stale sticker) no longer cuts walk-in traffic across the rest of the fairly priced lot, while lot-wide overpricing still hits the full `0.50x` traffic penalty.
- **Actionable Test-Drive Price-Shock Toast (`Hud`):**
  - Expanded `DefectFoundOnTestDrive` notifications: whenever the newly found fault pushes that car's asking price above `MarketGuide.IsPricedHigh`, the toast explicitly warns `"— asking price is now above guide ($X); click to reprice or repair."` so players catch stale overpriced cars right away.
- **Accurate Session-Start & Startup Hitch Telemetry (`GameRoot`, `GameLogWriter`, `Simulation.Staff`):**
  - Moved `GameLogWriter` attachment after `DemoSetup.Build` / `PlayableScenarios.Build` (calling `sim.ProcessCommands()` on demo setup) so `[session]` logs real opening cars/staff/stalls instead of `0/0/0`.
  - Exposed read-only `Simulation.ReconLiftCount` (`"vehicle_lift"` inside `recon_bay`) and wired `GameLogWriter` to it so premade scenarios report real lift counts (`Lifts=6` on `regional_late`, not `Lifts=0`).
  - Added a `2.0`-second post-attach grace window in `GameLogWriter.SamplePerformance` so initial scene setup and `F9` QuickLoad frames do not emit false-positive `[perf] HITCH` alerts.
- **Verification:** Added `Single_overpriced_outlier_car_does_not_halve_traffic_for_fairly_priced_lot` (`CustomerTests.cs`); `DealershipTycoon.sln --no-incremental` built at **0 warnings, 0 errors**; full `DealershipTycoon.Sim.Tests` passed **554/554** (**545/545** non-soak tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `FrontEnd`, `Main` UI (`regional_late`, `PerfHitches=0`, `Lifts=6`, `Cars=60`, `Staff=15`, `ClippedWindows=0`, `Errors=0`), and 600-frame demo smoke (`--quit-after 600 -- --demo --fast`) all exited cleanly at `0`.

## Build 181 — Dealership Window Sales Sheet & Original Factory Monroney Sticker

- **Pure-Sim Window Sheet Builder (`WindowSheet`, `WindowSheetBuilder`):**
  - Added `OriginalStickerState` (`Pristine`, `Weathered`, `Missing`), `WindowSheetOption`, `OriginalWindowSticker`, and `DealershipSalesSheet` in `DealershipTycoon.Sim.Inventory`.
  - Deterministically reconstructs each vehicle's original new-car Monroney breakdown (`BaseMsrp + OptionalEquipment + DestinationCharge == TotalOriginalMsrp`), EPA City/Highway/Combined MPG estimates, assembly plant provenance, interior/exterior paint swatch, and standard factory equipment using catalog specs without touching `sim.State.Random` or leaking hidden `ActualMileage`.
  - Original factory sticker survival (`Pristine`, yellowed glovebox `Weathered`, or `Missing` with concrete reason) responds to factory-new status, salvage/rebuilt/flood title brands, wear/condition, age, prior owner transfers, and odometer rollovers (displaying public `DisplayedMileage` only).
- **Paper-Styled UI (`WindowSheetView`, `CarCard`, `CarDetails`, `CarActions`, `WikiWindow`, `WikiPages.Database`):**
  - Created `WindowSheetView` with authentic ivory/weathered/missing archival paper palettes, EPA fuel economy cards, itemized MSRP ledger, and a live 1985 FTC **Buyers Guide** box synced to `car.BuyersGuide` (`As Is` vs `30-day Warranty`) and `car.DiscloseProblems` (`DisclosedIssues` + quiet-disclosure dealer note).
  - Clicking a car on the lot (`CarCard`) now opens a `Manage car` | `Window Sheet` switcher right above the scroll view; `CarDetails` exposes a `Window sheet` button and `CarActions` links straight to `car:<id>` in the Wiki; `WikiWindow` embeds `WindowSheetView` (defaulting to **Original Factory Sticker**) directly on every individual `car:<id>` dossier page alongside an **Original sticker** summary row in Vehicle details.
- **Verification:** Added `WindowSheetTests.cs` (`4/4` passing, verifying pristine factory-new MSRP math, junker/salvage missing stickers, 5-digit rollover mileage privacy, live Buyers Guide & disclosure state, zero RNG consumption, and save/load determinism); `DealershipTycoon.sln --no-incremental` built at **0 warnings, 0 errors**; full `DealershipTycoon.Sim.Tests` passed **558/558** (**549/549** non-soak tests + **9/9** `ScenarioEconomyBalanceReport` & `PerformanceSoakTests`, `0` failed, `0` skipped); headless Godot `probe_b181.gd` (`crossroads_mid` and `route9_early`, `1280×720`) verified `CarCard` Window Sheet tabs, `CarDetails` `Window sheet`, and `WikiWindow` Monroney sheets (`PROBE_B181_PASS`, `ClippedWindows=0`, `Errors=0`, exit code `0`).

## Build 182 - Hiring warnings from a scripted playthrough

A scripted owner (`PlaythroughReport`, opt-in with `PLAYTHROUGH=1`) played 48 days on each premade lot and on the starter lot with four payrolls over eight seeds. No crashes, nonsense numbers or stuck states. It found one real trap and two things that are working as designed.

- **Trap:** on the starter lot a mechanic with no repair bay is paid to wait. Average equity change over 48 days and 8 seeds, at bids of 105% / 110% / 120% of the dealer price: owner alone +$3.5k / +$5.3k / +$3.4k; plus a salesperson +$3.7k / +$3.3k / +$5.9k; plus a salesperson and a mechanic -$2.4k / +$2.1k / +$3.8k; all three -$2.5k / -$1.6k / -$1.3k. Three parking spaces, not the crew, limit the lot: a salesperson roughly pays for himself, and the mechanic and porter lose $1k to $7k until there is a bay and enough cars.
- **Fix (UI only):** the candidate panel in Staff now says so under a mechanic when there is no repair bay, and under a porter when there is no bay and fewer than six sale spaces. No sim or save change; the economy is unchanged.
- **Budget check:** the auction's supply is not overpriced for the shoppers. A median shopper can afford 36% to 99% of each kind of car, with family, premium and utility priciest on the small lots. A bot that buys only what the shoppers can afford sells 8% to 12% more cars, cuts over-budget walkouts (Crossroads 41% to 33%), and ends with the same equity (Crossroads +$125.6k against +$133.0k, Route 9 +$14.6k against +$15.0k), because cheaper cars earn less each. Neither strategy dominates.
- **Growth path:** with more parking the same lot is healthy. Spaces cost about $90 and the gravel allows three more before paving is needed. Over 48 days and 8 seeds at the default 110% bid: owner alone +$6.0k, plus a salesperson +$13.3k (27.5 sold against 14.3), plus a salesperson and a porter +$12.9k, all three +$5.7k. A bay-less mechanic still costs about $7k, which the Staff warning covers.
- **Tried and dropped:** an upkeep charge on for-sale spaces past 12 ($12 a day each). It tripled Regional's utilities ($39k to $106k over 48 days) but moved its equity only 5% ($1.39M to $1.32M), because Regional sells about 700 cars in that time for $3.5M against $43k of wages. The pile comes from volume against wages, so only a retune of traffic, margins or wages would move it, and that changes every lot. It stays the owner's call.
- **Test:** `A_starter_owner_who_grows_the_lot_and_hires_a_salesperson_finishes_ahead` runs in the normal suite. It fails if the starter lot with extra parking and one salesperson stops finishing ahead, or stops beating the owner alone.
- **Checked, left alone:** "Over their budget" is the top reason shoppers leave on the bigger lots (25% Route 9, 26% Regional, 49% Crossroads), because the scripted bidder buys at random and not to match budgets. It is the Desk's cue to stock cheaper cars. Porters on small and mid lots mostly wait (5 moves in 48 days at Crossroads); the cost is small beside the equity gain. Regional's money pile stays an open question for the owner.

## Build 183 - Slower equity growth at Regional Auto Center

- Reduced Regional's scenario walk-in multiplier from 1.25 to 0.60 as requested by the owner. The change applies on load to existing Regional careers as well as new ones.
- Over 48 days at the default auction bid, the same seed went from 85.5% equity growth ($750k to $1.39M, 695 sales) to 55.8% ($750k to $1.17M, 509 sales). Across three tuned seeds, Regional gained 48.8–55.8% and sold 491–524 cars.
- The opt-in six-month playthrough now checks Regional's equity over three seeds. All six playthroughs passed, including one each on the starter lot, Route 9, and Crossroads. The game built cleanly, 41 focused tests passed, and Regional launched headless.
- **Regional restocking sensitivity:** Three paired 96-day runs at the default bid compared unrestricted auction picks with skipping cars whose guide-based asking price exceeded the typical shopper budget for their segment. The budget filter reduced the share of over-budget walkouts (17–22% versus 21–25%) and ended with lower equity in all three pairs. It sold 875 cars per run on average versus 939 and added about $129k less equity. Run the Regional-only comparison with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_restocking_comparison --logger "console;verbosity=detailed"`.
- **Regional in-house lending sensitivity:** Six paired playthrough cases compared lending off with Fair-or-better credit, 20% down, and 24% APR. The lending runs gained 71.6–90.1% equity in six months and 120.1–143.4% in a year. The controls gained 48.8–55.8% and 98.5–103.8%, respectively. Lending added about $257k to average year-end book equity. Open loan balances accounted for $126k–$162k per lending run. Year-end cash was higher in two of three pairs, and the lowest closing cash was lower in every lending run. Run the comparison with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_store_loan_comparison --logger "console;verbosity=detailed"`.
- **Regional down-payment check:** With credit eligibility and APR fixed, raising the minimum from 20% to 30% cut six-month book equity growth to 69.8–72.6%. At 35% down, growth was 55.0–67.7%, ending receivables fell to $31k–$67k, and the lowest daily closing cash improved over lending off in all three seed matches. The 35%-down cases still sold 945–1,012 cars over the year, with year-end cash higher than lending off in all three pairs. The tested down payments are player-selectable policies. Run these six cases with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_store_loan_down_payment --logger "console;verbosity=detailed"`.

## Build 184 - Account for store-loan note discounts

- Selling a note now records the gap between its unpaid balance and the cash buyout as a loss in the month of sale. Desk, Money, Analytics, and the Wiki distinguish it from a failed loan. The cash receipt, buyer terms, and existing scenario settings stay as before.
- In three Regional playthroughs at 35% down and 24% APR, selling open notes the next morning raised year-end cash by about $39k on average compared with holding them. Changes in year-end book equity ranged from −$44k to +$55k. The notes sold for $289k–$327k in each run, with $72k–$82k of discounts recorded in profit.
- The solution built cleanly, 20 focused regressions passed, and a headless Regional run sold an actual note from Money and verified the discount in the Cars sold page. Run the three strategy cases with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_selling_store_loan_notes --logger "console;verbosity=detailed"`.

### Regional factory restocking check

Three paired one-year runs compared auction-only replenishment with ordering new cars on auction mornings to replenish Regional's starting mix of 24 factory-new cars. The mixed strategy brought in 83–92 factory deliveries during the year, averaging $64k more cash and $61k more book equity at year-end. The equity gain from adding factory stock ranged from $107 to $92k, and peak daily closing floorplan debt was $0–$16.5k higher. Six-month equity grew 46.6–56.7% with mixed sourcing. All six runs passed, and the setup events for starting cars are excluded from delivery counts. Run the Regional-only comparison with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_factory_restocking --logger "console;verbosity=detailed"`.

Combining factory replenishment with Fair-or-better in-house lending at 35% down and 24% APR raised six-month equity growth to 60.3–71.1% and one-year growth to 122.2–129.8% across the same seeds. Every combined run finished with higher book equity than either strategy alone, and carried $48k–$57k in outstanding notes at year-end. All three ran to day 96. Run the combined case with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_factory_restocking_with_store_loans --logger "console;verbosity=detailed"`.

### Regional pricing check

Nine one-year runs compared pricing at guide, 8% over guide, and 16% over guide across the same three seeds. Each run restocked from auctions and kept in-house lending off. At-guide pricing averaged 988 sales and $456k in equity gains. The default 8% markup averaged 939 sales and $756k in equity gains, finishing with the highest equity in every seed. At 16%, average profit per sale increased to $1,296 from $1,063 at 8%, while sales averaged 631 and equity gains averaged $577k. All nine cases passed. Run them with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_pricing_comparison --logger "console;verbosity=detailed"`.

### Regional six-year validation

Three fresh careers (seeds 17, 29, and 47) used auction-only restocking at the default bid of 110% of wholesale and markup of 8% over guide, with in-house lending off. All three reached 72 months. Their first six months gained 37.4–53.3% equity. Year-six growth ranged from 8.5% to 13.4%, with two of the three growing faster than in year five.

Across these runs and the earlier seeds 3, 5, and 11, average annual equity growth was 100.6%, 24.9%, 12.7%, 10.8%, 9.1%, and 9.3%. Average dollar gains in years three through six were $239k, $231k, $216k, and $236k. Year-six gains rebounded as sales rose from 420 to 464 per career on average. The six runs show a sharp early slowdown followed by annual gains settling near $230k, with variation across seeds. Run the three new cases with `PLAYTHROUGH=1` and `dotnet test --filter Regional_six_year_growth_validation --logger "console;verbosity=detailed"`.

### Regional auction bid check

Nine matched one-year runs tested maximum bids at 105%, 110%, and 120% of wholesale across seeds 3, 5, and 11. Each run used auction-only restocking, priced cars 8% above guide, and kept store lending off. At 105%, average sales were 782, equity grew by $589k, and peak daily closing floorplan debt averaged $438k. At the 110% default, those figures were 939 sales, $756k in equity gains, and $535k in peak debt. At 120%, they were 981 sales, $748k in equity gains, and $601k in peak debt.

The 105% bid kept the lowest daily cash close higher in every matched run. The 120% bid increased peak debt in every run and led year-end equity in one of three seeds. The 110% default took the highest average equity with about $66k less peak debt than 120%. All nine cases passed. Run them with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_auction_bid_comparison --logger "console;verbosity=detailed"`.

### Regional six years with factory restocking and store financing

Seeds 17, 29, and 47 also ran for 72 months with ordinary factory orders to maintain the opening target of 24 new cars and store financing at Fair credit or better, 35% down, and 24% APR. The bid cap stayed at 110% of wholesale and prices at 8% over guide. First-half equity grew 52.3–70.6%, and year-six growth was 10.8–13.8%. Average year-five to year-six gains fell from $562k to $519k with the combined strategy. The matched auction-only careers gained $257k in year six, averaging 520 sales versus 719 with the combined strategy.

Every combined run ended with more equity and cash after six years. Average ending equity was $4.89M versus $2.75M, and average ending cash was $4.75M versus $2.63M. Outstanding store notes were $35k–$45k per run. The two strategies used the same seeds, and the combined run changed both sourcing and financing, so this comparison measures their joint effect. All three new cases passed. Run them with `PLAYTHROUGH=1` and `dotnet test --filter Regional_six_year_factory_restocking_with_store_loans --logger "console;verbosity=detailed"`.

Six follow-up runs isolated the two policies on the same seeds. The factory strategy added new-car orders to the auction stock and kept store lending off. The financing strategy kept auction-only stock and offered the same terms as the combined run.

| Regional strategy | Average equity after six years | Average cash after six years | Average equity gain in year six |
| --- | ---: | ---: | ---: |
| Auctions only | $2.75M | $2.63M | $257k |
| Add factory restocking | $4.57M | $4.46M | $493k |
| Add in-house financing | $2.96M | $2.83M | $231k |
| Add both | $4.89M | $4.75M | $519k |

Adding factory orders on their own produced about 85% of the combined strategy's average ending equity advantage over auctions alone. Adding lending to auction-only stock improved ending equity in two of the three seeds. Adding lending on top of factory stock improved ending equity in every seed, averaging $329k more. All six follow-up runs passed. Run them with `PLAYTHROUGH=1` and `dotnet test --filter "Regional_six_year_factory_restocking_without_store_loans|Regional_six_year_store_loans_with_auction_only" --logger "console;verbosity=detailed"`.

## Build 185 - Show actual sales cash inflows in Analytics

The Sales Cash Inflows chart counts the down payment when a store loan begins, then adds collections and note buyouts as the cash arrives. The profit and loss statement still records the contract value and subsequent losses under its existing accounting. The chart applies the correction to existing saves using their saved down payments and cash entries.

The Regional regression reproduced a $7,606 contract being charted as cash received on a $2,600 down payment. It now verifies the cash sale, down payment, and note buyout totals before and after reloading. The solution built cleanly, 37 focused tests passed, and a headless Regional launch with 23 store loans opened the corrected chart. No scenario tuning changed.

## Build 186 - Separate factory delivery fees from auction fees

Factory delivery fees have their own line in Money and the Analytics cash ledger and expense chart. Loading an older save reclassifies its factory delivery entries using the original transaction memo. Delivery still costs $150 per car and remains part of the car's purchase cost. Cash, floorplan debt, and profit use the same amounts.

The Regional regression checks the opening factory stock, a two-car order, and an auction inspection across live, current-save, and legacy-save data. All 25 focused tests passed and the solution built cleanly. A headless Regional launch showed the $3,600 opening delivery charge in Money under Factory delivery fees.

### Regional factory stock target check

Nine two-year trials kept Regional's opening stock and changed the number of factory-new cars the scripted owner tried to maintain. Auctions filled the rest of the lot at a 110% bid cap. Retail markup stayed at 8% and in-house lending stayed off. All three 24-car cases reproduced their checkpoints from the previous six-year runs.

| Target for factory-new cars | Average new cars on sale | Average cash after two years | Average equity after two years | Average peak floorplan debt |
| ---: | ---: | ---: | ---: | ---: |
| 12 | 10.3 | $2.03M | $2.16M | $472k |
| 24 | 17.4 | $2.23M | $2.35M | $484k |
| 48 | 28.2 | $2.14M | $2.27M | $592k |

The target of 24 led ending equity and cash in all three seeds. Targeting 12 saved about $12k in average peak floorplan debt and gave up $189k in average equity. Targeting 48 added $109k in peak floorplan debt and gave up $77k in average equity. In the 24-car cases, first-half equity grew 41.2–61.1%. All nine runs passed. Run them with `PLAYTHROUGH=1` and `dotnet test --filter Regional_two_year_factory_stock_target_comparison --logger "console;verbosity=detailed"`.

### Regional store-loan APR check

Nine two-year runs compared 12%, 24%, and 36% APR across seeds 17, 29, and 47. The owner kept eligibility at Fair credit or better and 35% down, ordered up to 24 new cars, bid at 110% of auction wholesale, and priced at 8% above guide. The 24% cases matched the earlier long-run checkpoints.

| APR | Average sales | Average loans written | Average net default write-offs | Average ending cash | Average ending equity |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 12% | 1,814 | 207 | $28k | $2.18M | $2.33M |
| 24% | 1,969 | 213 | $33k | $2.36M | $2.52M |
| 36% | 1,899 | 178 | $27k | $2.29M | $2.44M |

The 24% rate led ending equity in two of three matched seeds and improved average ending equity by about $173k over the same factory restocking strategy with lending off. The 12% cases finished about $19k below lending off on average, and the 36% cases wrote about 16% fewer loans than 24%. First-half equity growth stayed between 52.3% and 70.6% across all nine runs. All cases passed. Run them with `PLAYTHROUGH=1` and `dotnet test --filter Regional_two_year_store_loan_apr_comparison --logger "console;verbosity=detailed"`.

## Build 187 - Explain net worth in Analytics

The Overview and Financial Sheet explain how net worth is calculated. Analytics values stock at its invested cost, including repairs and paid floorplan interest. The scripted playthroughs value unsold inventory at acquisition cost and now report the Analytics net worth alongside that measure.

Six Regional reruns reproduced the earlier acquisition-cost checkpoints for the auction-only and factory-plus-lending strategies on seeds 17, 29, and 47. At year six the two measures differed by $18k–$32k across the six careers, and annual growth differed by about half a percentage point or less. The auction-only cases averaged $258k in year-six Analytics net worth growth. The factory-plus-lending cases averaged $516k. A headless Regional run confirmed the help text on both Analytics tabs. No valuation logic or scenario tuning changed.

## Build 188 - Reconcile monthly profit reports

The monthly chart, Financial Sheet, and Money now use the same operating costs. Refunds offset those costs, and the Money headline includes advertising. Inventory interest reduces gross profit through the car's invested cost when it leaves stock. Interest paid remains visible as a separate cash figure. Older daily snapshots derive their running cost from the existing gross and net profit figures.

The Regional regression reproduced $1,350 in chart running costs with $325 in net operating expenses. A headless Regional run showed $82,978 in both monthly profit views and $1,654 in interest paid separately. The solution built cleanly and 57 focused tests passed. No simulation balances or scenario tuning changed.

### Regional advertising check

Nine one-year runs across seeds 17, 29, and 47 compared no advertising with a continuous Highway Billboard or Radio & Newspaper campaign. Each scripted owner maintained a target of 24 factory-new cars, bid at 110% of wholesale, priced at 8% over guide, and kept in-house lending off.

| Campaign | Advertising cost | Average sales | Average year-end equity |
| --- | ---: | ---: | ---: |
| None | $0 | 1,086 | $1.577M |
| Highway Billboard | $8,160 | 1,161 | $1.693M |
| Radio & Newspaper | $15,360 | 1,191 | $1.728M |

Both campaigns improved ending equity in every matched run after paying for the ads. The billboard advantage ranged from $110k to $122k. Radio & Newspaper ranged from $3k to $319k and lifted first-six-month equity by 50.9–78.0% from opening. The nine runs passed, including advertising spend checks and exact reproduction of the no-ad checkpoints. Run them with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_continuous_advertising_comparison --logger "console;verbosity=detailed"`.

### Regional advertising with factory stock and store loans

#### Six-month opening check on fresh seeds

Eight consecutive seeds started with $750,000 equity, a 110% auction bid cap and 8% markup. The combined strategy also replenished up to 24 factory-new cars, ran both continuous ads from opening and offered Fair credit or better financing at 35% down and 24% APR. Both strategies used the live Regional settings.

| Seed | Auction-only growth | Combined growth | Combined ending equity | Outstanding store loans |
| --- | ---: | ---: | ---: | ---: |
| 101 | 37.6% | 67.6% | $1,256,661 | $74,754 |
| 102 | 49.9% | 80.5% | $1,354,002 | $75,032 |
| 103 | 52.4% | 81.0% | $1,357,505 | $63,802 |
| 104 | 44.1% | 80.7% | $1,355,531 | $71,469 |
| 105 | 58.2% | 100.0% | $1,500,081 | $92,887 |
| 106 | 48.4% | 92.2% | $1,441,450 | $71,414 |
| 107 | 61.1% | 95.2% | $1,463,776 | $90,075 |
| 108 | 48.3% | 79.6% | $1,347,213 | $70,764 |

Mean growth was 50.0% with auctions alone and 84.6% with the combined strategy. Three combined runs reached at least 90% growth. Seed 105 doubled by $81, closing with $1,311,705 cash and $1,515,496 Analytics net worth. Equity includes outstanding store loans at book value. This comparison measures the full strategy together and cannot isolate the effect of any single choice.

All eight paired tests passed. The 25–65% growth check applies to auction-only runs. Combined runs check solvency, factory deliveries, lending and ad spend without imposing a growth ceiling. Reproduce with `PLAYTHROUGH=1` and `dotnet test --filter Regional_six_month_opening_comparison --logger "console;verbosity=detailed"`.

#### Removing one strategy from the three fastest openings

Nine additional six-month runs on seeds 105–107 removed one choice at a time from the combined strategy above. Each column of percentages shows equity growth from $750,000. The controls come from the paired opening check.

| Strategy | Seed 105 | Seed 106 | Seed 107 | Mean growth | Mean sales | Mean ending cash |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| All three | 100.0% | 92.2% | 95.2% | 95.8% | 722 | $1,274,391 |
| No factory orders | 90.4% | 73.5% | 77.4% | 80.4% | 674 | $1,176,826 |
| No in-house lending | 89.6% | 71.1% | 95.2% | 85.3% | 705 | $1,276,555 |
| No ads | 67.5% | 63.3% | 61.3% | 64.0% | 575 | $1,018,653 |

Removing both ads had the largest effect in every seed, lowering ending equity by $216,523–$254,016 after saving $11,760 in ad costs. Removing lending raised cash by $103,987 on seed 107 while equity rose just $54. The full strategy still had $90,075 in outstanding loans on that seed. These seeds were selected for unusually fast growth with all three choices, so the differences describe those openings only.

All nine runs passed. Use `PLAYTHROUGH=1` and `dotnet test --filter Regional_six_month_opening_without_each_strategy --logger "console;verbosity=detailed"` to reproduce them.

#### Regional auction-only rebound in year six

Three six-year replays at 110% auction bids and 8% markup measured actual arrivals, sales per arrival and the daily closing count of cars available for sale. Each cell shows year five followed by year six. All three replays matched their original cash, equity, sales and sourcing checkpoints.

| Seed | Arrivals | Sales per arrival | Sales | Cars for sale at close | Auction wins | Trade-ins | Average sale profit |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 17 | 1,356 → 1,408 | 29.79% → 34.16% | 404 → 481 | 5.7 → 7.5 | 178 → 242 | 247 → 263 | $975 → $940 |
| 29 | 1,393 → 1,672 | 30.37% → 38.04% | 423 → 636 | 6.0 → 9.6 | 198 → 311 | 241 → 352 | $804 → $808 |
| 47 | 1,399 → 1,304 | 30.52% → 34.05% | 427 → 444 | 7.6 → 7.3 | 196 → 176 | 249 → 294 | $1,054 → $1,055 |

Seed 29 added 213 sales while its annual equity gain rose from $131,443 to $298,111. Multiplying the change in arrivals by the mean of the two conversion rates accounts for about 95 additional sales. The change in conversion at the mean arrival count accounts for the other 118. This arithmetic does not establish what caused either change. Consumer confidence averaged 0.981 in year five and 0.887 in year six across all three seeds.

The scripted owner had 128 sale spaces but averaged fewer than ten cars available at close in both years on all three seeds. Closing stock excludes vehicles held off sale and does not measure daytime availability. Reproduce with `PLAYTHROUGH=1` and `dotnet test --filter Regional_six_year_growth_validation --logger "console;verbosity=detailed"`.

#### Regional stock available during opening hours

The six-year auction-only controls sampled stock on the hour while open. Each seed had 820 samples in year six. Cars in repair or awaiting repair count separately from other cars held off sale. The age column counts the subset of those other held cars owned for at least one game year.

| Seed | For sale | In repair or queue | Held outside repair | Held and aged | Auction lots selected | Skipped for space |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 17 | 8.8 | 3.6 | 106.8 | 86.8 | 326 | 4,330 |
| 29 | 11.4 | 2.7 | 103.5 | 79.7 | 403 | 4,253 |
| 47 | 8.3 | 2.6 | 111.6 | 87.5 | 228 | 4,428 |

The scripted owner subtracts every owned non-service car from the 128 sale spaces before bidding. Across 13,968 year-six offers, the script passed over 13,011 because it had filled that allowance. None reached the cash check and failed it. The shop queue accounted for fewer than four cars on average in each run. All 90 previous output lines matched the three earlier traffic replays.

Three more auction-only careers gave the oldest held cars priority among uninspected cars on stalls. The owner also filtered out cars awaiting repair and cars the shop could no longer help. Both scripts selected at most two cars per day. This compares the combined selection changes. The number of successful inspections can differ.

| Seed | Six-month growth | Year 6 cars for sale | Year 6 in repair or queue | Year 6 sales | Year 6 equity gain | Closing equity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 17 | 57.1% | 26.6 | 50.3 | 1,094 | $760,125 | $6,320,885 |
| 29 | 36.3% | 55.1 | 14.2 | 1,355 | $820,569 | $5,426,827 |
| 47 | 54.3% | 71.2 | 14.0 | 1,428 | $1,158,209 | $7,496,710 |

Mean year-six sales increased from 520 to 1,292 and mean closing equity from $2.746M to $6.415M. Percentage growth slowed in every priority run from year five to six. The lower auction-only baseline therefore depends heavily on the scripted owner's inspection choices. All three priority runs passed. Use `PLAYTHROUGH=1` and `dotnet test --filter Regional_held_stock_inspection_priority --logger "console;verbosity=detailed"` for this comparison.

#### Separating inspection order from filtering

Six more Regional auction-only careers isolated the two changes above. Filtering excludes cars awaiting repair or with no further work the shop can identify. Priority sorts held cars first, then by oldest acquisition date within each group. All policies start with uninspected cars on stalls and select at most two per day. Each row averages seeds 17, 29 and 47. Repair jobs cover all six years. Availability and sales cover year six.

| Inspection policy | First six months growth | Repair jobs | Cars for sale | Sales | Closing equity |
| --- | ---: | ---: | ---: | ---: | ---: |
| Original | 47.4% | 1,013 | 9.5 | 520 | $2.746M |
| Filter only | 48.4% | 1,148 | 9.3 | 488 | $2.874M |
| Priority only | 49.8% | 875 | 26.2 | 1,004 | $5.506M |
| Filter and priority | 49.2% | 1,102 | 51.0 | 1,292 | $6.415M |

Priority alone added $2.41M–$2.96M in closing equity versus the original on every seed despite completing fewer jobs. Filtering alone left an average of 87.6 cars aged at least one year held outside repair in year six. Both priority policies reduced that average to 0.0. Adding filtering to priority raised closing equity another $487k–$1.50M. A balance check based solely on the original owner understates the returns available through active inventory management.

All six additional careers passed. Run with `PLAYTHROUGH=1` and `dotnet test --filter Regional_inspection_selection_comparison --logger "console;verbosity=detailed"`. These are test-owner choices only.

#### Gradual advertising reach

The test owner started both campaigns on day one and paid the full $245 per day. Only the traffic bonus changed. It started at 1/24 of the combined 39% bonus and grew by the same amount each day until reaching full strength on day 24. Sentiment, mood, stock orders and loan policy stayed the same. This experiment runs only in the test harness.

| Seeds 101–108 | Immediate reach | Three-month buildup |
| --- | ---: | ---: |
| Mean growth at month three | 36.3% | 27.5% |
| Mean growth at month six | 84.6% | 77.7% |
| Highest growth at month six | 100.0% | 88.4% |
| Runs reaching 90% growth | 3 of 8 | 0 of 8 |
| Mean sales by month six | 693 | 658 |
| Mean cash at month six | $1,200,135 | $1,155,289 |

Growth fell in all eight openings at month three and six of eight at month six. The largest dollar reduction came on seed 108 ($98,348), which had originally grown 79.6%. Slower reach also affects openings that were already below 90%.

Three separate one-year runs on seeds 17, 29 and 47 showed why the first eight results need qualification. Seed 17 rose from 83.5% to 92.2% growth at six months. Across all eleven seeds, mean six-month growth fell from 84.6% to 78.8% and the number reaching 90% fell from four to one. The three one-year runs averaged $1.899M closing equity versus $1.829M with immediate reach. Seed 17 gained $286,086 at year end while seeds 29 and 47 lost $42,546 and $34,986 respectively.

The follow-up ran both schedules through month twelve for all eleven seeds. Each owner paid $23,520 for the year. The 22 runs reproduced all 168 earlier monthly checkpoints for cash, equity, sales and auction purchases.

| Eleven-seed average | Immediate reach | Three-month buildup |
| --- | ---: | ---: |
| Equity at six months | $1,384,785 | $1,340,863 |
| Equity gained in months 7–12 | $480,570 | $543,219 |
| Year-end equity | $1,865,356 | $1,884,081 |
| Year-end cash | $1,693,728 | $1,710,068 |
| Annual sales | 1,215 | 1,224 |

The slower start cost about $44k in average equity at six months. By year end, gradual reach was ahead by $18,725 on average but behind in six of eleven pairs. The median paired difference was −$6,104. Without seed 17, the average difference was −$8,011. The evidence suggests a slower opening with similar annual earnings, with no consistent advantage for either schedule.

All eleven paired tests passed, including spend checks. Run with `PLAYTHROUGH=1` and `dotnet test --filter Regional_ad_ramp --logger "console;verbosity=detailed"`. The live settings remain unchanged.

#### Audience overlap experiment

In six one-year simulations, both campaigns ran from opening with factory restocking, 35% down and 24% APR for Fair credit or better. The test assumed half the billboard audience already saw Radio & Newspaper. This reduced the combined arrival bonus from 39% to 31.5% only in the experimental runs. Campaign costs ($23,520 per year), sentiment and mood effects stayed the same.

| Seed | Current six-month growth | With overlap | Change in year-end equity |
| --- | ---: | ---: | ---: |
| 17 | 83.5% | 82.1% | +$52,965 |
| 29 | 79.4% | 73.4% | −$24,239 |
| 47 | 91.3% | 92.2% | +$124,179 |

Mean six-month growth fell from 84.7% to 82.6%, but the fastest opening got faster. Mean year-end equity rose from $1.829M to $1.880M. These three seeds give little support for using this adjustment to prevent near-doubling. The live settings remain unchanged. All six cases passed and all 36 monthly control rows matched the original runs. Reproduce with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_ad_overlap --logger "console;verbosity=detailed"`.

#### Individual campaign comparison

With lending enabled (Fair credit or better, 35% down, 24% APR), six single-campaign runs filled in the middle two rows below. The controls use the same seeds 17, 29 and 47 and the same factory and auction restocking. All campaigns started on opening day.

| Campaign | Annual spend | Mean six-month growth | Six-month range | Mean six-month sales | Mean year-end equity |
| --- | ---: | ---: | ---: | ---: | ---: |
| None | $0 | 62.2% | 52.3–70.6% | 585 | $1.725M |
| Highway Billboard | $8,160 | 68.0% | 58.1–73.8% | 632 | $1.761M |
| Radio & Newspaper | $15,360 | 74.6% | 63.5–81.6% | 639 | $1.771M |
| Both | $23,520 | 84.7% | 79.4–91.3% | 715 | $1.829M |

Both campaigns together beat either single campaign at six months in every seed. The billboard alone kept growth below 74% across these runs and finished about $36k ahead of no advertising on average. All three advertising strategies trailed no advertising at year end on seed 17. The sample supports testing overlap between campaigns if Regional needs a slower opening. The current arrival calculation adds 15% and 24% before traffic limits. All six new cases passed, including spending checks, with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_single_ad_with_lending --logger "console;verbosity=detailed"`.

Three further one-year runs with both ads active and lending disabled complete the comparison below. Each row averages seeds 17, 29 and 47 with $750k opening equity, a target of 24 new cars, 110% auction bids and 8% markup. The ads ran from opening whenever enabled.

| Both ads | Store loans | Six-month sales | Six-month equity growth | Year-end equity | Year-end cash |
| --- | --- | ---: | ---: | ---: | ---: |
| Off | Off | 562 | 53.2% | $1.577M | $1.466M |
| Off | On | 585 | 62.2% | $1.725M | $1.552M |
| On | Off | 682 | 76.1% | $1.802M | $1.698M |
| On | On | 715 | 84.7% | $1.829M | $1.676M |

Advertising added about 23 percentage points of early growth with or without lending. With both ads running, lending added 8.6 points and took the fastest seed (47) from 81.6% to 91.3% growth. By year end, lending alongside both ads added $28k in average equity but left $22k less cash. If the opening pace needs revisiting, test Regional advertising first. These three seeds provide limited evidence for changing lending terms. All three new cases passed, including the $23,520 ad spend check. Reproduce with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_both_ads_without_lending --logger "console;verbosity=detailed"`.

Six matched one-year runs compared both continuous campaigns with advertising off. Both groups targeted 24 new cars and offered in-house financing at Fair credit or better, 35% down, and 24% APR. Running both ads cost $23,520 per year. Six-month equity growth rose from 52.3–70.6% without ads to 79.4–91.3% with ads. The advertised strategy gained $635k in the first half and $444k in the second half on average.

The two ads raised average year-end equity from $1.725M to $1.829M after advertising costs and increased average sales from 1,146 to 1,234. Individual equity differences ranged from −$22k to +$181k. One aggressive run approached a six-month doubling under the existing Regional setting. All six cases passed and the controls matched earlier checkpoints. Run them with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_advertising_with_factory_and_lending --logger "console;verbosity=detailed"`.

Three additional cases started the same two campaigns in month seven. The delayed strategy spent $11,760 per year and matched the no-ad group for the first six months. It ended at $1.860M in average equity, $136k above no ads and $31k above year-round ads. Delaying won in two of three comparisons with year-round ads, with effects from −$118k to +$188k. Average ending cash was about $1.676M with either timing. All nine cases now pass under the same test filter, with the earlier controls reproduced exactly.

Three extensions kept both campaigns active from month seven through year six, paying $129,360 per career. They reproduced the one-year results and finished with $5.045M average equity and $4.888M average cash, about $151k and $138k above the matched six-year factory-and-lending runs with ads off. The ending equity advantage ranged from $7k to $361k. Average annual gains held at $583k in year five and $584k in year six, while average percentage growth dropped from 15.3% to 13.1%. Year-six equity gains with ads off averaged $519k. All three extensions passed. Run them with `PLAYTHROUGH=1` and `dotnet test --filter Regional_six_year_delayed_advertising_with_factory_and_lending --logger "console;verbosity=detailed"`.

## Build 189 - Borrow without choosing a purpose

Money now asks for the amount and repayment term when opening a bank loan. The quote uses the previous default rate, and loan details keep the original purpose for existing contracts.

The solution built cleanly and 43 bank-loan, store-loan, and save tests passed. Headless Regional took a $10,000 bank loan at the quoted 11.9% APR. A second Regional UI check verified one-point mouse and keyboard steps, five-point Shift steps, and a typed 27.5% in-house APR.

## Build 190 - Add table controls to the Financial Sheet

The Analytics Financial Sheet now supports Ctrl+A, Ctrl-click and Shift-click selection, and the same column resizing, ordering, and visibility controls as the game’s other shared tables. Amounts and percentages sort by value. Month headers keep their calendar dates and use stable positions to store column preferences. Copy TSV still exports the full sheet.

Headless Regional verified all-row, toggle, and range selection in Staff and Analytics. The Financial Sheet test dragged Total from 102 to 144 pixels, hid Share %, sorted the signed amounts, and checked that the column choices survived a restart. The solution built cleanly and all seven Analytics tests passed.

## Build 191 - Fit table columns when opening windows

Windows with configurable tables now widen on opening when their visible columns need more room, up to the available viewport width. Analytics also fits the columns when changing tabs or the sheet’s month range. The Wiki sizes its database pane around the chosen columns. Dragging a divider or resizing a window takes precedence over automatic sizing.

Headless Regional opened a 762-pixel Staff table and a 1,056-pixel Wiki table using saved wider columns. Divider drags widened Staff’s table by 85 pixels and gave the Wiki article 90 extra pixels. Hiding and reopening the database preserved the dragged position. The solution built cleanly and 16 Analytics and Wiki tests passed.

## Build 192 - Keep blank cells at the end of table sorts

The shared sorter leaves blank and dash cells at the bottom in either direction, including cells with a hidden numeric value. Changing a cell also clears any previous numeric key when the new value has none. Multi-column sort markers handle double-digit ranks, and text with long runs of digits compares numerically without overflowing.

Factory orders now use one selection for both row highlighting and quantity changes. Headless Regional verified Ctrl+A across 65 trims, Ctrl-click to remove one, and Shift-click to set quantities across three. It also verified ascending and descending Staff Analytics gross profit with six numeric values and nine blanks. The solution built cleanly and 33 focused tests passed.

## Build 193 - Sort unchecked vehicles after known problems

The Wiki’s Problems column distinguishes an unchecked car from one inspected with no problems found. Known counts sort numerically in either direction and unchecked cars stay at the bottom. The query uses only defects known to the dealer.

The Regional regression covers unchecked, zero, one, and two known problems. Headless Regional verified both sort directions on the first page, with 63 known counts followed by 37 unchecked cars. The solution built cleanly and 35 Wiki, Analytics, and inventory tests passed.

## Build 194 - Copy selected Wiki database rows

The Wiki database shows a count on Copy selected whenever rows are selected. Ctrl+A selects every filtered match across pages, and Ctrl+C or Copy selected copies those rows as TSV. The export follows the current sort order and includes only the columns shown, in their current order.

Headless Regional selected all 1,139 model-year rows, checked that selection survived paging, and invoked Ctrl+C. The TSV regression checks reordered columns and rows spanning a page boundary. The solution built cleanly and 18 Wiki and Analytics tests passed.

### Regional repair policy check

Nine matched one-year runs across seeds 17, 29, and 47 compared the default price-band repair policies with QuickFlip or QualityBulletproof on every car. The owner kept the same inspection rate and approval cutoff, used auction and factory stock, and kept advertising and lending off.

| Repair policy | Average sales | Average net recon cash cost | Average comeback cash cost | Average ending equity |
| --- | ---: | ---: | ---: | ---: |
| Default by price band | 1,086 | $34k | $25k | $1.577M |
| QuickFlip in all bands | 1,010 | $16k | $22k | $1.509M |
| QualityBulletproof in all bands | 1,065 | $53k | $24k | $1.557M |

QuickFlip reduced recon spending and finished below the default equity in all three runs. QualityBulletproof beat the default equity in one of three runs. The default checkpoints reproduced and all nine cases passed. Run the comparison with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_recon_policy_comparison --logger "console;verbosity=detailed"`.

### Regional repair estimate cutoff check

Nine matched one-year runs held the default repair tiers fixed and compared approving flagged estimates with skipping estimates over 25% or 10% of a car's current retail value. All used the same factory and auction sourcing with advertising and in-house lending off.

| Estimate policy | Average plans skipped | Average sales | Average net recon cash cost | Average ending equity |
| --- | ---: | ---: | ---: | ---: |
| Approve flagged estimates | 0 | 1,086 | $34k | $1.577M |
| Skip above 25% | 24 | 1,006 | $16k | $1.548M |
| Skip above 10% | 39 | 976 | $9k | $1.513M |

The 10% cutoff lowered ending equity in every matched seed. The 25% cutoff finished ahead in one of three. Approving the estimates finished about $29k above the 25% cutoff and $64k above the 10% cutoff in average ending equity. All nine runs passed, exact approval-control checkpoints were reproduced, and the tests used the normal Skip Repairs command. Run the comparison with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_recon_cutoff_comparison --logger "console;verbosity=detailed"`.

### Regional selective repair check

Six one-year runs used the same sourcing and default repair tiers. For estimates flagged above 25% of retail, the owner removed the most expensive remaining part until the projected retail gain covered either 100% or 125% of estimated cost. The projection uses the shop's public guide and does not guarantee a sale price.

| Seed | Break-even equity | 25% return equity | Parts removed at 25% | Change in sales |
| --- | ---: | ---: | ---: | ---: |
| 17 | $1,655,929 | $1,655,929 | 0 | 0 |
| 29 | $1,476,258 | $1,462,367 | 2 | −31 |
| 47 | $1,598,947 | $1,636,129 | 1 | +51 |

All 65 flagged plans met break-even without edits and reproduced the approve-all results. The stricter rule removed three parts across the three runs and skipped no whole plans. Average equity rose $7,764 (0.49%), with the entire net gain coming from seed 47. The mixed results give little reason to change the default policy. All six runs passed with `PLAYTHROUGH=1` and `dotnet test --filter Regional_one_year_selective_recon --logger "console;verbosity=detailed"`.

## Build 195 - Management windows and playability audit

- Windows recover their previous dimensions when the UI scale returns to normal. Closing a rolled-up window and reopening it shows its contents. Money and Desk fit saved column widths on both sides of the divider where space permits. Manually dragged dividers and window sizes take priority.
- Staff hiring actions and auction details wrap. Marketing buttons stack, and Controls explains selection, column adjustment, dividers and number shortcuts.
- Ctrl+A can select the single visible data table in the front window without a preliminary click. Text fields retain their shortcuts. In a view with multiple tables, focus the intended one first.
- Analytics keeps selections and scroll anchors across refreshes. District rows have unique IDs, and the deal ledger tracks the original transaction through filtering. Loading a save clears stale table picks. The camera edge-pan setting stays synchronized between Settings and the game menu.

Run `./tools/ui_audit.ps1` from PowerShell on Windows. The runner builds the game and uses an isolated folder under `build/ui-audit/` for settings, logs and saves. The headless check opens a seeded Regional scenario with a week of loan history. It checks the main menu, 16 management windows, all 15 Wiki categories, saved column widths, UI scaling, ultrawide layout, keyboard selection, hiring, Build/Live switching and save/load. Some actions use control signals directly. The checks measure layout and behavior and do not assess rendered artwork or physical mouse feel.

The audit passed with 450 checks and again with 441. The count includes individual rows and visible controls. All 791 simulation tests outside PerformanceSoakTests and ScenarioEconomyBalanceReport passed with the default test environment. Separate headless input checks covered dragging Staff and Wiki dividers, resizing and hiding financial columns, sorting, range selection, factory quantities, borrowing, APR entry and Wiki selection across pages. Deal, trade-in and repair previews also fit at 100% and 120% UI scale. No simulation tuning changed.

## Build 196 - Repair line controls

Repairs shows numbered waiting positions and days on lot. Select waiting cars with Ctrl-click or Shift-click, then choose Front, Earlier, Later or Back. Groups retain line order even when the table is sorted. Oldest stock first rearranges only the selected positions, keeping ties stable. Ctrl+A includes every waiting job. Assigned work and plans already underway keep their places.

The existing save format records the new order. The solution built cleanly, 46 repair-related tests passed, and the headless UI audit passed 441 checks. A separate headless mouse test moved the second waiting car to first and verified its selection survived.

## Build 197 - Automatic markdowns on used cars

Open Store policies > Selling > Markdown schedule and profit protection. The default schedule starts after 30 days on the lot, then cuts 3% of the current sticker every 7 days down to $500 above total invested. Change all four settings before enabling automatic cuts. The preview estimates the next midnight using current availability and costs. Actual cuts happen after overnight interest posts. A notification reports the total reduction.

Only used cars available for sale on display qualify. Cars in a deal, held off sale, away or waiting on repairs miss that review. There is no catch-up discount. In Cars, check Skip automatic price cuts to protect an individual sticker. The exception survives a save and resets if the car is repossessed.

Gross uses purchase price, auction buyer fees, reconditioning and interest. It excludes overhead and future expenses. Once used stock reaches the review age, staff also respect the configured minimum and their existing negotiation limits, including on protected cars. A lower posted price takes precedence and staff cannot discount it further. The policy never raises a sticker.

Save format 42 adds the schedule and individual exceptions. Earlier saves load with automation disabled. Existing scenario tuning is unchanged.

Verified with a clean solution build, 802 simulation tests excluding PerformanceSoakTests and ScenarioEconomyBalanceReport, and 461 headless UI checks including the saved policy and protected used car.

## Build 198 - Shop workload and finish estimates

Repairs groups delays by cause and adds a sortable Labor left column. Before diagnosis the estimate covers the inspection or teardown only. Once the findings are available, it includes unfinished repairs and cleaning. Unassigned cars use standard labor times. Assigned work uses the mechanic's speed and specialty, and preserves time already worked.

An active job shows its projected finish using the store calendar. A future break, a different technician or another delay can change the estimate. Waiting jobs have no promised finish time. Approvals and parts waits remain visible separately.

The solution built cleanly. All 128 targeted tests and 461 headless UI checks passed. A separate shop preview verified the labor column and horizontal fit at 100% and 120% scale and moved a queued job via mouse input. No change to scenario tuning or save format.

## Build 199 - Reserve repair jobs for a mechanic

Select one or more cars in Repairs and use Assign mechanic. The menu shows specialties, diagnostic and repair skills, and the number of reservations. A dot in Status marks reserved jobs. Hover for the mechanic's name. Any mechanic releases the reservation.

Other mechanics can take later eligible jobs. Reservations stay with the visit through approval, parts delivery and closing. A mechanic already working on a car keeps the job. Cancelling, finishing, subletting or losing the employee frees the reservation. Forecasts use the selected mechanic's skills before work starts.

Save format 43 preserves reservations. Earlier saves keep automatic dispatch. The solution built cleanly and 137 targeted tests and 461 UI checks passed. A separate headless shop test assigned two selected waiting cars, excluded an active job and released both reservations. No scenario tuning changed.

## Build 200 - Auction purchase limits

Select at least two open lots in Auction to set a budget including buyer fees, a maximum number of purchases and a minimum estimated gross per car. Zero disables each optional limit. Settings apply to each submitted batch and reset on loading a career. The percentage still sets the initial bid ceiling. Single-car and live bidding use their own controls.

Bids follow the displayed order. Each win uses the actual hammer price and buyer fee. Losses use neither money nor a purchase slot. The Bid cap column shows the ceiling before earlier wins use up budget. Hover for the estimated gross or the reason for a skip. Est. gross is also available through the column chooser. The calculation uses the public retail guide less the bid and fee. It excludes future repairs, interest, overhead and separate inspection charges. Rival limits remain hidden.

The preview uses opening bids to estimate how many cars you can afford and shows the most you could spend. If the bid cap falls below the opening price or a limit prevents a purchase, the lot stays open. Scenario tuning and save format are unchanged.

Verified a clean solution build, 70 targeted tests, and 469 headless UI checks. A separate playtest selected 12 lots with a $20,000 budget and a one-car limit. One purchase settled at $9,425 plus a $200 fee. The other 11 lots remained open. The panel fit at 100% and 120% scale.

## Build 201 - Reusable auction buying criteria

Open Store policies > Buying or use Buying criteria in Auction. Set maximum age in model years, maximum displayed mileage and minimum auction grade. You can require an inspection and exclude known defects or observed symptoms. Zero removes an age or mileage limit. The policy previews matches across the current open auction before bid limits.

Enable Apply criteria to batch bids to enforce these choices. Pick matches selects eligible open cars within the current search. Pick for inspection selects candidates that meet the other criteria and still need an inspection. Picking spends nothing. Review the inspection price and request reports, then pick matches again. Reports can reveal problems that rule a car out. A single match can use the batch controls.

Batch bids recheck each lot at submission and leave skipped lots open. Individual max bids and live bidding remain manual. The optional Grade column uses the public auction grade. Mileage uses the displayed odometer, including possible rollovers. Save format 44 stores the criteria by career and loads older saves with criteria disabled. Scenario tuning is unchanged.

The solution built cleanly. All 123 targeted tests and 478 headless UI checks passed, including inspection gating, candidate selection, save compatibility and quicksave verification.

## Build 202 - Aging stock and automatic dealer sales

Open Store policies > Selling > Automatic dealer sales. Review cars shows the next midnight's candidates at current offers and interest rates, even while automation is off. The default rule is disabled, with a 60-day minimum age, break-even gross and a one-car daily limit. Stop automatic sales to edit these limits. A negative minimum explicitly permits a loss. Offers must cover the remaining car loan.

Only used cars on display and for sale qualify. Cars with shoppers, repair orders or automatic dealer sale exemptions stay on the lot. Each midnight, interest and scheduled principal payments post first. Eligible cars sell oldest first through the regular dealer sale process, before markdowns. The preview can change as offers and availability change. Excluding one car may bring the next one into the preview.

Cars shows today's dealer offer, gross, cash after loan payoff and a seven-day interest projection with principal due separately. Optional sortable columns are available from the table header. Gross deducts total invested. Cash released deducts outstanding principal. Exclude from automatic dealer sales protects an individual car and leaves manual sale and markdown controls independent.

Save format 45 stores the policy and individual protections. Older careers start with automation off. No scenario tuning changed. The build succeeded, 77 targeted tests passed and the headless audit passed 486 checks, including the review link, enabling and stopping sales, and saving a protected car.

## Build 203 - Review automatic inventory changes

Open Store policies > Selling > View automation history to see the World Wiki log filtered to Inventory automation. Select a batch to see the cars. Add a VIN to the search to find a particular car. Price cuts show the previous and new stickers. Dealer sales show the sale price, loan payoff, cash received and gross. Manual sales keep their ordinary disposal records. The new log starts with the first automated changes after updating and uses the existing save format. Wiki links now apply search terms before loading the table.

A Regional seed 17 regression test runs one compressed month with accelerated rules, two reloads and hourly loan and repair queue checks. Three reserved jobs finished, with 80 price cuts, six automatic dealer sales, six auction wins and 58 retail sales. These are stress-test settings. The Regional tuning and smaller lots are unchanged.

## Build 204 - Repair decisions

Repairs now compares projected gross after the remaining work with two alternatives, selling as-is at guide and selling to a dealer today. Repair advantage is the difference versus the better alternative. The estimate allows two days to sell at guide plus the remaining parts wait for repaired stock. It includes cleaning and projected loan interest at current rates, including scheduled principal reductions. Extra shop delays, changes in sale prices and warranty costs can change the result. Kits in stock can reduce projected wait times. Previewing a plan does not reserve kits.

The Repair bill column excludes finished or skipped parts. Right-click the queue header to add Repair advantage, After repairs, As-is gross, Dealer gross and Parts days. Check the plan for estimated costs including cleaning. Change a repair method to update the quote while paused. Sell to dealer is available while approval is pending. Confirmation shows the payoff impact and warns about lost auction return rights. The command rechecks approval, offer, outstanding loan and investment before completing a sale.

Run tools/ui_audit.ps1 -Shop for a populated shop, narrow divider, method changes and dealer cancellation. The standard audit still covers all 16 windows. No save format or scenario tuning changes.

## Build 205 - Mechanic availability and reserved parts

Assign mechanic lists idle mechanics first and shows each person's current activity, skills and reservation count. The selected job shows what its assigned mechanic is doing.

Change individual methods before the mechanic orders parts or starts the work. After that, the plan shows the committed methods and marks kits reserved from the parts room. Duplicate approvals cannot restart a waiting job, and a new inspection cannot replace an existing repair plan.

A reserved kit holds its shelf space until installation. Canceling the job returns unused kits to available stock, including after loading a save. Installed kits stay charged to the car. The Market and Repairs windows distinguish available and reserved quantities. No changes to save format or starting lot tuning.

## Build 206 - Automatic parts orders

In Market > Parts and stock, expand Automatic parts orders. Select a part type, set the number of available kits to keep and repeat for other types. Zero excludes a type. Set one daily budget and a cash reserve for the whole order. The preview uses current prices and cash. Enable automatic orders to start, or stop them to edit targets and limits. The Target column shows saved targets separately from the manual To buy column.

At midnight after bills, the shop checks prices, available space and cash again. It fills the lowest available stock first, skipping unaffordable kits. Reserved kits still occupy shelf space. The cash reserve applies to automatic parts purchases only. Automatic orders leave manual orders alone. Purchases appear in the ledger and the World Wiki under Inventory automation.

Save format 46 stores the rule per career. New and existing careers start with automatic orders off. No scenario tuning changed.

## Build 207 - Parts usage and shortages

Open Market > Parts and stock and select a category to review the last seven in-game days, including today. Right-click a column heading to add Requests 7d, Installed 7d, Shortages 7d and Peak/day. The stock details also show how many kits are reserved right now.

A request counts when the mechanic checks the shelf for a part that would otherwise require delivery. A shortage counts each missing kit. The longest delivery estimate is the longest quoted lead time among those shortages. Several parts can arrive together. Installed counts kits actually used from your shelves. A canceled job can still contribute to demand, and kits reserved before the seven-day window can count as installations today.

Under Automatic parts orders, Use peak daily demand copies the busiest day's requests for the selected category into its target. It leaves spending disabled. Review the preview, daily budget and reserve before enabling orders.

Save format 47 stores daily totals by category. Older careers begin tracking after loading. Existing order settings and starting lot tuning are unchanged.

## Build 208 - Bulk stock targets

In Market > Parts and stock, open Automatic parts orders and select multiple types with Ctrl-click, Shift-click or Ctrl+A. Stop automatic orders before changing targets. Enter one quantity for the selection, enter zero to clear those targets, or use each type's seven-day peak demand. Peak mode leaves types with no recent requests unchanged.

Review target changes shows the old and new values and estimates the order across all types at current prices. Cancel keeps the saved targets. Confirm saves the changes and clears the selection. No purchase is made until you separately enable automatic orders and the nightly rules run. The daily budget, cash reserve, manual order and unselected targets are preserved. No save format or starting lot changes.

## Build 209 - Aging inventory and automatic sale protections

In Cars, use Long time in stock to see the age threshold and projected seven-day interest for the filtered cars. Select two or more cars and open Protections to exclude used cars from automatic price cuts, dealer sales or both. Each action counts only cars it will change. Removing protections requires confirmation. These settings leave manual pricing, manual sales and store-wide policies alone.

Protected stock shows cars with either exclusion. Price cut preview shows eligible cars and the projected reduction in Next step. Hover the reduction to see the projected sticker. Open it from Store policies > Selling > Markdown schedule and profit protection > Review price cuts. The preview includes projected midnight interest and skips scheduled dealer sales. It also works while markdowns are disabled. Actual cuts depend on rates and availability at midnight.

Right-click a Cars header to show Protection or Price cut in other views. No changes to save format or scenario tuning. Verified with 78 targeted tests and 556 headless UI checks.

## Build 210 - Upcoming bills and dated inventory payments

Open Money > Upcoming bills or use Review upcoming bills on the overview. The next seven midnight bills show running costs, car-loan interest, early principal payments, bank installments, daily totals and the running cash balance. The summary flags the first projected shortfall. Right-click column titles to show wages and upkeep separately.

Review cars with principal due opens Cars filtered to loans requiring a payment in the next seven days. Next step shows each amount and date. Principal due and Due date are also optional columns in other stock views.

The forecast assumes current rates, staffing, hours and ads, with all cars held and scheduled bills paid on time. It excludes customer receipts, new purchases, parts orders and repairs. Interest falls after principal posts. Bank installments use the same seven midnights as the other bills, including repeated installments on short calendars. No save or scenario tuning changes.

## Build 211 - Hold or sell selected cars

Select two or more cars in Cars. The right panel compares dealer offers and gross, cash after immediate loan payoff, and projected store cash after seven days of bills. Holding the cars incurs projected interest and scheduled principal payments. Selling pays the outstanding balance now. Only the interest avoided contributes to savings. The estimate assumes current rates, no other sales or purchases and no additional repair spending.

Group dealer sales exclude service vehicles, cars with active shoppers and cars moving or away from the lot. The review flags offers below the loan balance and warns about canceled repairs. Manual sales are independent of automatic sale protections. Confirming rechecks the selected quotes before selling any car. A changed offer, payoff, investment or availability requires a fresh review.

73 targeted tests and 571 headless UI checks passed. No scenario tuning or save format changes.

## Build 212 - Review dealer offers by car

In Your cars, select multiple vehicles and choose Review dealer sale. Sort offers by cash after loan payoff, gross after investment, or next week's interest and principal. Right-click a header to add VIN or invested cost. No gross loss includes break-even offers. Positive cash includes any offer above payoff, even if it loses money. Each shortcut replaces the review selection.

The totals and seven-day forecast follow the selected offers. Back to cars preserves the original stock selection. Canceling the confirmation leaves the review open. The sale command still checks every selected quote before selling any car.

74 targeted tests and 603 headless UI checks passed. No scenario tuning or save format changes.

## Build 213 - Compare repair methods before choosing

In Repairs, click Compare beside an editable part. The choices show the cost and labor hours for that part, plus the parts wait, estimated retail guide value and projected gross for the whole car. The change in gross compares each choice with the current plan. The list starts with the highest estimated gross. It does not predict future warranty claims or additional shop delays.

Opening the comparison leaves the plan and parts inventory untouched. The current method keeps its existing quote. Choosing an alternative reprices the full plan with today's parts prices and available equipment, just like the method dropdown. Approval remains separate. Methods lock once parts have been ordered or work has started.

104 targeted tests, 24 populated shop checks and 603 general headless UI checks passed. Save format and scenario tuning unchanged.

## Build 214 - Repair quality and comeback exposure

Repairs > Compare now shows installed health or a range for each replacement, flags upgrades that cure factory quirks, and distinguishes temporary patches from skipped repairs. The comparison shows current sale terms and the As Is goodwill limit. For a likely claim it shows how much the store would pay per claim or warns when refusing would harm reputation.

The 30-day estimate covers this part in isolation at immediate retail sale. It excludes other faults, overlapping diagnoses, later wear and changes in coverage or prices. A used replacement rolls 48–74 health. Of those 27 possible outcomes, 17 are worn, with an 8% warranty comeback chance, or about 5% before installation. A temporary patch carries a 50% chance even on an As Is sale. Skipped repairs disclose no hidden health. The estimates leave gross and method ordering unchanged.

131 targeted tests, 27 populated shop checks and 603 general headless UI checks passed. Save format and scenario tuning unchanged.

## Build 215 - Approval by projected repair advantage

Under Store policies > Repairs, each price band can pause new repair plans when the estimated extra gross falls below a dollar minimum. The shop compares repairing and selling at guide against the better of selling as-is at guide or taking today's dealer offer. The estimate includes cleaning and projected interest, with no allowance for future claims. At $0 only negative advantages pause. A plan that exactly meets the minimum passes this check.

The existing big-bill check still applies independently. A plan with repairs pauses before parts are reserved or ordered, and the notification shows the shortfall. Approval resumes the job. Switching off the rule keeps the amount for later. No existing plans are reevaluated. Save format 48 defaults the rule to off in new and older careers. No scenario tuning changes.

149 targeted tests, 628 general headless checks and 27 populated shop checks passed.

## Build 216 - Review and budget a repair batch

In Repairs, pick jobs and click Review approvals. Pending plans start selected if you picked them in the queue. With no queue picks, all pending plans start selected. The Cars menu opens the same review for a group of pending plans. Change picks with clicks, Shift, Ctrl or Ctrl+A. The review includes estimates, maximum costs, projected advantage, parts delays and days on the lot.

Batch budget limits this approval. Keep in cash sets the amount to leave available at approval time. Max cost includes cleaning and the highest possible mechanic parts charge after prepaid kit credit. Fit budget replaces the selection with non-losing plans in descending order of advantage, skipping plans that do not fit. You can still pick negative-advantage jobs manually.

Confirmation checks every reviewed quote and both limits before approving anything. The shop pays as the work happens. Other spending can reduce cash in the meantime. The controls reset for each new review and do not affect individual approvals or automatic work. No save or scenario tuning changes.

178 targeted tests, 40 populated shop checks and 628 general headless UI checks passed.

## Build 217 - Keep repair jobs visible and protect specialist returns

Your cars now includes pending plans and parked cars awaiting parts under In the shop. Needs repair OK and Waiting for parts narrow the list. The policy shortcut opens Repairs. Pending plans show estimated cost including cleaning and the projected advantage over selling now. Repair actions wrap in narrow details panels. Cars already awaiting parts open repair progress instead of offering duplicate inspections.

When parts arrive for a parked job, the car rejoins the queue even if the bay or mechanic is missing. Repairs explains the blocker and can resume when it clears. Open approvals stay pending. A car returning from a specialist skips automatic dealer sales and price cuts at that midnight, leaving the daily sale slot for the next eligible car. The car can qualify at subsequent scheduled reviews. No change to scenario tuning or save format.

204 targeted tests, 52 populated repair and stock checks and 628 general headless UI checks passed.

## Build 218 - Explain midnight inventory decisions

Select a used car in Your cars to see why it qualifies for an automatic dealer sale or price cut, or why the rule skips it. Right-click a column header to add Dealer check and Cut check. Hover over a result for details such as the next scheduled review date, a payoff shortfall, a gross floor, or a daily limit reached by older cars.

Disabled rules are marked off and show what would qualify if enabled. An enabled dealer sale takes priority over a price cut. The review uses current prices plus projected loan interest and principal. Changes in prices, shoppers or availability before midnight can change the outcome.

206 targeted tests, 55 populated shop checks and 629 general headless UI checks passed. No scenario tuning or save changes.

## Build 219 - Auction cash and loan reserves

Use Keep cash and Keep loan room to protect funds when bidding on a batch. Both start at zero. The preview shows upper bounds on wins and spending using public opening prices, bid caps, fees, parking and available funds. The game rechecks affordability after each win, lowering bids to stay within available credit and buyer fee bands or skipping lots that are out of reach. Separate inspections and individual bids remain under manual control.

An empty auction search now clears batch picks and hides the previous lot's actions. The keyboard shortcut for live bidding also checks that the lot is still visible. The UI audit now opens collapsed sections and checks empty auction results and recovery.

855 simulation tests passed, excluding PerformanceSoakTests and ScenarioEconomyBalanceReport. 653 general headless UI checks passed. No scenario tuning or save format changes.

## Build 220 - Review auction picks by skip reason

Open Review picks in the auction batch panel to keep just the eligible cars or pick a group by the first buying rule or bid limit it fails. The table stays in the same order and scrolls to the first car in the group. You can adjust limits or inspect a group, then choose Restore original picks to return to the cars that are still visible and open. Making a fresh selection ends the review.

Reviewing a group costs nothing. Eligibility is checked before any wins. Earlier purchases can still reduce the budget, available loan, cash for fees or remaining parking.

669 general and 55 populated shop headless UI checks passed. No simulation or save changes.

## Build 221 - Repair queue actions

Use Queue actions in Repairs to pick all jobs, waiting cars, mechanic reservations or a group from the delay summary. The first matching car opens in the details panel. Picks carry through to mechanic assignment, line changes and approval review. Right-click a table header to show the Mechanic column and see who is working on a car or has it reserved.

With picks, queue removal only offers to cancel the selected unstarted jobs. Clear picks to see the option to clear the whole waiting line. Both actions ask for confirmation and recheck each job before removing it. Cars already in progress stay in the shop.

72 populated shop checks, 669 general headless UI checks and 58 targeted simulation tests passed. The shop demo audit now includes two unstarted jobs alongside pending approvals. No simulation tuning or save changes.

## Build 222 - Compare and balance mechanic workloads

Select repair jobs and open Assign mechanic. Each mechanic shows their current assigned labor and the estimate if they take all your picks. Existing reservations count once. The estimate includes running jobs, saved partial work and reserved plans awaiting approval or parts. Undiagnosed cars count through inspection only. These are labor hours, so waits for parts, bays, shifts and breaks can extend delivery times.

With multiple jobs and mechanics, Balance selected jobs offers a one-time split. The shop considers longer jobs first and picks the mechanic with the lowest resulting workload for each job, using their speed and specialties. Review the proposed hours and job counts before confirming. The shop rejects a changed split, leaves active work and other reservations alone, and preserves line order. Any mechanic releases reservations on selected jobs.

80 populated shop checks, 669 general UI checks and 34 targeted simulation tests passed. No scenario tuning or save format changes.

## Build 223 - Midnight inventory review

Open Midnight review in Your cars to compare automatic dealer sales and price cuts across the current search and filter results. Select a row for the decision behind each rule. Disabled rules show what would qualify. Only enabled actions contribute to projected cash after payoff and price reductions. Actual outcomes depend on prices and availability at midnight.

Use Dealer reasons or Price cut reasons to pick a group, then Use picks in Cars to work with those cars. Back to cars preserves the previous selection. Automation history opens completed sales and cuts in the World Wiki. The review changes no policies or prices.

The midnight table, manual dealer offer review and repair approval review now fit the window to visible columns when opened, within the available screen width and respecting manual window sizes.

681 general UI checks, 83 populated shop checks and 38 targeted simulation tests passed. The headless audit frame limit is now 6000 to accommodate the expanded checks. No scenario tuning or save changes.

## Build 224 - Keep used cars available for shoppers

In Store policies → Selling → Automatic dealer sales, set Keep on display for shoppers. For example, with 12 available used cars and a minimum of 10, automatic dealer sales can take at most two, even if the daily limit is higher. Zero disables the minimum. The preview shows how many used cars would remain, and Midnight review explains which cars the minimum protects.

Protected and recently acquired used cars count if shoppers can buy them. New cars, service vehicles, cars off sale, shop work and active deals do not count. The minimum only constrains automatic dealer sales. A retained car may still get a scheduled price cut, and manual sales remain available.

Save format 49 preserves existing policies when loading older saves and defaults the new minimum to zero. No scenario settings changed.

100 targeted simulation tests, 686 general headless UI checks and 83 populated shop checks passed.

## Build 225 - Staff discount limits and compact car details

Store policies → Selling now lets you set the maximum staff discount from 0% to 50%. Zero keeps asking prices firm. Reset restores the game's default, currently 8%. This limit applies to staff negotiations before trade allowances. Owner offers and store financing are separate.

Staff minimum in car details and the optional inventory column show the lowest price staff will accept. Hover for the maximum dollar discount and gross at that price. Staff keep at least $100 gross, or the higher markdown minimum from its starting age while enabled, even for cars excluded from scheduled cuts. A lower posted price still stands without further discounts. Staff now round the discount down to whole dollars to stay within the cap.

Car details wrap long names, history, cost information and action rows when you narrow the right pane. The UI audit now checks expanded details across the seeded inventory and sends keyboard and mouse arrow inputs with and without Shift.

Save format 50. Existing saves use the content default until you set a discount. No scenario parameters changed.

720 general UI checks, 84 populated shop checks and 859 simulation regression tests passed. The regression run excludes PerformanceSoakTests and ScenarioEconomyBalanceReport.

## Build 226 - Narrow split panels

Staff traits and needs, auction controls, factory specifications and market information now fit narrower detail panes. Trading history and Money account for the saved widths of visible columns in the second table when limiting divider travel. Very wide layouts can still require scrolling when the window cannot fit both tables.

The audit now checks narrow panels across the game and drags the Staff and Wiki dividers both ways using mouse input. 832 general headless checks and 84 populated repair shop checks passed. No simulation or save changes.

## Build 227 - Staff selection and payroll

Pick employees to see their combined wages per open day. Pick applicants to compare the extra daily cost with the projected payroll if hired. Hiring and interviewing still apply to the individual shown in the details panel.

Shift-click now starts a fresh range when the original row disappears or Ctrl+A has cleared the range anchor. Ctrl+Shift-click keeps previous picks. The headless audit uses mouse and keyboard input to test selection across staff views, numeric pay sorting, resizing a column without sorting, hiding and restoring columns and checking the selected wages.

851 general UI checks and 84 populated shop checks passed. No simulation or save changes.

## Build 228 - Returning to tables and reviewing loan decisions

Back restores the selected group, Shift-click starting row, sort and scroll position in Staff, Repairs, Market, Desk work and visitors, and Money tables. Rows that have left the list stay out of the selection. Store loans remembers the filter and Desk remembers the departure period.

Filtering out a borrower now clears their details and actions. Empty filters explain how to see all loans. Selling a note, writing off a balance and ordering early repossession ask for confirmation with the borrower, car and balance. Selling also shows the cash offer and write-off. A changed balance, missed payment count, status or offer invalidates the confirmation.

No simulation, balance or save changes.

## Build 229 - Remove redundant Midnight review screen

Removed the separate `Midnight review` sub-screen and button from `Your cars`. Overnight dealer-sale and price-cut previews, individual and bulk protections, optional `Dealer check` / `Cut check` columns, and automation history remain available directly in `Your cars`, car details, and `Store policies → Selling`.

865 general UI checks, 81 populated shop checks and 859 simulation regression tests passed (excluding `PerformanceSoakTests` and `ScenarioEconomyBalanceReport`). No simulation, balance or save changes.

## Build 230 - High-contrast checkbox icons

Added custom 18×18 anti-aliased `CheckBox` icons in `UiTheme` for `unchecked`, `checked`, `unchecked_disabled`, and `checked_disabled` states (bright `#A6B4C6` border on `#141921` fill when unchecked; amber `#E8A33D` fill with dark checkmark when checked), plus explicit hover, pressed, and disabled font colors, a `disabled` stylebox, and `h_separation = 8`. This fixes nearly invisible unchecked checkboxes on dark panels across Store policies, Car details, Analytics, and Settings.

867 general UI checks (including two new icon/contrast checks) and 81 populated shop checks passed. UI-only; no simulation, balance, or save changes.

## Build 231 - Porters refill open display spaces from overflow

When Display (`For sale`) spaces are full and sellable cars overflow into `OffSale` or `ServiceQueue` spaces, on-shift porters now automatically drive the oldest overflow cars into Display spaces as soon as one opens up. Porters chain directly between overflow moves and turn around while returning to their post without skipping explicit move orders. Cars that are held off sale, held below arrival standard, awaiting repair, mid-deal, or service vehicles stay put.

Manually moving a non-service, non-repair car into an `OffSale` space now marks it owner-held (`HeldOffSale = true`) so porters do not pull it back onto display. Firing a porter who is walking to a car re-queues that move so another porter finishes it (or it completes immediately if no porters remain). Updated `CarDetails` overflow status text and the porter role description.

863 simulation regression tests (including 4 new `OffSaleTests`), 867 general UI checks, and 81 populated shop checks passed. No save format or balance changes (Save stays v50).

## Build 232 - Dealership Desk overhaul and automation UI cleanup

Overhauled the Dealership Desk (`DeskWindow.cs`, `DeskWindow.Sales.cs`):
- Replaced the four plain header numbers with a health-coded 4-card top strip: **Cash** (7-day bills outlook, credit room tooltip), **Cars on sale** (`on sale / display spaces`, overflow/shop note), **Shoppers on lot** (salespeople on shift + road traffic/hr), and **Sold today** (retail gross or open/closed note).
- Added 3-tier urgency classification (**URGENT** red, **ACTION NEEDED** amber, **REVIEW** yellow) across `Needs attention`, sorting urgent items first, showing a live urgency summary on the wrapping toolbar, and coloring the row text, detail badge, and detail-card border to match.
- Suppressed false `"Not for sale"` alerts for cars sitting in `ServiceQueue` when a porter is employed and a `Display` space is free (porters move them automatically since Build 231).
- Color-coded `Progress` (negotiating/signing, waiting without a salesperson) and `Mood` on `Sales floor`.

Cleaned up overnight automation wording across `StockReviewText.cs`, `CarDetails.cs`, and `InventoryWindow.cs`:
- Renamed optional columns `"Dealer check"` / `"Cut check"` to `"Auto dealer sale"` / `"Auto price cut"`.
- Replaced cryptic `"Off · Qualifies"` / `"Repairs"` / `"Dealer first"` labels with plain English (`"Will sell"`, `"Cut $X"`, `"Off (would sell)"`, `"Off (would cut)"`, `"In repairs"`, `"Selling first"`, `"Daily cap"`, `"Display min"`, `"Auto dealer sale (ON/OFF)"`).
- Collapsed disabled overnight automation on `CarDetails` to a single quiet line (`"Overnight automation: off (configure in Policies → Selling)."`) when both rules and car protections are off.

877 general UI checks (including new Desk KPI card and urgency badge checks) and 81 populated shop checks passed. UI-only; no simulation, balance, or save-format changes (Save stays v50).

## Build 233 - Vertical resizing for tables, split panes, and charts

Added vertical resizing across stacked tables, detail cards, and charts so windows no longer leave fixed 150px tables stranded with empty space underneath:
- Styled visible procedural grabber bars for `VSplitContainer` and `HSplitContainer` in `UiTheme.cs`.
- Updated `Ui.ListAndDetails` so right-hand panes containing tables or `VSplitContainer` controls expand vertically with the window.
- Added `Ui.VerticalSplit` (`VSplitContainer` with scrollable bottom card and tooltip) and wired it into **Dealership Desk → Trading history** (transactions vs. details), **Money → Store loans** (loans vs. details with wrapping action rows), and **Money → Comebacks** (incidents vs. details).
- Added `Ui.VerticalResizeGrip` (drag vertically to resize height, double-click to reset) and wired it into **Money → Upcoming bills** and every table and primary line chart across all 5 tabs of **Analytics & Reports** (Overview & Trends, Financial Sheet, Sales & Funnel, Credit/Loans & Staff, and City & Demographics).

885 general UI checks (including Desk `VSplitContainer` resizing and Analytics `VerticalResizeGrip` drag-shorter, drag-taller, and double-click reset) and 81 populated shop checks passed. UI-only; no simulation, balance, or save-format changes (Save stays v50).

## Build 234 - Fix initial active tab highlight in Store policies

Fixed `PoliciesWindow` setting `ButtonPressed = true` on the initial `Selling` tab before `UiTheme.Tab(...)` enabled `ToggleMode`, which caused Godot to ignore the initial highlight. Now calls `tab.SetPressedNoSignal(true)` after `UiTheme.Tab(...)` so `Selling` shows its active amber underline immediately on open.

886 general UI checks (including a new initial `Selling` tab highlight check) and 81 populated shop checks passed. UI-only; no simulation, balance, or save-format changes (Save stays v50).

## Build 235 - Smooth morning rollover, staff facility warnings, and porter battery warmups

Fixed three rough spots found in the Build 234 headless playtest:
- **Smooth morning rollover:** Added `yieldAtMidnight` to `Simulation.AdvanceClosedTime` and capped `GameSession` closed-hours fast-forward to `Math.Min(MaxTicksPerFrame, 80)` ticks per frame yielding right after midnight. Re-running full-day `crossroads_mid` dropped `PerfHitches` from `1` (`42.0ms` peak) to `0` (`29.3ms` peak, `avgFps=144.6`, `0` dropped frames).
- **Staff facility hiring warnings:** `StaffWindow.HiringWarning` now warns before hiring when the lot has no restroom or no break room (with a table and coffee machine), combined cleanly with the existing mechanic/porter lot-size warnings. Updated the porter job summary in `StaffWindow.cs`.
- **Proactive porter battery warmups:** Idle porters now walk out to parked cars unstarted for `10+` days (`PorterWork.LotStartDays = 10`) that have no active shopper, resetting `DaysSinceStarted = 0` so weak batteries don't die in front of shoppers.

865 simulation regression tests (including 2 new tests in `OvernightSkipTests` and `StaffTests`), 886 general UI checks, and 81 populated shop checks passed. No save-format or economy-parameter changes (Save stays v50).

## Build 236 - Unlockable specialist auction houses (Scrap yard, Repo, Salvage)

Implemented Pillar 1, part 1 (Phase 4b): expanded the single weekly auction into four distinct houses (`AuctionHouseKind`: `Local`, `ScrapYard`, `Repo`, `Salvage`) with achievement-based unlocks, distinct vehicle/condition/title/rival/fee/arbitration profiles, Save v51 persistence, Auction UI house picker and locked-house progress view, and intro cards.

- **House profiles (`AuctionHouses.cs`):**
  - **Local dealer auction:** unchanged mixed trade-ins, graded, optional $60 inspection, 3-day arbitration, standard fees, local rival dealers.
  - **Scrap yard (`Unlocks.ScrapYardAuction`):** unlocked by building a Repair Shop and hiring a mechanic — or handling 1 customer comeback. Older, rough (condition <= 45), high-wear/non-running lots, ungraded (`As-is`), no inspections, no arbitration, 50% buyer fees, scrap-yard rivals.
  - **Repo auction (`Unlocks.RepoAuction`):** unlocked by 10 retail sales and 55% reputation. Bank repossessions with neglect wear and dead batteries, graded, optional inspection, 3-day arbitration, 85% buyer fees, lender remarketing rivals.
  - **Salvage auction (`Unlocks.SalvageAuction`):** unlocked by Repair Shop + mechanic + 15 retail sales. Collision, flood, and theft recovery write-offs with `"Salvage"` title brand (`-22%` retail guide factor in `MarketGuide`), graded, 125% inspection cost, no arbitration, 115% buyer fees, rebuilder rivals.
- **Rules & Save v51:** `AuctionLot.House` persists in `AuctionLotSave` (`SaveData.CurrentVersion = 51`); v50 saves load existing lots as `Local`. `Unlocks.CheckDaily` stays RNG-free; `DailySystem` tops up newly unlocked specialist houses immediately after midnight checks. `AuctionBuyingRule` blocks ungraded lots when `MinGrade > 0` and uninspectable lots when `RequireInspection` is enabled. `PlaceBidCommand`, `PlaceBidsCommand`, `StartAuctionCommand`, and `InspectLotCommand` enforce house unlocks, per-house buyer fees, inspection pricing, and arbitration rights.
- **UI & tests:** Added wrapping house tabs, rules banner, and locked-house progress checklist to `AuctionWindow` (`GameSession.ShowAuctionHouse` + `IntroCards`). Added `Salvage` negative title highlight in `CarDetails`. Added `AuctionHouseTests` (6 tests), updated `GrowthTests` and `ArchitectureTests`, and added house-tab checks in `tools/ui_audit.gd`.

Clean build (`0` warnings, `0` errors), **871/871** non-soak sim tests passing (including 6 new tests in `AuctionHouseTests`), **878** general UI checks (`0` failures), and **81** populated shop checks (`0` failures). Save format bumped v50 → v51.

## Build 237 - Walk-in private sellers (appraise, haggle, buy outright)

Implemented Pillar 1, part 2 — completing distinct single-lot car sourcing alongside Build 236's unlockable specialist auction houses:

- **Domain & system (`PersonKind.PrivateSeller`, `PrivateSellerMind`, `PrivatePurchaseOffer`, `PrivateSellerSystem`):** Locals walk onto the lot during open hours (`<= 2` at once, separate from `CustomersOnLot` and buyer arrivals) looking to sell their car outright for cash. Three archetypes: `FairLocal` (50%), `NeedsCash` (25%), and `DumpingProblem` (25%, with hidden mechanical issues/defects). 60% carry a competing rival dealer offer. Cleanly depart and remove open offers at closing time or when patience runs out.
- **Appraisal & purchase (`Simulation.PrivateSellers.cs`, `PrivateSellerCommands.cs`):** `BestAppraiser()` picks the best on-shift mechanic (`DiagnosticsSkill`), else salesperson (`NegotiationSkill`), else `"Owner walk-around"`. `AppraisePrivateOfferCommand` inspects the car once, revealing hidden defects/symptoms. `OfferPrivatePurchaseCommand` handles multi-round haggling (lowering asking price toward hidden `MinAccept`, walking away on extreme lowballs/max rounds), enforces cash and parking checks (except `TradeInPlan.Wholesale`), records `PeopleRegistry` and `CarTitleEntry` (`"Sold privately"`), pays cash with zero floorplan debt or buyer fee, and executes `Keep`, `KeepAndRecon`, or `Wholesale`.
- **UI integration:** New `PrivateOfferWindow` (seller bio & Wiki link, competing rival banner, mood bar, `Keep` / `Keep & fix up` / `Sell to a dealer` toggles, quick-offer chips, car details, owner log, `Appraise car` button). Wired into `GameSession`, `WindowManager`, `Hud` (toasts + actions), `DealsTray`, `PeopleLayer` (teal `$` marker, click/right-click/hover card), `DeskWindow` (`Deals` filter), and `DeskWindow.Sales` (`Sales floor` tab).
- **Tests:** Added `PrivateSellerTests` (6 tests covering spawn/closing cleanup, `BestAppraiser` hierarchy, problem-car appraisal, haggling & outright cash purchase with title/owner history, `KeepAndRecon`/`Wholesale` plans, and decline/lowball/cash blocks).

Clean build (`0` warnings, `0` errors), **877/877** non-soak sim tests passing, **918** general UI checks (`0` failures), and **81** populated shop checks (`0` failures). Live-only entities; Save stays **v51**.

## Build 238 - Fix bottom dock tabs closing open windows

Fixed clicking an underlined bottom dock button failing to close an open window when multiple windows are open:
- `WindowManager.Toggle`: closed a window only when it was `_stack.LastOrDefault()`, so clicking the dock tab for any non-frontmost open window called `Show(window)` instead of closing it. Now closes any visible, unrolled window (rolled-up windows still unroll to front).
- `WindowManager._Input`: prevented clicks on the bottom dock or controls outside `WindowManager` from reordering background windows right before `Toggle` runs.
- `Hud.ScreenTab`: synced `tab.SetPressedNoSignal(_windows.IsOpen(window))` *after* `_session?.RequestWindow(window)` instead of before, removing the extra yellow-underline flash on close.

Added multi-window dock-tab close assertions to `tools/ui_audit.gd`. Clean build (`0` warnings, `0` errors), **923** general UI checks (`0` failures), and **81** populated shop checks (`0` failures). UI-only; Save stays **v51**.

## Build 239 - Staff window sub-tabs instead of dropdown

Replaced the `Your employees` / `People you can hire` `OptionButton` dropdown in `StaffWindow` with `Store policies`–style `UiTheme.Tab` sub-tabs (`Your employees` and `People you can hire`) in a `ButtonGroup` directly below the payroll summary line, calling `SetPressedNoSignal` after `UiTheme.Tab` so the active tab always highlights immediately. Updated `tools/ui_audit.gd` to click the new sub-tabs and assert initial highlight and `Back to Staff` tab restoration.

Clean build (`0` warnings, `0` errors), **924** general UI checks (`0` failures), and **81** populated shop checks (`0` failures). UI-only; Save stays **v51**.

## Build 240 - Playtest release polish (repair choice UI, live repair policies, autosave, safe exit)

Bundled final polish items ahead of sharing an initial playtest build with friends:
- **Live repair policy updates (Save v52):** Added `ReconPlanItem.ManuallyEdited` (persisted in `ReconPlanItemSave`; v51 saves default to `false`). Changing a price-band preset via `SetReconPolicyCommand` now updates all untouched (`!Completed && !ManuallyEdited`) items on editable repair plans in that band and recalculates `EstimatedTotalCost` live, while skipping manually overridden parts (`SetReconPartTierCommand`) and locked/started plans.
- **Redesigned repair choice cards (`ReconWindow.cs`):** Replaced the cramped unaligned repair list (full-width `Compare` buttons under wrapped names, floating costs, stretched `OptionButton`s) with compact bordered cards: part name + colored `Bad`/`Worn`/`Fixed` badge + optional `Custom` tag + compact ghost `Compare` button on the left, right-aligned cost in the middle, and vertically centered compact `Method` dropdown (`126×28`) on the right. Added subtle dividers between expanded comparison rows.
- **Autosave & safe exit (`SaveFiles.cs`, `GameRoot.cs`, `FinancesWindow.cs`):** Reserved `autosave` slot written automatically at the start of each month (skipped while a car is on the auction block or headless). Unified `ConfirmLeave` dialog for `Main menu`, `Load game`, and `Quit to desktop` (pausing while open, restoring on cancel, skipping when bankrupt). Added `Load game` and `Open logs folder` buttons to `GameMenuWindow`.
- **Front end, controls, glossary & audio (`FrontEnd.cs`, `ControlsWindow.cs`, `Glossary.cs`, `SoundBoard.cs`):** Added `Playtest Build 240 · Save v52` and first-time playtester tips to the title screen; documented walk-in private sellers (`$`), dock-tab closing, and vertical resize grips in Controls (`F1`); added Glossary entries for `Salvage title`, `Scrap yard`, `Repo auction`, `Salvage auction`, and `Walk-in seller`; added a `doorbell` chime for walk-in private sellers and `"good"` chime for private purchases, unlocks, completed goals, and arbitration refunds.
- **Tests:** Added `ReconPolicyLiveUpdateTests` (3 tests covering live policy updates skipping manual overrides, locked plans unaffected, and Save v52 round-trip + v51 compatibility).

Clean build (`0` warnings, `0` errors), **880/880** non-soak sim tests passing, **924** general UI checks (`0` failures), **81** populated shop checks (`0` failures), and headless `used_lot_1985` playtest clean (`Errors=0`, `ClippedWindows=0`, `PerfHitches=0`, `avgFps=143.6`, `maxFrameSimMs=18.6ms`). Save format bumped v51 → v52.

## Build 241 - Save file management system (list, load, rename, delete)

Added full save management across both the in-game **Save game** window and **Main Menu → Load Game**:
- **Core operations (`SaveFiles.cs`):** Added `SaveSummary` record, `IsReservedSlot`, `DisplayName`, `KindLabel`, `ReadSummary` (never throws on corrupt/future-version saves so damaged files remain visible and deletable), `ListSummaries`, safe `Delete`, and validated `Rename` (blocks reserved `quicksave`/`autosave` and case-insensitive duplicates).
- **In-game save manager (`SaveWindow.cs`, `FinancesWindow.cs`):** Replaced the dropdown with a metadata table (`Save`, `Dealership`, `Date`, `Cash`, `Saved`), detail card (scenario, flags, date, cash, credit, cars, file size, UTC timestamp), context menu, double-click load, and action bar (`Load`, `Rename`, `Delete`, `Open saves folder`) with confirmation dialogs. `GameMenuWindow`'s `Load game` now opens this manager directly in-game.
- **Main Menu Load Game (`FrontEnd.cs`):** Upgraded `Load Game` to the same table, detail card, and `Load selected game` / `Rename` / `Delete` / `Open saves folder` bar; refreshes `Continue` button automatically when the latest save is renamed or deleted. Removed duplicated save-parsing code by reusing `SaveFiles.ListSummaries`.
- **Audit check:** Added multi-save creation, listing, confirmed deletion, and selective removal assertions in `tools/ui_audit.gd`.

Clean build (`0` warnings, `0` errors), **929** general UI checks (`0` failures), and **81** populated shop checks (`0` failures). UI/file-management only; Save format stays **v52**.

## Build 242 - Save & exit options, enforced build version, icon & splash, and exe packaging prep

Prepared the project for compiling and sharing a Windows playtest `.exe` with friends:
- **Enforced single-source Build version (`GameVersion.cs`, `FrontEnd.cs`, `GameLogWriter.cs`, `project.godot`, `ArchitectureTests.cs`):** Added `GameVersion.Build` (`242`), `Label`, `FullLabel`, and `ProjectVersion` (`"0.242"`), replacing the stale hardcoded `"Playtest Build 240"` on the title screen and stamping the version into every `game-*.log` header. Added `ArchitectureTests.Game_version_matches_builds_doc_and_project_settings` so future Builds fail tests if `GameVersion.Build` or `game/project.godot` drifts from `docs/builds.md`.
- **Save & exit without forcing save (`GameRoot.cs`):** Updated `ConfirmLeave` for `Main menu`, `Load game`, and `Quit to desktop` to offer **Save & quit / main menu / load** (writes to `autosave`), **Quit / Main menu / Load without saving**, and **Cancel** (restoring game speed). Guards against duplicate dialogs and falls back to leave-without-saving when a live auction blocks saving.
- **Placeholder icon & dark boot splash (`tools/generate_branding.py`, `game/assets/`, `game/project.godot`):** Generated `icon.png`, multi-resolution `icon.ico` (16–256px), and 1280×720 `splash.png` matching the `#10171F` / `#E5A93B` palette, replacing the default Godot icon and grey boot splash.
- **Windows `.exe` packaging pipeline (`game/export_presets.cfg`, `tools/package.ps1`, `tools/README-PLAYTEST.txt`):** Added Windows Desktop x86_64 export preset with `include_filter="*.json"` (ensuring all `res://data/*.json` files pack into `.pck`), a playtester README template, and `tools/package.ps1` (`-CheckOnly`, `-InstallTemplates` with SHA-512 verification against `.tools/SHA512-SUMS.txt`, release export, headless `.exe` smoke test, and zip bundling).
- **UI audit:** Verified `FrontEnd` displays `"Playtest Build 242"` and `Game → Main menu` shows `Save & main menu`, `Main menu without saving`, and `Cancel`.

Save format stays **v52**.

## Build 243 - Fix first-week tutorial goals & live action button

Fixed two confusing bugs on the New Game first-week goals banner:
- **Starts at Goal 1 of 6 (`Goals.cs`, `PlayableScenarios.cs`, `Simulation.Inventory.cs`, `Simulation.PrivateSellers.cs`):** Reordered `Goals.All` so `SellForProfit` comes first and `BuyThree` (kept under the same ID for Save v52 compatibility) comes second. Removed the starter-lot pre-completion of `BuyThree` and stopped `Goals.Check` from auto-completing it from the 3 pre-stocked starter cars; it now completes once the player actually acquires a car from auction, factory, or a walk-in private seller.
- **Live action button instead of dead "Start time" (`GoalsPanel.cs`):** `Goals.SellForProfit` now reacts to game state — showing **Resume time** when paused, **Open deal** when a shopper is waiting to negotiate, and **Sales floor** when time is already running. Renamed `BuyThree` title to **"Buy a car to restock"** with updated copy.
- **Tests:** Updated `StartingStockTests` and `GoalsTests` to assert a fresh starter career begins with 0 goals done (even after ticking a minute) and completes `BuyThree` once on a real purchase. Updated `tools/ui_audit.gd` to check the live `FrontEnd` build/save version format.

Save format stays **v52**.

## Build 244 - Guided 8-step tutorial overhaul, New Game toggle & in-game Skip

Rebuilt the first-week walkthrough so new players are guided step by step and experienced players can skip it completely:
- **8-step walkthrough (`Goals.cs`, `GoalsPanel.cs`, `Hud.cs`):** Added `CheckStock` (**"Review your cars & prices"** — completes on changing a sticker price, bulk-pricing, or clicking **Looks good →**) and `AddParking` (**"Add 2 more parking spaces"** — completes at 6 stalls on the lot, wired to Build → Lot). Ordered all 8 steps sequentially: Review stock & prices → Make your first profitable sale (live **Resume time** / **Open deal** / **Sales floor** + **2x speed**) → Add 2 parking spaces → Buy a car at the Auction → Hire a salesperson → Build a break room → Fix up a car → Reach $2,000 sales profit.
- **New Game tutorial toggle (`GameLaunch.cs`, `FrontEnd.cs`, `GameRoot.cs`):** Added an **"Enable guided tutorial (recommended for first-time players)"** checkbox on **New Game** (checked by default) that calls `Simulation.SkipTutorial()` on launch when unchecked.
- **In-game Skip without cheating unlocks (`Simulation.Unlocks.cs`, `GameCommands.cs`, `GoalsPanel.cs`):** Added a **Skip** button with confirmation dialog that sends `SkipTutorialCommand`, marking all tutorial steps done while leaving career unlocks (`ScrapYard`, `Repo`, `Salvage`, etc.) locked until earned. Added `CompleteTutorialStepCommand` for explicitly confirmable walkthrough steps only.
- **Backward-compatible save loading (`SaveMapper.Gameplay.cs`):** Pre-Build-244 saves whose `CompletedGoals` contain `Goals.LegacyAll` (the original 6 goals) automatically mark all 8 steps done so established/completed saves never resurrect the tutorial.
- **Tests & audit:** Added unit tests for `CheckStock`, `AddParking`, `SkipTutorialCommand` milestone safety, and legacy save migration; verified the **New Game** tutorial checkbox defaults to enabled in `tools/ui_audit.gd`.

Save format stays **v52**.

## Build 245 — Interview and hire selected applicants

- Staff buttons and menus use the selected applicants. Interviews skip anyone already interviewed. Group hiring asks for confirmation with the payroll change.

Save format stays **v52**.

## Build 246 — Match overview charts to their numbers

- Blue history lines show the metric on each card. Month profit accumulates this month, shopper conversion tracks the selected period, and average retail profit includes only retail sales. Hover over a line for its time range.

Save format stays **v52**.

## Build 247 — Resize the borrower list in Money

- Drag below the Store loans table to change its height even when the page has to scroll. Double-click the grip to restore the original height.

Save format stays **v52**.

## Build 248 — Sales staff handle walk-in sellers and menus respect group selections

- Salespeople appraise and negotiate with walk-in sellers by default. Take over from the seller tray, return an offer to staff, or disable automatic purchases in Store policies → Buying. Staff cap offers at dealer value, check parking and arrival standards and leave seven days of bills covered.
- Parts order quantities, auction inspections and repair queue actions respect group selections. Large inspections and group repair cancellations use confirmation dialogs.

Save format **v53** adds the buying switch. Older saves load with it on.
