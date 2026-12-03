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

| 2026-11-24 | **Economy is time-compressed**: floorplan interest 0.3%/day, aged at 30 days, curtailment at 45. | A 30-minute playtest covers ~2 to 3 in-game weeks; the doc's 60/90-day numbers would never bite. All in `balance.json`. |
| 2026-11-24 | **Starting cash $40,000** (not $25,000). | A small showroom, office and stalls cost $15–25k; $25k left no room to buy stock. |
| 2026-11-24 | **No salesperson = the owner sells at sticker**, but half of would-be buyers give up. | A new player can make a first sale without hiring; salespeople still clearly sell more (a test checks this). |
| 2026-11-24 | **Player negotiation is in the first playtest.** | Answers an open question; it's optional (deals run themselves unless you take over). |
| 2026-11-24 | **Trade-ins are owned outright**, not floored; allowance = 95% of book wholesale. | Simpler cash flow; the doc says every car is floored, revisit if trade-ins feel too cheap to hold. |
| 2026-11-24 | **Customers, deals and moving cars aren't saved.** | They're short-lived; saving them would need serialized AI state. Staff are saved as a roster. |
| 2026-11-24 | **Cars teleport onto the recon lift** (the tech walks over). | Porter-driven recon trips can come later; stall is kept for the car's return. |
| 2026-11-24 | **Placeholder audio is synthesized in code.** | No asset files to manage until real audio. |

| 2026-12-02 | **Merge the Gemini Edition into this repo, this repo as the base.** Port its ideas as Builds. | It has the git history, tests and the owner's choices; the other has no history and different tuning. See `merge-from-gemini.md`. |
| 2026-12-02 | **New careers start with a free office trailer, three stalls and a light pole** (from Gemini). | An empty field gave new players nothing to start from. Demolishing it refunds half its normal price; accepted as a small one-off. |

| 2026-12-02 | **Live auction replaces the one sealed bid.** Two to four named rival dealers with hidden limits and nerve; tells show how close each is; jump bids can make them fold; hesitant ones can miss the hammer; inspections reveal what they don't know. The sealed bid stays as an optional absentee bid. | First playtest: "you just guess a number". Live bidding gives information and choices; the balance report shows live beats absentee and inspecting beats the winner's curse. |
| 2026-12-02 | **Staff quit after 5 bad days (was 3), with a warning each night; the starter trailer has a washroom; hunger 8/h (was 9).** | A new hire quit on day 4 with no clear warning, before a new player could build anything. Now missing rooms nag first. |

| 2026-12-02 | **Demand cut to make pricing and the floorplan matter**: 1.0 walk-ins/hour (was 2.2), half of visitors only browsing (reputation wins some over), customers pass on cars priced 6% over what they think they're worth (was 12%), default markup 8% (was 12%). | A stocked lot sold out in days at any price, so pricing wasn't a decision and interest never bit. Now guide price sells fastest, high markups sell fewer, and a sensible new player is $2.5k to $9k up after three weeks. |
| 2026-12-02 | **Recon keeps its progress overnight** (`Car.ReconInspected`, saved). | It restarted from inspection every morning; a car with several problems could stay on the lift forever. |

