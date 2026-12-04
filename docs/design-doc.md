# Dealership Tycoon — Prototype Design Doc

Nov 24, 2026 · @Robert

This document records the original prototype scope. See the [player guide](../README.md),
[build history](builds.md), and [full-game roadmap](full-game-plan.md) for the current game.

## Overview

Dealership Tycoon (working title) is a 2D top-down management sim where you build and run a car dealership, from a gravel used lot to a multi-store dealer group, across real automotive history. It takes the building and company sim of Software Inc., Sims-style staff and customers, and the top-down readability of Prison Architect.

Design pillars:

- **Build it your way.** Tile-by-tile building of the lot, showroom, offices and service bays, with thin walls and room for multiple floors.
- **The lot is the strategy.** Where a car sits, what it costs and how long it has sat there decide whether it sells.
- **People you can watch.** Staff and customers have needs, traits and visible thoughts that explain what is happening.
- **Grounded, not goofy.** Real dealership mechanics (floorplan interest, trade-ins, F&I, service) made readable.

The gap it fills: existing dealer games are either first-person car flipping or thin, poorly reviewed tycoons. None is a top-down builder that spans decades and grows into an empire.

## Prototype goal

The prototype answers one question: is building a lot, then placing, pricing and selling cars on it, fun for 30 minutes with placeholder art?

It succeeds if:

- A new player builds a working lot and makes a first sale within 10 minutes, without help.
- Where a car is parked and how it is priced visibly change how fast it sells.
- Floorplan interest forces a real choice on aging cars: cut the price, move it, or wholesale it.
- Playtesters ask to keep playing after 30 minutes.
- The sim holds 60 fps at 4x speed with 50 or more people and 60 cars on the map.

## Core loop

&#91;embedded content: core loop · 6 steps, with the daily interest drain\]

Profit comes from turning cars fast: every day a car sits on the lot, interest takes a bit of the money it will make.

## Prototype scope

The prototype is one used-car lot in one fixed year. Everything else in the full game waits until that loop proves fun.

| Area | In the prototype | Later |
| --- | --- | --- |
| Start | Used-lot scenario | Franchise scenarios, scenario picker |
| Time | One fixed year, one store | Decades of history, multiple stores |
| Building | One floor: floors, walls, doors, windows, parking stalls, about 15 objects | Second floor, full decor catalog, exterior upgrades |
| Cars | About 12 fictional models, 3 body types, condition and mileage | Full catalog that changes by decade |
| Getting cars | Weekly auction, trade-ins | Private sellers, manufacturer orders |
| Recon | Simple queue: detail and repair | Full service and parts department open to the public |
| Customers | Budget, wanted body type, patience, thought bubbles | Credit tiers, families, special customers |
| Selling | Staff auto-close, optional player haggling | Deep F&I: lenders, credit tiers, add-ons |
| Staff | Salesperson, porter, recon tech; 3 needs, 4 traits | Managers, F&I, service techs, burnout, pay plans |
| Money | Cash, floorplan loan, daily costs, bankruptcy | Loans, taxes, going public |
| Modes | Career (can go bankrupt) plus a sandbox cash toggle | Full career and sandbox setup |
| Events | One: a car stolen off the lot at night | Economy swings, customer drama, industry shifts |
| Ethics | Stretch goal: hide a known defect, risk a comeback | Full shady-dealer system with legal consequences |
| Owner character | Out | Optional direct control for some tasks |
| Rivals | Out | AI rival dealers you can buy out |

## Prototype systems

Eight systems make up the prototype. Each is built to be small now and grow later without a rewrite.

### Building

- 1 tile = 1 meter. Floors are painted per tile; walls sit on tile edges; doors and windows snap into walls.
- Rooms are recognized by what's in them: desk + 2 chairs = sales office, reception desk = showroom, lift + toolbox = recon bay, table + coffee machine = break room, toilet + sink = restroom.
- On the lot you paint parking stalls (3×6 tiles), driveways and an entrance from the road, and place a sign and light poles.
- Everything costs money to build. Demolishing refunds 50%.

### Inventory and merchandising

- Each car has a model, year, mileage, condition (0 to 100), hidden defects, purchase cost and days in stock.
- Each stall has a visibility score from its distance to the road, lighting, and whether it's in the showroom.
- You drag a car to a new stall; a porter walks over and drives it there.
- Every car is bought on the floorplan loan. Interest is charged daily on its cost, and a 10% curtailment payment comes due at 90 days.

### Pricing

- An in-game market guide values each car by model, year, mileage and condition.
- You set the sticker price. Price against guide value drives customer interest and how hard they haggle.
- Bulk tools: price everything at guide plus a set %, and flag cars older than 60 days.

### Getting cars

- **Auction:** a weekly list of cars with a condition grade that hides some defects. You bid against a simple AI price.
- **Trade-ins:** customers offer one during a deal. The appraiser's skill decides how many hidden defects they find. Then you recondition it and sell it, wholesale it for instant cash at a loss, or turn it down.
- **Recon:** a queue in the recon bay. Detailing adds a little condition; repairs fix the defects you found and cost parts money and time.

### Customers

- They arrive from road traffic. The arrival rate rises with the sign, lighting, reputation and price level.
- Each has a budget, a wanted body type, patience and a haggling style.
- The visit: park, browse stalls (high-visibility cars get seen first), shortlist, wait for a salesperson, test drive (off-map and back), negotiate, sign in an office, drive away.
- Thought bubbles explain their choices: "No one's helping me", "Too pricey", "Love that red pickup".

