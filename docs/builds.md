# Builds

Each Build is one committed step. Newest last.

## Build 1 â€” Project scaffold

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
