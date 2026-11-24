# Dealership Tycoon

A 2D top-down management sim: build and run a car dealership, starting from a gravel used lot in 1985.
Working title. See [docs/design-doc.md](docs/design-doc.md) for the prototype design and
[docs/builds.md](docs/builds.md) for what each Build added.

## Setup

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) 8 or newer.
2. Download **Godot 4.7.2 .NET** (`Godot_v4.7.2-stable_mono_win64.zip`) from the
   [official releases](https://github.com/godotengine/godot/releases/tag/4.7.2-stable) and unzip it into
   `.tools/` in this folder (it's git-ignored). Or set the `GODOT` environment variable to your Godot .NET exe.

## Everyday commands

```powershell
./tools/dev.ps1 run      # build and play
./tools/dev.ps1 editor   # open in the Godot editor
./tools/dev.ps1 test     # sim unit tests (no Godot needed)
./tools/dev.ps1 check    # build + tests + 10-second headless run that fails on errors
```

## Controls

| Action | Input |
| --- | --- |
| Pan | WASD / arrow keys, screen edge, middle-mouse drag |
| Zoom (3 levels) | Mouse wheel, `+` / `-` |
| Pause / 1x / 2x / 4x | Space / 1 / 2 / 3 |
| Floor up / down | Page Up / Page Down |
| Play / Build mode | B |
| Grid on / off | G |
| Quicksave / quickload | F5 / F9 |
| Debug overlay | F3 |

## Layout

```
game/                 Godot project (presentation only)
  data/               JSON content: cars, objects, floors, rooms, traits, roles, balance, scenarios
  scenes/, scripts/   Main scene, camera, renderers, HUD
src/DealershipTycoon.Sim/   The simulation: plain C#, never references Godot
tests/                xUnit tests for the sim and the shipped content
docs/                 Design doc, architecture, decisions, build log
tools/dev.ps1         Developer shortcuts
```

Read [docs/architecture.md](docs/architecture.md) before adding systems: the sim/render split, commands,
events, ticks and saves are explained there.
