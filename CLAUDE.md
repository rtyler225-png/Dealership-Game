# Dealership Tycoon — notes for Claude

- Godot 4.7.2 .NET + C#. Sim in `src/DealershipTycoon.Sim` must never reference Godot (a test enforces it).
  Presentation in `game/scripts`. Content in `game/data/*.json`. Read `docs/architecture.md` first.
- State changes go through `ISimCommand`; the sim reports through `SimEvent`s. Saved state lives in `SimState`
  and must be mapped in `Save/SaveMapper.cs` (bump `SaveData.CurrentVersion` when the format changes).
- Work is tracked as numbered **Builds** (see `docs/builds.md`). Commit at the end of each Build with the
  title "Build N: ...". Local git only; don't push.
- Verify with `./tools/dev.ps1 check` (build, tests, headless run). `./tools/dev.ps1 shot` renders frames
  to `build/frames` to look at the screen. Godot lives in `.tools/` (git-ignored).
- Godot C# gotchas: `using FileAccess = Godot.FileAccess;` where System.IO is also in scope; Godot enum
  names are like `LayoutPresetMode.Minsize`. Don't name a namespace `World` (clashes with the sim's `World` class).
