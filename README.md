# Dealership Tycoon

A 2D top-down management sim: build and run a car dealership, starting from a gravel used lot in 1985.
Working title. This is the playable prototype described in [docs/design-doc.md](docs/design-doc.md);
[docs/builds.md](docs/builds.md) lists what each Build added.

## Setup

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) 8 or newer.
2. Download **Godot 4.7.2 .NET** (`Godot_v4.7.2-stable_mono_win64.zip`) from the
   [official releases](https://github.com/godotengine/godot/releases/tag/4.7.2-stable) and unzip it into
   `.tools/` in this folder (it's git-ignored). Or set the `GODOT` environment variable to your Godot .NET exe.

## Everyday commands

Double-click **`Play Dealership Tycoon.bat`** to build and play. From a command prompt it also takes the
developer flags below, e.g. `"Play Dealership Tycoon.bat" --demo --fast`.

```powershell
./tools/dev.ps1 run      # build and play
./tools/dev.ps1 editor   # open in the Godot editor
./tools/dev.ps1 test     # sim unit tests (no Godot needed)
./tools/dev.ps1 check    # build + tests + a 10-second headless run of the demo store
./tools/dev.ps1 shot     # render 2 seconds of gameplay to PNG frames in build/frames
```

Developer launch flags go after `--`, for example
`.tools/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64.exe --path game -- --demo --fast`:
`--demo` (ready-made store with stock and staff), `--fast` (start at 4x), `--debug` (F3 overlay on),
`--build` / `--build=N` (start in Build mode, optionally on tab N), `--empty-lot` (no starter trailer), `--no-edge-pan`, `--window=inventory|auction|recon|staff|finances|market|catalog|factory`, `--select-car`, `--take-first-deal`, `--live-auction`.

## How to play

You start on a Monday morning in March 1985 with $40,000, a $60,000 floorplan line and an empty gravel lot.
A checklist on the left walks you through the first sale.

1. **Build (Tab).** You start with an office trailer, three spaces for sale and one off sale. Add parking spaces on the gravel (Lot tab; drag for a row); spaces
   near the road, under a light pole or inside a showroom are seen first. Drag a box on the Rooms tab for a whole
   room (floor, walls, door), or over an existing room to make it bigger, then furnish it; rooms are named by what's in them:
   reception desk = showroom, desk + 2 chairs = sales office, table + coffee machine = break room,
   toilet + sink = restroom, lift + toolbox = recon bay.
2. **Buy (U).** A new list comes out every four days, a quarter more cars than your parking spaces (12 at least).
   You need a free space to bid. Pick one and **bid live**: the price climbs, two to four rival
   dealers bid against you, and each shows how close they are to their limit (eager, thinking, hesitating, out).
   Space or Enter bids, J jumps three steps at once (nervous dealers may fold), X drops out. Hesitant dealers can miss
   the hammer. **Inspect** first ($60) to find problems nobody announced: the other dealers don't know them, so you
   won't overpay for a lemon. Or leave an absentee max bid. A live sale pauses the dealership clock.
   Cars are bought on the floorplan. Every day a car sits, interest eats into its profit. From a won lot,
   choose **Open bought car** to go straight to Cars.
3. **Price.** Click a car for its card, or use the inventory (I) to price everything at guide plus a markup.
   Cheaper sells faster; the margin is yours to choose.
4. **Sell.** Customers walk in while you're open (Mon–Sat, 9–7), browse, and think out loud. Alone, you sell at
   sticker and lose impatient buyers. Hire a salesperson (H) for test drives and haggling. Take over any deal
   from "Deals on the table" to negotiate yourself.
5. **Run it.** Porters move cars, recon techs fix and detail them, everyone needs a restroom and a break room
   (the trailer has a washroom; build a break room early: staff warn you each night before they quit).
   Watch Finances (F). Old cars: cut the price, move them to a better stall, or wholesale them.
   Unlit lots get cars stolen at night. 30 days of negative cash ends a career game (Sandbox in Finances).

Use **Actions** or right-click a car, list row, or placed object for relevant shortcuts. In Cars and Auction,
Shift- or Ctrl-click to pick a group. To move several cars, choose **Move**, hover over an empty space to see the
destinations, then click. For a mixed parts order, set quantities for different part types in **Market → Parts and
stock** and buy the whole order. The title-bar **Back to…** buttons take you back to the car, auction lot, or Wiki
view that opened the current screen. Double-click a car's picture, or a staff member or active customer in a list, to
center the camera and briefly highlight them. The window you clicked stays open. Double-clicking a car in a list
opens its details instead.

While time is running, the game automatically advances to the next scheduled opening once the store is closed
and customers, staff, and moving vehicles have cleared the lot. Pause or enter Build to stop the clock.
Overnight events, including theft, still happen during the skip.

Under **Settings → Display**, choose a window resolution or enable **Fullscreen** to use your monitor's native
resolution. Use **Game and UI scale** to change how large the interface and map appear. The settings apply immediately
and carry across saves.

Click **Dealership Desk** beside **Live** and **Build**. **Needs attention** shows work you can act on, including
your negotiations, repair approvals, parking, flat batteries, staff issues, and cash warnings. **Sales floor** shows
what shoppers want, who's helping them, and the car they're looking at. Find either person on the map from there.
**Trading history** shows seven days of retail sales, gross profit, and cash movement. Theft, repair, and parking
alerts link to the relevant day, repair plan, or car.

Available salespeople greet shoppers while they browse and walk them to suitable cars. Shoppers still judge each car
against what they want and can afford. Porters take queued moves from where they finish the last one.

In **Cars**, search by year, maker, model, trim or body style. Use the stock filter to narrow the results further.
**All shown** picks only the current results for bulk work. Opening an exact car from another panel clears any
filters that would hide it.

Use **Menu → Save game** for a named checkpoint. Replacing a named save asks for confirmation. **F5** and **F9**
use the separate quicksave slot. On the title screen, **Continue** opens the most recent readable save and
**Load Game** lets you choose an older one.

To hold a car back, open it and choose **Take off sale**. A porter moves it to an **Off sale** space if there is one.
Mark spaces in Build mode under **Lot** (click one, or drag over several). Only cars in **For sale** spaces can be sold.

Out of room? The **Land** tab in Build mode sells strips of ground to the west, north and east of your lot. Click a card
or an outlined strip on the map. New land is grass: pave it before parking on it.

A car waiting for repairs is off sale until the work is done; **Skip repairs** gives up on a plan that is waiting for
your OK or for parts. New arrivals below your standard are held off sale: set it in **Cars** under **New arrivals**
(it starts at fair shape or better).

## Controls

| Action | Input |
| --- | --- |
| Every control, in the game | F1 (or the ? button) |
| Pan | WASD / arrow keys, middle-mouse drag, window edge (can be turned off in the Menu) |
| Zoom (4 levels) | Mouse wheel, `+` / `-` |
| Pause / 1× / 2× / 4× / 8× | Space / 1 / 2 / 3 / 4 |
| Find a car or person on the lot | Double-click the car's picture or the person's list row, or choose **Show on lot** |
| Select a car / move it / close its card | Click it / drag it onto another stall / right-click empty ground |
| Open contextual actions / dismiss the menu | Right-click an item or row / Esc |
| Select many spaces and cars | Drag a box from empty ground (or Shift-drag), then right-click inside it |
| Pick more than one car or auction lot | Shift-click a range, or Ctrl-click individual rows |
| Pick every row shown in Cars or Auction | Ctrl+A |
| Sort a list | Click a column title: up, down, then back to the usual order |
| Type an exact number | Click a number box and type it; its arrows step in larger amounts |
| Leave a search or name box | Click anywhere else, or press Enter in a search box |
| Build mode (pauses the game) / rotate | Tab (or B), or LIVE / BUILD at the bottom left / R |
| Cancel an active placement or Build tool | Right-click. Esc also cancels tools in Build mode |
| Move a parking space or object (Build mode) | Click it with no tool selected, then click where it goes (free) |
| Lay a row of parking spaces | Drag with the Parking Stall tool |
| Demolish (Build mode) | The Demolish tab, or hold Ctrl; click, or drag a box |
| Leave Build mode by picking a speed | Space, 1–4 or a speed button |
| Cars, Auction, Repairs, Staff, Money, Wiki, Market | I, U, K, H, F, C, M |
| Dealership Desk | Bottom dock button or O |
| Search stock while Cars is open | Ctrl+F |
| Menu (save, load, new game, edge pan) | Esc |
| Move / roll up / close a window | Drag its title bar / – or double-click the title / × (Esc closes the front one) |
| Resize a window | Drag its lower-right grip. Scroll the body if the contents no longer fit |
| Close every window | Ctrl+X |
| At the auction: bid / jump / drop out | Space or Enter / J / X |
| Counter-offer in a deal | Type the price, Enter |
| Floor up / down | Q / E (or Page Up / Page Down) |
| Grid on / off (shown only in Build mode) | G |
| Quicksave / quickload | F5 / F9 |
| Debug overlay | F3 |

## Layout

```
game/                 Godot project (presentation only)
  data/               JSON content: cars, defects, objects, floors, rooms, traits, roles, names, balance, scenarios
  scenes/, scripts/   Main scene, camera, renderers, build tools, HUD windows, audio
src/DealershipTycoon.Sim/   The simulation: plain C#, never references Godot
tests/                xUnit tests for the sim and the shipped content (plus a balance report)
docs/                 Design doc, architecture, decisions, build log
tools/dev.ps1         Developer shortcuts
```

Read [docs/architecture.md](docs/architecture.md) before adding systems: the sim/render split, commands,
events, ticks and saves are explained there.