| 2026-12-02 | **Heatmap removed for now.** | Owner: pointless at this stage; may come back later (it's in git, Build 15). |
| 2026-12-02 | **Placeholder art stays** until visual assets are generated later (Gemini or ChatGPT), keeping today's colors and drawn shapes. | Owner's plan. Keep the renderer easy to swap: colors in `visual_theme.json`, drawing in `CarArt`, `CarSideView`, `WorldView`. |

| 2026-12-02 | **Full-game plan written** ([full-game-plan.md](full-game-plan.md)): deep vehicles, a moving market, parts, auctions, trade-ins, franchises, a region map with rivals, several stores, in phases. | Owner asked for a detailed, connected simulation. It's a plan, not decisions; its open questions are below. |
| 2026-12-02 | **Two-tier vehicle model (7 systems → 30 replaceable parts) + engineering/stress physics** ([vehicle-simulation.md](vehicle-simulation.md)). | Gives distinct engine/powertrain failures, derived HP/torque/MPG, and physical stress wear (e.g., iron-block/aluminum-head thermal mismatch, torque-capacity overload) without 60Hz driving physics or 200-part spreadsheet tedium. |
| 2026-12-02 | **Symptoms + mechanic misdiagnosis gameplay.** | Auctions, appraisals, and test drives surface observable symptoms shared by multiple candidate parts; tech skill, specialties, shop diagnostic equipment, and `KnownIssues` govern accuracy, with a slow Deep Teardown option. |
| 2026-12-02 | **Fully procedural career automotive industry (`WorldCatalog`) with 1970–1985 pre-game history.** | Software Inc–style pre-game sim creates 8–12 active + 0–2 bankrupt manufacturers per career from nation-specific name pools and era-shifting national profiles (Japan reliability vs. Euro complexity vs. US mid-reliability, evolving over decades), shared engines/transmissions, and 3-layer constrained procedural flaws gated by a 10,000-car `BalanceReport` realism audit. |
| 2026-12-02 | **Repair quality tiers + store/price-band Recon Policies.** | Supports `Salvage`, `BudgetAftermarket`, `OEM`, `Upgraded/Bulletproof` (cures factory quirks), `Rebuild`, `Hack/Patch` (masks symptoms, accelerates wear), and `Skip`; policies (`QuickFlip`, `StandardRetail`, `QualityBulletproof`, `ShadyBandAid`) plus an auto-wholesale cutoff keep 40-car lots fast while preserving per-car overrides. |
| 2026-12-02 | **Builds 25–28 implement this procedural vehicle & industry foundation first (Phase 1)** before Phase 2 macro market. | Every downstream system (parts, recon, auctions, trade-ins, warranties, franchises, saves) rests on `Car` and `WorldCatalog`, so locking them in early avoids double rewrites. |
| 2026-12-03 | **Build 25: Architecture hardening before procedural vehicle work** (renumbering procedural vehicle Builds to **26–29**). | Multiple AIs share this codebase via AgentHub. Compiler-enforcing `internal set` / `IReadOnly*`, IDs-only cross-entity references (`AuctionLot.CarId`, `Deal.TradeInCarId`, `Vehicle.CarId`), explicit `StallRole` + `VehicleEntry`/`VehicleExit` nodes + occupied-stall avoidance, save format v3, and `ArchitectureTests.cs` prevent silent state mutation, stale object references, and save/determinism drift. |
| 2026-12-03 | **Locked Section 19 defaults (`docs/full-game-plan.md`) for Phases 2–7+, data-driven in JSON:** 8-day short months (`Calendar`), 1 generated fictional metro region per career, all owned stores simulated in full detail, used-lot start first (franchise start in Phase 7), grounded shady practices with real consequences, and late-game collector cars enabled. | Authorized so macro-market, calendar, region, and multi-store architectures proceed cleanly without blocking while keeping month length and rates tunable in JSON. |
| 2026-12-03 | **Phase 2 Calendar & Rate Split (`T021` review resolutions):** Replaced `GameClock.Date` with `SimCalendar` (`8` days/month stored per save in `ClockSave.DaysPerMonth`); 7-day weekday cycle remains independent for store hours/staff; auctions shift to month days `1` and `5` (`2` per short month). Operational rates (interest base, wages, upkeep, aged days) remain per-day while macro rates (fractional-month depreciation, market indexes, book snapshots, timeline, model-year advances) run per-month/year, with prime scaling daily interest by `PrimeRate / BaselinePrimeRate`. Save format clean cutover at `v6` (`OldestSupportedVersion = 6`). | Eliminates Jan-1 overnight depreciation cliffs, prevents 3x wage/interest distortion from short months, gives 2 auction samples between monthly books, and keeps existing saves isolated across format upgrades before playtesting. |

Still open: working title, target platforms beyond PC. (Section 19 full-game-plan questions and procedural brand generation are now resolved.)
