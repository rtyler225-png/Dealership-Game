# UI overhaul, the tow truck, the Desk, the Wiki and staff

Asked for by the owner on 2026-12-06 after a playtest: the tow truck should be a vehicle you own and maintain, the
Dealership Desk and the Wiki feel clunky and look different from the other windows, and staff should show skills,
experience and personality at a glance, with green for good, yellow for mixed and red for bad.

Status as of 2026-12-10, checked against `docs/builds.md` and the code (not on screen):

| Request | Status | Where |
| --- | --- | --- |
| Staff colours and visible traits | Built | Build 137 |
| Policies in tabs, trade-in terms, sandbox in Settings | Built | Build 138 |
| Desk tab strip in the dock's look | Built | Build 138 |
| Spreadsheet lists (Shift-click multi-sort, show/hide columns) | Built; column resize and reorder added later | Builds 139, 153 |
| Wiki redesign | Built, in a different shape from the proposal (section 3) | Build 140 |
| Staff skills, experience, interviews | Built (section 4) | Build 158 |
| Tow truck as a vehicle | Built (section 1) | Build 159 |
| Bankruptcy: a bankrupt store paying wages forever | Built as a true Game Over | Build 160 |
| **Desk redesign** | **Not built** (section 2) | |

## 1. The tow truck as a vehicle: built in Build 159 (Save v32)

You buy a rough ($1,800) or good ($3,600) used truck in Policies, Store loans. It is a real service vehicle on the lot:
never for sale, parkable, inspectable, repairable and sellable. Porters drive it on same-day repossessions, adding
miles and wear. If it is down (flat battery, in the shop, condition under 25 or failed running gear) the repossession
goes to the $300 tow company instead. Cars has a Service vehicles filter.

The proposal asked for a good truck at $4,500; it was built at $3,600. You can own only one ("You already own a tow
truck"), which was the recommendation.

## 2. The Dealership Desk: still a proposal

Since this was written the Desk gained alerts and links (Builds 142, 150, 155, 172) but kept its layout. What I could
see from the code, without having seen it on screen:

- Its tab strip used Godot's stock look; Build 138 fixed that.
- It mixes three kinds of list (owner actions, trading history, the sales floor) with different columns and different
  ways to open something.

Proposed, awaiting the owner's yes:

- **A strip of four figures at the top** that never moves: cash, cars on sale, shoppers on the lot and today's sales.
  Green, yellow or red depending on whether each is healthy.
- **Three tabs, each laid out like Staff and Cars**: a sortable list on the left, a detail card on the right with its
  one main button. Today (what needs you), History (what happened) and Sales floor (who is shopping).
- **Today as cards**: one card per thing that needs you, with a coloured left edge (red can't wait, yellow soon,
  green is good news) and one button that opens the right window. No hidden menus.

The owner has not said what annoys them most about it; ask before starting.

## 3. The Wiki: built in Build 140, differently from the proposal

Built: an article-first reading view, global search, Back and Home, a **Show database / Hide database** panel on the
left that keeps its filters and selection, and linked article tables for makers, models, specs, staff and events.
Cars show their paint; models and trims use a neutral colour. Employee and customer portraits are a future feature.

The earlier proposal also asked for a category list instead of a drop-down, a clickable trail
("Home > Cars > 1983 Maker Model"), coloured fact cards (green good, red poor) and a home page of tiles. I have not
checked which of those exist. Ask the owner after they have played it.

## 4. Staff: built in Build 158 (Save v31)

Skills are 0 to 100 with role sub-skills (selling, negotiation, diagnostics, repair, driving), candidates carry
experience years, and un-interviewed applicants show only a noisy resume range and hide their second trait until you
interview them. There are 17 role-scoped traits, and skills grow from closed deals, repairs and car moves. This
replaced the 1 to 5 bar I built in Build 137, and the green, yellow and red colouring carries over to the 0 to 100
skill (`StaffWindow` still uses `UiTheme.Rate`). Not seen on screen.
