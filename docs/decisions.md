# Decisions

Answers to the design doc's open questions, and other choices made while building.

| Date | Decision | Why |
| --- | --- | --- |
| 2026-11-24 | **Engine: Godot 4.7.2 (.NET build).** | Latest stable at project start. |
| 2026-11-24 | **Language: C#.** | The sim is a plain C# library with no engine dependency, unit-tested with `dotnet test`, and fast enough for 50+ agents at 4x. |
| 2026-11-24 | **Content in JSON**, not Godot resources. | Loaded by the sim without Godot, easy to diff, ready for mods. Validated on load. |
| 2026-11-24 | **One in-game day = 12 real minutes at 1x** (1 game minute = 0.5 s); closed hours run 6x faster. | A business day feels about 6 minutes; a 30-minute playtest at 4x covers enough days to feel floorplan interest. Tunable in `balance.json`. |
| 2026-11-24 | **Prototype year: 1985.** Start Monday March 4, 1985. Store open Mon–Sat 9:00–19:00. | As proposed. Sunday closed reflects the blue laws many states had on car sales. |
| 2026-11-24 | **Solo project, local git.** Work is tracked as numbered **Builds**; each is committed when finished. | Owner's preference. |
| 2026-11-24 | Godot project lives in `game/`, sim in `src/`, tests in `tests/`. | Godot's C# project compiles every `.cs` under its folder; keeping the sim outside stops it from being compiled twice and keeps Godot out of it. |
| 2026-11-24 | Renderer: GL Compatibility. | 2D game; widest hardware support. |
| 2026-11-24 | Input bindings registered in code (`InputActions`). | Readable and reviewable; a rebinding screen can replace them later. |

Still open: working title, player negotiation in the first playtest or later, target platforms beyond PC.
