# Dealership Tycoon — notes for Claude

- Godot 4.7.2 .NET + C#. Sim in `src/DealershipTycoon.Sim` must never reference Godot (a test enforces it).
  Presentation in `game/scripts`. Content in `game/data/*.json`. Read `docs/architecture.md` first.
  All sim domain types must satisfy `tests/DealershipTycoon.Sim.Tests/ArchitectureTests.cs` (`internal set`,
  `IReadOnly*` collections, IDs-only cross-entity links, no `System.Random`, complete `SaveMapper` coverage).
  The long-term plan (market, auctions, parts, franchises, region map, several stores) is `docs/full-game-plan.md`,
  and the Phase 1 procedural vehicle & industry simulation spec (Builds 26–29) is `docs/vehicle-simulation.md`.
- State changes go through `ISimCommand`; the sim reports through `SimEvent`s. Saved state lives in `SimState`
  and must be mapped in `Save/SaveMapper*.cs`. People, deals and vehicles are live-only.
- Work is tracked as numbered **Builds** (see `docs/builds.md`). Commit at the end of each Build with the
  title "Build N: ...". Local git only; don't push.
- Verify with `./tools/dev.ps1 check` (build, tests, headless demo run). Keep all Godot runs headless while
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
