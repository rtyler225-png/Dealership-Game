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
  freezing. Speeds: pause, 1x, 2x, 4x.
- All randomness goes through `SimRandom` (seeded, saved). Same seed + same commands = same game.

## Commands in, events out

- Anything that changes the game is an `ISimCommand` queued on `sim.Commands`. Commands run at frame
  boundaries (so building works while paused) and at the start of each tick. A failed command
  changes nothing and publishes `CommandRejected` with a reason written for the player.
- A future controllable owner character issues the same commands as the mouse.
- The sim publishes `SimEvent`s; `GameRoot` drains them each frame and the HUD turns them into toasts
  and alerts. Views never change state in response to events except by issuing commands.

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

- Saves hold `SimState` only, as JSON under `user://saves` (F5 quicksave, F9 quickload).
- `SaveData` is a separate set of records from the live state, versioned by `SaveData.CurrentVersion`.
  Content is stored by id, never by index. Anything not in `SimState` must be rebuildable on load.

## Systems (run each tick, in this order)

| System | Does |
| --- | --- |
| `CustomerSystem` | Arrivals, browsing, judging cars, waiting, self-serve sales; moves vehicles |
| `StaffSystem` (+ `SalesWork`, `PorterWork`, `ReconWork`) | Shifts, needs, salesperson deals, porter drives, recon |
| `TheftSystem` | 2 a.m. theft roll on dark outdoor stalls |
| `DailySystem` | Midnight: interest, curtailment, upkeep, wages, morale, aged flags, Monday auction and candidates, bankruptcy |
| `ClockSystem` | Advances time; new day, store open/closed events |

## Live vs saved

Saved (`SimState`): clock, random, store hours, the world (floors, walls, objects, stalls), ledger and car
history, cars, the auction list, staff roster and candidates, the recon queue, reputation, rules.

Live only (rebuilt or dropped on load): people on the map, moving vehicles, deals in progress, porter jobs,
lift assignments, room maps and nav grids. A loaded game starts with nobody on the lot; staff clock back in
during open hours, cars that were mid-move or on a test drive are back on their stalls, and recon starts over.

## Adding things

- **A system:** implement `ISimSystem`, add it to the list in `Simulation` in the right order, keep
  its lasting state in `SimState`, and add it to `SaveMapper`.
- **A command:** a record implementing `ISimCommand`; validate first, change nothing on failure.
- **A content type:** a record in `Definitions.cs`, a file wrapper, loading in `ContentDatabase.Load`,
  checks in `ContentValidator`, and a test that the shipped file loads.
