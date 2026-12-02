# Merging the Gemini Edition

On 2026-11-24/25, Gemini (in Antigravity) built a second, separate version of the same design doc in
`D:\Github Projects\Car Dealership Tycoon - Gemini Edition` (Godot 4.7.2 + C#, no git, 23 tests). It is now
archived, untouched, at `D:\Archive\Car Dealership Tycoon - Gemini Edition`.
On 2026-12-02 the owner asked to merge the two into one game, port everything, and take Gemini's look.

## How

Two independent codebases can't be merged file by file: they share a design but not a single class.
**This repo is the base** (git history from Build 1, the owner's choices: 12-minute day, $40k start, the Build
log). Gemini's ideas were ported in as normal Builds, rewritten to fit this architecture (commands +
`BuildRules`, saved `SimState`, tests). Antigravity confirmed the merge (AgentHub task T017) and froze its
folder as a read-only reference. **The port is complete** (Builds 12-17), and on the owner's word the folder
was moved to `D:\Archive` the same day.

## Ported

| Build | From Gemini | Here |
| --- | --- | --- |
| 12 | "Buildings" tab: drag a box for floor + walls + door | Rooms tab (Office, Showroom, Garage, Back Room). `BuildRoomCommand`, all or nothing; R picks the door side |
| 12 | Starter office trailer, stalls and a light pole | `StarterLot`: free trailer (a working sales office), 3 stalls, a light pole. `--empty-lot` skips it |
| 12 | `DemolishFloorCommand` | Demolish on an empty tile takes up the floor, back to the scenario's original ground |
| 13 | Drag-box demolish with refund preview | `DemolishAreaCommand`; the preview shows the box, walls coming down and the refund |
| 14 | `visual_theme.json` palette and the renderer's look | Same palette (renderer only), restyled map, cars, people, road markings, passing traffic, night tint with lamp glow, slate/amber UI theme, closer default zoom |
| 15 | Visibility heatmap (V) with light rings and stall scores | `HeatmapLayer` on the sim's own `Simulation.VisibilityAt` |
| 16 | Car side-view on the car card | `CarSideView` (sedan, hatchback, pickup) |
| 16 | Recon tab with live progress bars | Recon window (K), `Simulation.ReconStatuses()`; rows update in place |
| 17 | Trade-in: accept & recon / accept & wholesale / decline | `TradeInPlan` with four choices on the deal screen |
| 17 | 60-car + 55-person soak test at 4x | `PerformanceSoakTests` (about 0.08 ms per tick) |

Gemini's note about deal "Take over" buttons dropping clicks doesn't apply here: our deals tray only rebuilds
its rows when the set of deals changes.

## Not taken (Gemini chose differently; this repo keeps the owner's answers)

- 2-minute day (here: about 12 minutes at 1x, chosen by the owner).
- $75,000 cash and a $150,000 floorplan line (here: $40,000 and $60,000, tuned in Build 2/3).
- 60/90-day aging and curtailment from the design doc (here: 30/45 days, so it shows up in a 30-minute playtest).
- Driveway and road-entrance zones with a lane graph for driving (here: cars drive on any paving). Revisit if
  cars driving across stalls looks wrong in playtests.
- Gemini's `assets/` folder only held empty placeholders, so there were no image or sound files to copy.
