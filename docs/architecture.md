# Architecture

One rule shapes everything: **the simulation never knows how it is drawn.**

```
game/  (Godot, C#)                      src/DealershipTycoon.Sim  (plain C#, no Godot)
┌──────────────────────────────┐        ┌──────────────────────────────────────────┐
│ GameRoot: drives fixed ticks │──────▶ │ Simulation                               │
│ Views read sim state         │ reads  │   SimState  (everything that is saved)   │
│ Input → ISimCommand          │──────▶ │   CommandQueue  (the only way in)        │
│ Hud shows SimEvents          │◀────── │   Events  (facts out, drained per frame) │
│ WorldProjection (px ↔ m)     │        │   Systems  (run each tick, fixed order)  │
└──────────────────────────────┘        │ ContentDatabase  (game/data/*.json)      │
                                        └──────────────────────────────────────────┘
```

## Layers

| Layer | Where | Knows about |
| --- | --- | --- |
| Sim | `src/DealershipTycoon.Sim` | Only itself and the BCL. A unit test fails if it references Godot. |
| Presentation | `game/scripts` | The sim (read-only), Godot. |
| Content | `game/data/*.json` | Nothing; loaded and validated by the sim. |
| Tests | `tests/DealershipTycoon.Sim.Tests` | The sim and the real content files. |

## Time

- The sim advances in fixed **ticks**. 1 tick = 6 in-game seconds (`SimTime.TicksPerMinute = 10`).
- At 1x, 1 in-game minute = 0.5 real seconds (`balance.json`), so a full day is 12 real minutes.
  Closed hours run 6x faster on top of the chosen speed, so a day feels like about 6 minutes.
- `FixedStepRunner` turns frame time into ticks, caps ticks per frame and drops backlog rather than
  freezing. Speeds are pause, 1×, 2×, 4× and 8×. The overnight skip advances ordinary ticks in bounded
  batches automatically while time is running, the store is closed, and people and moving vehicles have cleared
  the lot. It stops at the next scheduled opening or pauses while the lot is active. Normal tick processing
  handles theft and other events.
- All randomness goes through `SimRandom` (seeded, saved). Same seed + same commands = same game.

## Commands in, events out

- Anything that changes the game is an `ISimCommand` queued on `sim.Commands`. Commands run at frame
  boundaries (so building works while paused) and at the start of each tick. A failed command
  changes nothing and publishes `CommandRejected` with a reason written for the player.
- A future controllable owner character issues the same commands as the mouse.
- The sim publishes `SimEvent`s; `GameRoot` drains them each frame and the HUD turns them into toasts
  and alerts. Views never change state in response to events except by issuing commands.

## Context actions and navigation

- `GameSession` routes context requests to the single HUD `ContextMenu`. Screens provide actions for the item
  under the pointer. Menu actions use the same simulation commands as visible buttons.
- `GameSession.FollowLink` tells `WindowManager` which panel and row a link came from. The source window captures
  the relevant state for the title-bar return link. Returning restores the view and any earlier return link.
  These snapshots live in the current UI session. Loading or replacing the simulation clears them.
- The Desk reads current visitors and tasks from the sim, and trading history from the saved ledger.
  `DeskWindow.Sales.cs` builds the Sales floor view. Its map and deal links use the same `GameSession`
  navigation as the other screens.

## Coordinates

- 1 tile = 1 meter. X grows east, Y grows south. Tile (x, y) covers world `[x, x+1) × [y, y+1)`.
- Walls sit on tile **edges** (`EdgeCoord`, canonical north/west form).
- Objects have a footprint (width × height in data) and a `GridRotation` (0/90/180/270).
- Cars use free positions in world meters (`WorldPos`).
- Each floor is a `FloorGrid`; a `World` is a stack of them. Only `WorldProjection` converts
  meters to pixels, so an isometric view later means changing that class, not the sim.
- Clicking: screen point → canvas → world → tile → object. Never "which sprite was clicked".

## Content

- JSON in `game/data`, read through `IContentSource` (Godot `res://` in game, disk in tests).
- Comments and trailing commas are allowed. Unknown fields, missing required fields, bad ids,
  dangling references and out-of-range numbers are all reported together, with file names.
- In code, content is referenced by id string; floor tiles store compact `FloorTypeHandle`s.

## Saves

- Saves hold `SimState` as JSON under `user://saves`. Named checkpoints and the F5/F9 quicksave use separate
  files. `SaveFiles` writes each to a temporary file in the same directory before committing it to its slot.
  Continue uses the newest readable save. Load Game lists the slots in file modification order.
