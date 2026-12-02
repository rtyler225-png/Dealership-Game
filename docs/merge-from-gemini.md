# Merging the Gemini Edition

On 2026-11-24/25, Gemini (in Antigravity) built a second, separate version of the same design doc in
`D:\Github Projects\Car Dealership Tycoon - Gemini Edition` (Godot 4.7.2 + C#, no git, 23 tests).
On 2026-12-02 the owner asked to merge the two into one game.

## How

Two independent codebases can't be merged file by file: they share a design but not a single class.
**This repo is the base** (git history from Build 1, 107 tests, the owner's choices: 12-minute day, $40k
start, the Build log). Gemini's best ideas are ported in as normal Builds, rewritten to fit this
architecture (commands + `BuildRules`, saved `SimState`, tests). The Gemini folder is kept untouched as a
read-only reference until the list below is done; after that it can be archived.

## Ported

| Build | From Gemini | Here |
| --- | --- | --- |
| 12 | "Buildings" tab: drag a box for floor + walls + door (`BuildRoomBoxCommand`) | Rooms tab: Office, Showroom, Garage, Back Room. `BuildRoomCommand`, all or nothing; R picks the door side |
| 12 | Starter office trailer, stalls and a light pole on a new game | `StarterLot`: free trailer (a working sales office), 3 stalls, a light pole. `--empty-lot` skips it |
| 12 | `DemolishFloorCommand` (take up a floor, 50% refund) | Demolish on an empty tile takes up the floor, back to the scenario's original ground |

## Still to port (in rough order of value)

1. **Drag-box demolish**: one drag clears objects, empty stalls, walls and floors in an area, with a live refund preview.
2. **Visibility heatmap** (V): colors stalls by how visible they are to customers.
3. **Car side-view drawing** on the car card (`CarSideViewCanvas`): a tinted silhouette per body type.
4. **Passing road traffic**: ambient cars driving along the road.
5. **Trade-in choices**: accept and recon, accept and wholesale, or decline.
6. **Recon screen**: the queue with live progress bars.
7. **Performance soak test**: 60 cars and 55 people at 4x.
8. Maybe: visual theme colors in JSON (`visual_theme.json`).

## Not taken (Gemini chose differently; this repo keeps the owner's answers)

- 2-minute day (here: about 12 minutes at 1x, chosen by the owner).
- $75,000 cash and a $150,000 floorplan line (here: $40,000 and $60,000, tuned in Build 2/3).
- 60/90-day aging and curtailment from the design doc (here: 30/45 days, so it shows up in a 30-minute playtest).
- Driveway and road-entrance zones with a lane graph for driving (here: cars drive on any paving). Revisit if
  cars driving across stalls looks wrong in playtests.