### Selling and negotiation

- By default the salesperson negotiates on their own, using their skill and traits.
- You can take over any deal: an offer and counter screen with the customer's mood, trade value and your profit on the car. A deal lasts 3 to 4 rounds before they walk.

### Staff

- Roles: salesperson, porter, recon tech.
- Hire from a list of candidates, each with a skill level, wage and 1 to 2 traits.
- Three needs: energy, hunger and bladder. They're met in the break room and restroom. Low needs mean slower work, worse sales and eventually a resignation.
- Four traits: Closer (more sales), Honest (better reviews), Lazy (slower), People Person (customers wait longer).
- You set the store's open hours.

### Money and failure

- Starting cash plus a floorplan credit line.
- Daily costs: wages, utilities and floorplan interest. A monthly profit and loss screen shows where the money went.
- Career: 30 days with negative cash means bankruptcy. Sandbox: a toggle for unlimited cash.

## Controls and UI

The player manages from above, in two modes: Play and Build.

- **Camera:** pan with WASD, the screen edge or a drag. Three fixed zoom levels. Floor up/down buttons exist from day one, even with only one floor.
- **Time:** pause, 1x, 2x and 4x. Open hours run on an in-game clock.
- **Build mode:** pick from a catalog, place with a footprint preview, rotate in 90° steps, drag to paint floors, walls and stalls.
- **Key screens:** a car card (side-view image, stats, price, days in stock), a sortable inventory list, the staff list and hiring, the auction, the deal screen, and monthly finances.
- **Alerts:** car sold, car at 60 days, staff member quit, car stolen.
- **Owner character:** out of the prototype, but input goes through a command layer that a controllable owner can use later.

## Technical architecture

The simulation never knows how it is drawn. That one rule keeps an isometric view possible later without a rewrite.

- **Engine:** Godot 4. The language (GDScript or C#) is an open question.
- **Sim layer:** plain data and logic on a fixed tick, with no references to scenes or sprites. The renderer only reads sim state.
- **World:** a grid per floor. Tiles hold floor types, walls sit on tile edges, and objects have a footprint and a rotation (0, 90, 180, 270) set in data. Cars use free rotation in world units.
- **Pathfinding:** A\* on the tile grid for people. Cars follow a lane graph built from driveways and stalls. Stairs and elevators are links between floor grids, stubbed from the start.
- **Clicking:** screen point → world tile → object. Never "which sprite was clicked."
- **Content in data files:** cars, objects, traits, roles and prices live in data files. New decades and mods become data, not code.
- **Save/load:** saves the sim state only.

## Art and audio

In the prototype, art only has to be readable. Final art comes once the loop proves fun.

- **Placeholder look:** flat colors and simple top-down sprites. People are colored circles with a role icon.
- **Cars:** low-poly models in Blender. A script renders one top-down sprite and one side-view card image per model. Paint color comes from an in-game tint on a color mask.
- **Isometric later:** the same Blender models are re-rendered from an isometric camera. The pipeline is set up for that from the start.
- **Audio:** placeholder road traffic, UI clicks and a cash-register sound on each sale.

## Milestones

Build in this order. Each step ends with something you can play, so the loop can be tested early.

1. **Grid and Build mode:** place floors, walls, doors and objects; room detection; save and load.
2. **Lot and cars:** paint stalls and driveways, spawn cars, porters move cars, the car card.
3. **Customers:** arrive, browse, show thoughts, buy at sticker price (no staff yet).
4. **Economy:** market guide, pricing, floorplan interest, daily costs, monthly finances, bankruptcy.
5. **Staff:** hiring, needs, traits, salespeople negotiating on their own.
6. **Getting cars:** auction screen, trade-ins with appraisal, recon queue.
7. **Playtest build:** player negotiation, the theft event, the sandbox toggle, tuning, and 5 or more outside playtesters.

## Full game vision

These decisions are locked for the full game. The prototype's architecture must not block any of them.
The detailed plan for them (market, auctions, vehicles, parts, trade-ins, franchises, the region map, several
stores, rivals and a phased roadmap) is in [full-game-plan.md](full-game-plan.md).

| Area | Decision |
| --- | --- |
| Starting scenario | Player chooses: small used lot or brand franchise |
| Time | Real automotive history, decade by decade |
| Cars | Fictional brands inspired by real ones |
| Selling | Staff sell; player can step in and negotiate |
| Modes | Career with bankruptcy, plus sandbox |
| Growth | Multiple stores, each on its own map |
| Rivals | AI rival dealerships you can compete with and buy out |
| Service | Full service, parts and recon department |
| Getting cars | Trade-ins, auctions, private sellers, manufacturer orders |
| Ethics | Shady practices possible, with reputation and legal consequences |
| Finance | Deep F&I: lenders, credit tiers, add-ons |
| Tone | Grounded and realistic |
| Staff | Sims-style needs, traits and burnout |
| Events | Economy swings, customer drama, industry shifts, thefts; no natural disasters |
| Player | Top-down tycoon, with an optional owner character you control for some tasks |
| View | 2D top-down, with an isometric view possible later |
| Floors | Multiple floors: upstairs offices, mezzanine showrooms, parking decks |

## Open questions

- [ ] Which year is the prototype set in? (Proposed: 1985.)
- [ ] Working title?
- [ ] Solo project or a team? GDScript or C#?
- [ ] How long is one in-game day at 1x speed?
- [ ] Is player negotiation in the first playtest, or a stretch goal?
- [ ] Target platform: PC on Steam only, or consoles later?