- `SaveData` is a separate set of records from the live state, versioned by `SaveData.CurrentVersion`.
  Content is stored by id, never by index. Anything not in `SimState` must be rebuildable on load.

## Systems (run each tick, in this order)

| System | Does |
| --- | --- |
| `CustomerSystem` | Arrivals, browsing, judging cars, waiting, self-serve sales; moves vehicles |
| `StaffSystem` (+ `SalesWork`, `PorterWork`, `ReconWork`) | Shifts, needs, shopper greetings and guided viewing, salesperson deals, porter moves, repairs |
| `TheftSystem` | 2 a.m. theft roll on dark outdoor stalls |
| `DailySystem` | Midnight: interest, curtailment, upkeep, wages, morale, aged flags, Monday auction and candidates, bankruptcy |
| `ClockSystem` | Advances time; new day, store open/closed events |

Salespeople claim reachable customers by ID, with waiting buyers ahead of browsers. After greeting a shopper,
they can guide them to reachable, matching stock on the ground floor. `CustomerSystem` still evaluates the car
and the decision to buy. Customer assignments and recommendations live in `CustomerMind` and `StaffMind`.
`StaffSystem.WalkSpeed` is independent of work speed. Porters can take queued moves from their current location.

## Live vs saved

Saved (`SimState`): clock, random, store hours, the world (floors, walls, objects, stalls), ledger and car
history, cars, the auction list, staff roster and candidates, the recon queue, reputation, rules.

The public world-history journal is also saved (Save v10, still reads v7 onward). `Simulation.Publish` records
selected public career events without consuming RNG; rival purchases append a linked entry directly. Monthly
market/supply snapshots retain their values. The Wiki derives catalog launches, model-year updates, notices
and disposal history from existing saved/rebuildable data, then merges these with the permanent journal.
The rolling news ticker and eight-buy rival preview are not the history archive. New event types should be
reviewed for public visibility before adding them to `Catalog/WorldHistory.cs`; never journal hidden faults,
true mileage or bidding limits. Wiki query/page builders are plain C# linked into the test project.

Live only (rebuilt or dropped on load): people on the map, moving vehicles, deals in progress, porter jobs,
lift assignments, room maps and nav grids. A loaded game starts with nobody on the lot; staff clock back in
during open hours, cars that were mid-move or on a test drive are back on their stalls, and recon starts over.

## Adding things

- **A system:** implement `ISimSystem`, add it to the list in `Simulation` in the right order, keep
  its lasting state in `SimState`, and add it to `SaveMapper`.
- **A command:** a record implementing `ISimCommand`; validate first, change nothing on failure.
- **A content type:** a record in `Definitions.cs`, a file wrapper, loading in `ContentDatabase.Load`,
  checks in `ContentValidator`, and a test that the shipped file loads.

## Enforced rules (multi-AI guardrails)

Automated tests in `CoreTests.cs` and `ArchitectureTests.cs` keep these rules enforced in CI rather than docs alone:

1. **Zero Godot references in the sim** (`Sim_assembly_never_references_godot`).
2. **Compiler-enforced read-only boundary** (`Sim_domain_types_have_no_public_mutators`): domain state setters and mutating
   helpers are `internal`, and public collections are `IReadOnlyList` / `IReadOnlyDictionary` / `IReadOnlySet`. Presentation
   scripts in `game/` can only read sim state and issue `ISimCommand`s.
3. **IDs over direct cross-entity references** (`Entity_types_use_ids_not_direct_cross_entity_references`): entities such as
   `AuctionLot` (`CarId`), `AuctionRun` (`LotId`, `LeaderBidderIndex`), `Deal` (`TradeInCarId`), `Vehicle` (`CarId`,
   `TargetStallId`, `VehicleTripKind`), and `ParkingStall` (`CarId`, `ReservedForCarId`) link by ID rather than object
   references or closures.
4. **Explicit slot roles, entry/exit nodes & aisle avoidance** (`Driving_path_avoids_occupied_stalls_when_aisle_exists`):
   stalls carry a `StallRole`, maps declare `VehicleEntry` / `VehicleExit` nodes, and `NavGrid` avoids occupied/reserved
   stalls when an open driving aisle exists.
5. **Deterministic RNG & save/load round-trip** (`Sim_code_never_uses_system_random`,
   `Populated_save_load_roundtrip_is_exact_and_deterministic`): all sim randomness goes through `SimRandom`, and saving/loading
   a populated store produces identical state and future ticks.
