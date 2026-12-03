# Vehicle & Industry Simulation Specification

Written 2026-12-02. This is the implementation-ready specification for the procedural automotive industry, engineering physics, component wear, symptoms, diagnostics, repair tiers, and recon policies (Builds 26–29, implementing Phase 1 of [full-game-plan.md](full-game-plan.md), following Build 25's architecture hardening).

The goal is a grounded, deeply interconnected mechanical and industrial simulation that remains readable, deterministic, and fast enough to simulate thousands of vehicles across decades.

## Contents

1. [Overview & Principles](#1-overview--principles)
2. [WorldCatalog & Pre-Game Industry History (1970 → Start Year)](#2-worldcatalog--pre-game-industry-history-1970--start-year)
3. [Engineering & Mechanical Stress Physics](#3-engineering--mechanical-stress-physics)
4. [Constrained Procedural Manufacturer Quirks (3-Layer Guardrail)](#4-constrained-procedural-manufacturer-quirks-3-layer-guardrail)
5. [Two-Tier Component Tree (7 Systems → 30 Parts)](#5-two-tier-component-tree-7-systems--30-parts)
6. [Synthetic Prior-Life Generator & Lot Degradation](#6-synthetic-prior-life-generator--lot-degradation)
7. [Symptoms, Diagnostics & Misdiagnosis Risk](#7-symptoms-diagnostics--misdiagnosis-risk)
8. [Repair Quality Tiers, Bulletproofing & Recon Policies](#8-repair-quality-tiers-bulletproofing--recon-policies)
9. [Content JSON Schema & Sim Codebase Map](#9-content-json-schema--sim-codebase-map)
10. [Phased Build Plan (Builds 26–29) & Verification](#10-phased-build-plan-builds-2629--verification)

---

## 1. Overview & Principles

- **Why this comes first:** Every downstream system (parts market, recon, auctions, trade-ins, warranties, comebacks, manufacturer franchises, and saves) depends on `Car` and its manufacturer/drivetrain identity. Locking in the vehicle and industry foundation in Builds 26–29 prevents rewriting those systems later.
- **Pure C# sim & multi-AI guardrails:** Everything in `src/DealershipTycoon.Sim` stays engine-agnostic and must satisfy `ArchitectureTests.cs`: zero Godot references, `internal set` / `IReadOnly*` collections (presentation reads only and mutates via `ISimCommand`), IDs-only cross-entity references (no direct entity pointers or closures), deterministic `SimRandom` only (no `System.Random`), and full `SaveMapper` round-trip parity.
- **Deterministic simulation:** Every procedural roll uses `SimRandom` streams seeded from `CareerSeed`. `--demo` and unit tests pin a deterministic `CareerSeed` so `BalanceReport` and regression tests stay reproducible.
- **Statistical realism gating:** Procedural generation is gated by an automated 10,000-car Monte Carlo test in `BalanceReport` (20 seeds × 15-year histories × 500 cars) rather than guesswork.

---

## 2. WorldCatalog & Pre-Game Industry History (1970 → Start Year)

### 2.1 Static Rules vs. Saved Career World

Split vehicle content cleanly in two:

- **`ContentDatabase` (JSON in `game/data/`):** Immutable rules, era curves, nation tendencies, curated name pools, body archetypes, the 30-part catalog, symptom definitions, quirk templates, and engineering stress formulas.
- **`SimState.Catalog` (`WorldCatalog`, saved in `SaveData`):** The procedural automotive world generated for a specific career from `CareerSeed`. Holds all `Manufacturers`, `EngineFamilies`, `TransmissionFamilies`, `ChassisPlatforms`, `VehicleModels`, `ModelGenerations`, `ModelYearSpecs`, `CatalogQuirks`, and the player's `KnownIssues` discovery log.

### 2.2 Era-Indexed National Engineering Profiles (`nations.json`)

Each nation has baseline distributions indexed by era (`1970s`, `1980s`, `1990s`, `2000s+`) so national stereotypes start realistic in 1985 and shift organically over decades:

| Nation | 1970s–1980s Baseline | Shift in 1990s–2000s+ |
| --- | --- | --- |
| **USA** (`usa`) | Large-displacement iron pushrod I6/V6/V8s, heavy RWD sedans & body-on-frame pickups, mid-tier reliability (emissions-era carbs & vacuum compromises, cost-cut compacts), cheap/fast domestic parts | Shifts toward FWD/EFI, improved rustproofing, V6/SUV/truck dominance, improving powertrain durability |
| **Japan** (`japan`) | Compact high-efficiency SOHC/I4 engines, high assembly/powertrain QC, simple mechanicals, weak early rustproofing on thin sheetmetal, higher 1985 import parts cost & lead time | Climbs into top reliability, launches luxury sub-brands, adds DOHC/V6s, expands local parts distribution |
| **Europe** (`europe`) | Higher mechanical complexity (SOHC/DOHC, early fuel injection, tighter tolerances, stronger brakes/suspension), pricier parts & labor, sensitive electrics/timing/maintenance needs | Expands turbocharging, multi-link suspensions, complex electronics & direct injection; high service dependency |
| **Emerging Budget** (`emerging`) | *(Enters late 1980s–1990s)* Very low MSRP, dated licensed designs, rough early build quality & weak corrosion/drivetrain tolerances | Follows a catch-up curve over 10–15 years into competitive budget/mid-tier reliability |

### 2.3 Procedural Manufacturers & Company DNA

At new-game start, `WorldCatalogGenerator` simulates **1970 through `scenario.Year` (1985)** in <200 ms:

1. **Active & Bankrupt Companies:** Generates **8–12 active manufacturers** across `usa`, `japan`, and `europe` (plus **0–2 pre-game bankrupt "orphan" brands** that folded between 1976 and 1984—leaving cheap, depreciated used cars in 1985 whose parts are scarce and expensive).
2. **Naming:** Drawn without collision from nation-specific pools in `company_names.json` (heritage surnames, industrial roots, badge prefixes/suffixes, and model name pools).
3. **Company DNA:** Each manufacturer rolls bounded offsets around its nation's baseline:
   - `EngineeringBudget` (0–1): raises base powertrain/chassis tolerances and MSRP slightly.
   - `CostCuttingBias` (0–1): increases likelihood of under-specced gaskets, cooling, or rustproofing to hit lower MSRP.
   - `Innovation` (0–1): speeds adoption of EFI, overdrive autos, DOHC, and turbos (with early-adopter teething risk).
   - `SegmentFocus`: weighted preferences across `sedan`, `hatchback`, `pickup` (and later `wagon`, `minivan`, `suv`, `coupe`, `luxury`).
   - `CashReserves` & `Reputation` (0–1): determines survival, warranty-fix speed, and whether the brand folds during pre-game or future recessions.
   - *Result:* National averages hold realistically, while individual careers feature memorable outliers (e.g., an unusually rugged American work-truck specialist, or a Japanese maker that botched an early automatic transmission).

### 2.4 Shared Platforms, Engines, Transmissions & Model Years

Just like real automakers, companies build reusable hardware families rather than one-off cars:

- **`EngineFamily`** (production span **6–12 years**, with optional mid-life engineering revisions): shared across multiple models and trims (e.g., *2.5L Iron I4*, *3.8L V6*, *5.0L V8*).
- **`TransmissionFamily`** (span **6–12 years**): 4-speed/5-speed Manual, 3-speed Auto, 4-speed Overdrive Auto, etc.
- **`ChassisPlatform`** (span **6–10 years**): layout (`FWD`, `RWD`, `4WD`), wheelbase/curb weight envelope, suspension type, rustproofing baseline.
- **`VehicleModel` & `ModelGeneration`** (4–6 year styling/engineering runs): combines a `ChassisPlatform` with 1–3 `EngineFamily` × `TransmissionFamily` trim pairings (e.g., base I4 vs. optional V6 vs. troubled early diesel).
- **`ModelYearSpec`:** Concrete `(ModelId, Year, TrimId)` record storing computed HP, torque, MPG, curb weight, MSRP, and simulated annual sales volume (which weights how frequently each model-year appears in auctions and trade-ins).

### 2.5 Living Continuity Past 1985

The pre-game generator uses the exact same `AdvanceModelYear(int year)` pipeline that runs once per game year after 1985—so new generations, mid-cycle engineering revisions, recalls, emerging budget brands, and brand bankruptcies continue seamlessly across decades.

---

## 3. Engineering & Mechanical Stress Physics

Every `EngineFamily`, `TransmissionFamily`, and `ChassisPlatform` stores real physical parameters that drive performance, operating cost, and failure physics.

### 3.1 Component Specs

- **Engine:**
  - `DisplacementL` (1.1 – 6.6 L), `CylinderLayout` (`I4`, `I6`, `V6`, `V8`, `Boxer`)
  - `BlockMaterial` (`CastIron`, `Aluminum`), `HeadMaterial` (`CastIron`, `Aluminum`)
  - `Valvetrain` (`OHV`, `SOHC`, `DOHC`), `IsInterference` (bool), `TimingDrive` (`Gear`, `Chain`, `Belt`)
  - `Aspiration` (`NA`, `Turbo`), `FuelDelivery` (`Carb`, `TBI`, `MPFI`, `Diesel`)
  - `CompressionRatio` (7.5 – 22.0), `RedlineRpm`
- **Transmission:**
  - `Kind` (`Manual`, `Auto`, `OverdriveAuto`), `Gears` (3–6), `TorqueCapacityLbFt`, `HasExternalCooler` (bool)
- **Chassis:**
  - `BodyType`, `CurbWeightLbs`, `Drivetrain` (`FWD`, `RWD`, `4WD`), `BrakeCapacityLbs`, `CoolingCapacityKw`, `RustproofingRating` (0–1)

### 3.2 Derived Vehicle Metrics

Calculated deterministically in `EngineeringPhysics`:

- **Horsepower & Peak Torque (lb-ft):** Function of displacement, aspiration, valvetrain, fuel delivery, compression, and era volumetric efficiency.
- **Power-to-Weight & 0–60s:** Derived from curb weight, HP/torque, drivetrain loss, and gear count.
- **Combined MPG:** Derived from curb weight, displacement, fuel delivery, overdrive gearing, and era efficiency (directly feeds buyer sensitivity when fuel prices move in Phase 2+).
- **Base MSRP:** Function of body class, curb weight, engineering complexity (DOHC/EFI/Turbo/Auto), and brand positioning.

### 3.3 Emergent Physical Stress Multipliers

Wear rates per 10k miles on specific parts scale directly from physical stress mismatches rather than arbitrary RNG:

| Physical Condition | Affected Parts | Mechanical Effect |
| --- | --- | --- |
| **Cast-Iron Block + Aluminum Head** | `cylinder_head_gasket` | Thermal expansion mismatch: normal wear when cool, **3x–5x failure spike** whenever `radiator` / `water_pump` / `thermostat_hoses` degrades into overheating. |
| **Engine Peak Torque near/above `TorqueCapacityLbFt`** | `trans_cooler_fluid`, `transmission_core`, `clutch_torque_converter` | Accelerated fluid breakdown, clutch pack glazing, and slipping shifts—especially in heavy pickups or V8 trims on a shared mid-size auto. |
| **Low Power-to-Weight (Underpowered Heavy Chassis)** | `block_pistons_rings`, `valvetrain`, `engine_mounts` | Engine runs sustained high load/RPM: faster ring blow-by, valve wear, and mount fatigue. |
| **Turbo / High Specific Output (>65 HP/L) / High Compression** | `rod_main_bearings`, `oil_pump_seals`, `cylinder_head_gasket` | Elevated thermal & oil shear load; missed oil-change intervals punish bearings severely. |
| **Belt-Driven Interference `TimingDrive`** | `timing_system` → `valvetrain`, `cylinder_head_gasket` | Quiet & high-revving, but if `timing_system` exceeds service interval and snaps, causes catastrophic valve/head damage (vs. pushrod `Chain`/`Gear` engines that tolerate neglect). |
| **Heavy `CurbWeightLbs` vs. Undersized `BrakeCapacityLbs`** | `brakes`, `shocks_bushings`, `tires` | Rapid pad/rotor wear, warped rotors, and premature shock/tire degradation. |
| **Carbureted Emissions Era (`1975–1986`)** | `carb_efi`, `exhaust_muffler_cat` | Sensitive to vacuum leaks, choke sticking, and rich-running catalytic clogging. |
| **Low `RustproofingRating` + Wet/Salt Prior Life** | `frame_subframe`, `body_panels_paint` | Accelerated rocker, floorpan, and subframe corrosion even when the drivetrain is healthy. |

---

## 4. Constrained Procedural Manufacturer Quirks (3-Layer Guardrail)

Purely random defects break realism and game balance. Procedural quirks are constrained by three layers:

### Layer 1: Hardware-Plausible `QuirkTemplateDef` Prerequisites (`quirk_templates.json`)
A quirk can only attach to an `EngineFamily`, `TransmissionFamily`, `ChassisPlatform`, or `ModelGeneration` that satisfies its engineering tags:
- `weak_head_gasket`: requires `Aluminum` head (strongest weight on `CastIron` block + `Aluminum` head).
- `early_timing_belt_snap`: requires `TimingDrive == Belt` and `IsInterference == true`.
- `overdrive_trans_cook`: requires `TransmissionKind == OverdriveAuto` and `!HasExternalCooler` (or tight torque margin).
- `carb_vacuum_nightmare`: requires `FuelDelivery == Carb` and `Year in 1975..1986`.
- `thin_steel_rot`: requires `RustproofingRating < 0.45`.
- `brittle_wiring_loom`: requires high `Complexity` (Euro/luxury or early digital/EFI runs).
- `early_diesel_head_bolts`: requires `FuelDelivery == Diesel` converted from gas block architecture.
- `oil_sludge_passages`: requires small oil capacity + high thermal load / turbo.

### Layer 2: Global Career Flaw Budget & Production Revision Windows
During `WorldCatalogGenerator`, flaws are budgeted across every generated engine/chassis/transmission family:
- **~35–40%** of production runs have **zero** design flaws (normal physics/age wear only).
- **~40–45%** have **one minor or moderate nuisance** (early water pump seepage, leaky valve cover seals, fragile alternator/A/C, rocker rust).
- **~15–20%** have **one major signature headache** lasting a **2–4 model-year production window** before the manufacturer detects warranty claims and issues a quiet engineering revision.
- **Hard caps:** No model trim may stack two major powertrain flaws. At most **1 infamous multi-fault "lemon run"** may exist per decade across the entire industry.
- **Probabilistic trigger:** Even an infamous flaw does not fail on 100% of cars—it raises failure incidence to **35–55%** over its target mileage window (e.g., 55k–95k miles), strongly amplified by owner neglect.

### Layer 3: Automated 10,000-Car `BalanceReport` Realism Audit
A dedicated test in `tests/DealershipTycoon.Sim.Tests/BalanceReport.cs` generates **20 distinct `CareerSeed`s × 15-year histories × 500 used vehicles (10,000 cars total)** and asserts strict numeric bounds on *every* seed:
- Realistic HP, MPG, and MSRP bands per body class and model year.
- National average reliability ranking preserves `Japan > USA ≈ Europe` (with Europe carrying higher repair cost/complexity and individual outlier brands allowed).
- Mean active faults on 4-year-old cars stays inside `[0.6, 1.9]` across every seed (no barren or unplayable all-lemon worlds).
- Mean recon cost as a share of retail value stays inside profitable dealer margins across every seed.
- Failure cascade rates stay plausible (neglected cars snowball meaningfully; well-maintained cars rarely suffer catastrophic chains).

### Discovery Loop (`SimState.KnownIssues`)
Procedural flaws start **hidden** to the player. A quirk enters `SimState.KnownIssues` (keyed by family/model-year window) when:
1. Your techs diagnose/repair the same quirk **2–3 times** in your own shop, OR
2. Regional trade bulletins / recalls publish over time.
Once known, auctions and appraisals highlight the **Known Issue** warning, `MarketGuide` discounts un-repaired examples, and buyers pay a premium for **"Bulletproofed"** (Upgraded-tier fixed) units.

---

## 5. Two-Tier Component Tree (7 Systems → 30 Parts)

### 5.1 System & Part Layout

The UI and `MarketGuide` summarize **7 top-level systems** (plus a derived `Car.Condition` 0–100 for backward compatibility), while mechanics, parts, and cascades operate on **30 discrete parts**:

| System (7) | Weight | Replaceable Parts (30) |
| --- | --- | --- |
| **1. Engine Core** (7) | 0.24 | `block_pistons_rings`, `rod_main_bearings`, `cylinder_head_gasket`, `valvetrain`, `timing_system`, `oil_pump_seals`, `engine_mounts` |
| **2. Fuel, Ignition & Exhaust** (5) | 0.14 | `carb_efi`, `fuel_pump_tank`, `distributor_ignition`, `starter_motor`, `exhaust_muffler_cat` |
| **3. Cooling** (3) | 0.08 | `radiator`, `water_pump`, `thermostat_hoses` |
| **4. Transmission & Drivetrain** (4) | 0.16 | `transmission_core`, `clutch_torque_converter`, `trans_cooler_fluid`, `axle_diff_cv` |
| **5. Chassis, Brakes & Tires** (4) | 0.14 | `brakes`, `tires`, `shocks_bushings`, `steering_alignment` |
| **6. Electrical & HVAC** (3) | 0.09 | `battery`, `alternator`, `wiring_hvac` |
| **7. Body, Frame & Interior** (4) | 0.15 | `frame_subframe`, `body_panels_paint`, `glass_windshield`, `interior_trim` |

### 5.2 Per-Car `PartState` Structure

Each `Car` owns a fixed-size array `PartState[30]` (~500–700 bytes per vehicle, cheap enough for 2,000+ cars in the future regional pool):

- `PartId` (enum/index `0..29`)
- `Wear` (`0..100`, where `100` = brand new, `0` = destroyed; inverse of damage so `Condition` stays intuitive—or explicitly `Health 0..100`, picked consistently in code as `Health`)
- `FaultState`: `Healthy`, `Worn` (minor loss/warning), `Failing` (emits symptoms), `Failed` (severe symptom / non-drivable / cascade trigger), `Patched` (masked by Hack repair; decays rapidly)
- `QualityTier`: `Factory`, `Salvage`, `BudgetAftermarket`, `Oem`, `Upgraded`
- `InstalledMileage` / `LastServicedMileage` (tracks overdue preventive maintenance like timing belts & fluids)
- `Knowledge`: `Unknown`, `Suspected` (observed symptom narrows candidates), `Diagnosed` (tech assigned root cause—possibly wrong if misdiagnosed!), `Verified` (deep teardown or repaired in-house)

### 5.3 Failure Cascade Graph

Neglecting or patching primary parts triggers secondary failures during prior-life stepping, test drives, or post-sale comeback checks:

```
water_pump / radiator / thermostat_hoses (Failed)
  └─▶ Overheating ─▶ cylinder_head_gasket (Failing/Failed)
                        └─▶ Coolant-in-oil ─▶ rod_main_bearings + block_pistons_rings

timing_system (Failed on IsInterference engine)
  └─▶ Snap ─▶ valvetrain + cylinder_head_gasket

oil_pump_seals (Failed / severe leak)
  └─▶ Low oil pressure ─▶ rod_main_bearings + valvetrain

trans_cooler_fluid (Failed / cooked fluid)
  └─▶ Overheated ATF ─▶ clutch_torque_converter ─▶ transmission_core

shocks_bushings / steering_alignment (Failed)
  └─▶ Uneven load/toe ─▶ 2.5x tires wear

alternator (Failed overcharging or dead)
  └─▶ battery (rapid drain/sulfation)
```

---

## 6. Synthetic Prior-Life Generator & Lot Degradation

### 6.1 Prior-Life Simulation (`CarFactory`)

Instead of independent random defect rolls, `CarFactory` simulates the car's life from `ModelYear` to `CurrentYear`:

1. Pick a `(ModelYearSpec)` weighted by simulated sales volume in `WorldCatalog`.
2. Roll **1–3 sequential prior owners** from owner archetypes:
   - `MeticulousRetiree` (low annual miles, on-time service, garaged—low rust, clean interior)
   - `HighwaySalesman` (high annual miles, regular oil/timing service—high odometer, good engine, worn suspension/rock chips)
   - `AverageCommuter` (average miles, occasional skipped maintenance)
   - `NeglectfulOwner` (late/skipped oil & coolant changes, drives on symptoms—high cascade risk)
   - `WorkFleet` (heavy load/towing, regular basic fluids, worn interior/brakes/trans)
   - `RustBeltStreetParker` (normal mechanicals, severe outdoor salt/moisture exposure on `frame_subframe` & `body_panels_paint`)
3. Step the car forward in **10,000-mile / 1-year chunks**:
   - Apply engineering stress multipliers × quirk multipliers × owner maintenance compliance.
   - Check preventive replacements (a `MeticulousRetiree` replaces worn `brakes`/`tires`/`timing_system` before failure; a `NeglectfulOwner` ignores them until cascades trigger).
   - Apply **5-digit odometer rollover** logic when total miles cross `100,000` on pre-digital clusters (storing true `ActualMileage` vs. `DisplayedMileage` for future ethics/appraisal mechanics).

### 6.2 Lot-Sitting Degradation

Cars parked on the store's lot experience realistic idle wear (checked daily at midnight in `DailySystem`):
- **Battery drain:** Weak batteries (`Health < 45`) go flat after ~14–21 days unstarted; a porter must jump-start them, or an attempted customer test drive stalls embarrassingly.
- **Visible stall puddles:** Failing `oil_pump_seals`, `water_pump`, `radiator`, or `trans_cooler_fluid` leave visible puddle clues on the stall—rewarding observant players who watch their lot.
- **Weathering:** Uncovered outdoor stalls slowly weather `body_panels_paint` and expose cars to future hail/lot-ding events; indoor showroom/covered bays protect them.

---

## 7. Symptoms, Diagnostics & Misdiagnosis Risk

### 7.1 Observable Symptoms (`symptoms.json`)

Before a car is diagnosed on a lift, auctions, appraisals, stall inspections, and test drives only reveal **observable symptoms**, never the exact broken part ID. Multiple parts intentionally share symptoms:

| Symptom | Plausible Root Part Candidates |
| --- | --- |
| `WhiteExhaustSmoke` | `cylinder_head_gasket`, `radiator` (crack/pressure), `carb_efi` (rich cold choke) |
| `BlueExhaustSmoke` | `block_pistons_rings`, `valvetrain` (valve stem seals), `oil_pump_seals` (turbo seals) |
| `BlackExhaustSmoke` | `carb_efi`, `distributor_ignition`, `exhaust_muffler_cat` |
| `Overheating` | `thermostat_hoses`, `water_pump`, `radiator`, `cylinder_head_gasket` |
| `MilkyOil` | `cylinder_head_gasket`, `block_pistons_rings` (cracked block), `trans_cooler_fluid` (mixed cooler) |
| `EngineKnock` | `rod_main_bearings`, `valvetrain`, `distributor_ignition` (timing ping), `block_pistons_rings` |
| `RoughIdle` | `carb_efi`, `distributor_ignition`, `valvetrain`, `engine_mounts`, `fuel_pump_tank` |
| `HardColdStart` | `battery`, `starter_motor`, `alternator`, `carb_efi`, `fuel_pump_tank`, `distributor_ignition` |
| `OilPuddle` | `oil_pump_seals`, `cylinder_head_gasket`, `rod_main_bearings` (rear main) |
| `CoolantPuddle` | `thermostat_hoses`, `water_pump`, `radiator`, `cylinder_head_gasket` |
| `TransSlip` | `trans_cooler_fluid`, `clutch_torque_converter`, `transmission_core` |
| `GrindingBrakes` | `brakes`, `axle_diff_cv` (wheel bearing) |
| `PullsLeft` | `steering_alignment`, `brakes` (seized caliper), `tires`, `shocks_bushings` |
| `ElectricalFlicker` | `alternator`, `battery`, `wiring_hvac` |
| `SuspensionClunk` | `shocks_bushings`, `steering_alignment`, `axle_diff_cv` |
| `ExhaustNoise` | `exhaust_muffler_cat`, `engine_mounts` |
| `VisibleRust` | `frame_subframe`, `body_panels_paint` |

### 7.2 Diagnostic Rolls, Shop Tools & Misdiagnosis ("Parts Cannon")

When a recon tech inspects a car, each active symptom rolls a diagnosis check:

```
Accuracy = Clamp(
    Symptom.BaseClarity
  + 0.35 * Tech.Skill
  + TechSpecialtyBonus      // e.g. +0.12 if tech matches Engine/Import/Electrical/Body
  + ShopEquipmentBonus      // e.g. +0.15 with Compression Tester / Exhaust Analyzer / OBD Scanner
  + ModelKnowledgeBonus,    // +0.15 if flaw is in SimState.KnownIssues
  0.20, 0.98)
```

Three outcomes:
1. **Accurate Diagnosis:** Correct root part marked `Diagnosed`.
2. **Missed Secondary Fault:** Early/subtle fault stays `Unknown` (may surface later on test drive or post-sale).
3. **Misdiagnosis ("Parts Cannon"):** Tech flags a plausible *wrong* candidate sharing that symptom (e.g., replaces `thermostat_hoses` for \$45 instead of the blown `cylinder_head_gasket`). The player pays for that part and labor, the wrong part becomes fresh, **the real root part remains broken**, and the symptom returns on test drive or as a post-sale comeback.

**Deep Teardown Option:** Players can order a slow, thorough inspection (+2–4 lift hours) on expensive or suspicious cars, pushing diagnostic accuracy near **98%** even for moderate-skill techs.

**Shop Diagnostic Equipment (`objects.json`):** New buildable bay tools (`compression_tester`, `timing_light`, `exhaust_analyzer`, and later-era `obd_scanner`) give concrete mechanical reasons to upgrade the recon bay.

---

## 8. Repair Quality Tiers, Bulletproofing & Recon Policies

### 8.1 Repair Options per Part

| Option | Parts Cost | Labor | Resulting Health & Quirk Effect |
| --- | --- | --- | --- |
| **Salvage / Used** | 0.35× | 1.0× | Restores to `45–75` health; random remaining life; factory quirk remains |
| **Budget Aftermarket** | 0.65× | 1.0× | Restores to `85` health; `1.35×` future wear rate; slight comeback risk |
| **OEM Factory** | 1.00× | 1.0× | Restores to `100` health; factory wear rate; factory quirk **remains** |
| **Upgraded / Bulletproof** | 1.45× | 1.15× | Restores to `100` health; **permanently clears any factory quirk on that part**; raises book value for informed buyers |
| **Rebuild / Machine** | 0.45× | 2.0× | Available on major cores (`cylinder_head_gasket`, `carb_efi`, `transmission_core`); requires skilled tech or sublet |
| **Hack / Patch (Shady)** | 0.15× | 0.4× | Marks `Patched` (`stop-leak`, heavy oil, Bondo); masks symptoms for ~1–3 months while **accelerating real damage 2x**; triggers comeback/legal penalty if caught |
| **Skip** | $0 | 0 | Leaves part as-is (sell As-Is or wholesale) |

### 8.2 Recon Policies & Per-Car Overrides

To keep large lots fast to manage without micromanaging 30 parts per car:
- **Store & Price-Band Policies:** Players set a default `ReconPolicy` globally or per price band (e.g. Budget <\$4,000, Retail \$4,000–\$10,000, Premium >\$10,000):
  1. **Quick Flip:** Fix test-drive/safety blockers only (`BudgetAftermarket` / `Salvage`), skip preventive service.
  2. **Standard Retail:** Fix all diagnosed faults (`OEM` / `BudgetAftermarket` mix), basic oil & coolant service.
  3. **Quality / Bulletproof:** Run Deep Teardown on ambiguous engine symptoms, install `OEM`, auto-upgrade to `Upgraded/Bulletproof` for any `KnownIssue`, and perform overdue preventive timing/fluid service.
  4. **Shady / Band-Aid:** Apply `Hack/Patch` to expensive powertrain/rust failures wherever possible (high comeback & reputation risk).
- **Auto-Wholesale Cutoff Rule:** Configurable threshold (e.g., *"Pause & alert me if estimated recon exceeds 35% of retail value or wipes out projected margin"*) so techs never blindly sink \$2,400 into a \$1,900 car.
- **Per-Car Recon Plan:** Before approving repairs, the player sees each diagnosed item with `[Cost] → [+Retail Value ROI]` and can override any part's repair tier individually.

---

## 9. Content JSON Schema & Sim Codebase Map

### 9.1 Content Files (`game/data/`)

New template/rule files validated on load in `ContentDatabase` + `ContentValidator`:

| File | Purpose |
| --- | --- |
| `nations.json` | Nation definitions (`usa`, `japan`, `europe`, `emerging`), era curves (`1970`, `1980`, `1990`, `2000`), parts cost/lead-time multipliers |
| `company_names.json` | Curated brand prefixes, surnames, badge names, and model name pools per nation (plus optional fixed `--demo` seed names) |
| `body_archetypes.json` | Body classes (`sedan`, `pickup`, `hatchback`, later `wagon`, `minivan`, `suv`, `coupe`), dimensions, curb weight & price envelopes |
| `parts.json` | The 7 systems and 30 parts: base cost, base labor hours, wear rates, service intervals, repair-tier availability, retail value weight |
| `symptoms.json` | Observable symptoms, base clarity, test-drive notice chance, lot-puddle flag, candidate part weights |
| `quirk_templates.json` | Hardware-gated procedural flaw templates (prerequisites, target part, failure curve, mileage window, revision fix chance) |
| `engineering_rules.json` | Physics formula coefficients (HP/torque/MPG curves, thermal/torque/load stress multipliers, cascade probabilities) |

*(Existing `cars.json` and `defects.json` remain during Build 26 migration for backward compatibility and are phased out once `WorldCatalog` + `parts.json` cover all references.)*

### 9.2 Sim Codebase Architecture (`src/DealershipTycoon.Sim/`)

- `Catalog/WorldCatalog.cs`, `WorldCatalogGenerator.cs`, `EngineeringPhysics.cs`, `CatalogTypes.cs`: Procedural manufacturers, engine/transmission/chassis families, model years, quirks, and `KnownIssues`.
- `Vehicles/VehicleComponents.cs`, `PartState.cs`, `CascadeEngine.cs`, `DiagnosticEngine.cs`, `ReconPolicy.cs`: 30-part model, stress/cascade evaluation, symptom generation, diagnostic accuracy & misdiagnosis rolls, repair tier resolution.
- `Inventory/Car.cs`, `CarFactory.cs`, `MarketGuide.cs`: `Car` stores `ModelYearSpecId`, `ActualMileage`, `DisplayedMileage`, `PartState[30]`, `ObservedSymptoms`, and `ReconPlan`; `Car.Condition` becomes a computed property from the 7 system healths.
- `State/SimState.cs`: Adds `CareerSeed`, `Catalog` (`WorldCatalog`), `KnownIssues`, and `ReconPolicies`.
- `Systems/PorterAndReconWork.cs` & `DailySystem.cs`: Recon runs inspection → symptom diagnosis (with misdiagnosis risk) → policy/plan repair execution; midnight runs lot-sitting battery/puddle/weathering ticks.
- `Save/SaveData.cs` & `SaveMapper*.cs`: Bump `SaveData.CurrentVersion` whenever persisted `SimState` fields change, with explicit migration or clear incompatibility handling.

---

## 10. Phased Build Plan (Builds 26–29) & Verification

Each Build commits locally when finished, passes `./tools/dev.ps1 check`, and satisfies `ArchitectureTests.cs` (`internal set`, `IReadOnly*`, IDs-only links, no `System.Random`, deterministic save/load):

1. **Build 26 — Procedural Industry, Engineering Physics & 30-Part Car Core (Sim):**
   - Add JSON rule/template files (`nations.json`, `company_names.json`, `body_archetypes.json`, `parts.json`, `symptoms.json`, `quirk_templates.json`, `engineering_rules.json`).
   - Implement `WorldCatalog` + 1970–1985 pre-game industry generator + `EngineeringPhysics` + 3-layer constrained procedural quirks.
   - Replace flat `Car.Condition`/`Defects` internals with `PartState[30]` + prior-life `CarFactory` + derived `Condition` bridge so existing gameplay/UI keep working.
   - Add the **10,000-car `BalanceReport` Vehicle Realism Audit** (20 seeds × 15 years × 500 cars).
2. **Build 27 — Symptoms, Valuation & Lot Degradation (Sim):**
   - Implement `symptoms.json` + symptom emission on test drives, appraisals, and auction previews.
   - Upgrade `MarketGuide` to price from component health, mileage bands/rollover, known vs. unknown faults, orphan-brand parts scarcity, and `Upgraded/Bulletproof` premiums.
   - Add daily lot-sitting degradation (battery drain, stall puddles, outdoor weathering).
3. **Build 28 — Diagnostics, Misdiagnosis, Repair Tiers & Recon Policies (Sim + Saves):**
   - Implement tech diagnostic rolls, misdiagnosis ("parts cannon"), Deep Teardown inspection, and shop diagnostic equipment (`objects.json`).
   - Implement failure cascades, all 7 repair options (`Salvage` → `Bulletproof` → `Hack/Patch`), store/price-band `ReconPolicies`, Auto-Wholesale cutoff, and `KnownIssues` discovery.
   - Update `SaveData` version & `SaveMapper` for full persistence.
4. **Build 29 — Vehicle Inspector, Recon Plan & Industry UI (Godot):**
   - Two-tier vehicle inspector card (7 system bars + symptoms → expandable 30-part breakdown with spec badge: engine layout, HP, MPG, drivetrain).
   - Recon Plan approval & per-part repair-tier override screen + Policy selector.
   - Dealership "Known Issues" notebook and procedural Manufacturer/Model Encyclopedia window.

### Verification Commands

- Full build, unit tests, and headless Godot demo check: `./tools/dev.ps1 check`
- Statistical realism & economy tuning output: `dotnet test --filter BalanceReport --logger "console;verbosity=detailed"`
