# Easy to pick up, deep underneath

Owner feedback (2026-12-03, first look at Builds 18-38): too technical and too much like a real dealership. The money
side is the most confusing, and the game is hard to get into unless you already know the car business. The goal is
to be easy to pick up and play, and deep and complex once you get into the weeds.

The rule from here on: **keep the deep simulation, simplify what's on top of it.** The sim stays as detailed as it is.
What changes is what the player has to read, understand and decide before they can have fun.

## What a new player sees today (Build 38, seed 3)

- **HUD, top left:** "Floorplan $20,250 of $60,000" and "[Market M] 10.5% prime · Steady Spring". That's two
  finance terms on the first screen.
- **Car card:** the top half is the drivetrain spec (HP, MPG, layout), then "Segment: Import GT & Sport Hatches", then
  7 health bars that are all "?" on an uninspected car. The answers to "what did I pay, what's it worth, what will I
  make" are below that, along with an ROI line ("Fix $X (Nd lead, $Y carry) -> ... retail vs ... wholesale").
- **Finances:** the first number is construction spending. Floorplan, interest, buyer fees and arbitration all
  get their own lines, but nothing answers "am I making money?"
- **Seven screens in the bottom bar** (Inventory, Auction, Staff, Recon, Finances, Makers, Market), all available
  on minute one.
- **Jargon in UI strings:** recon (46 uses), wholesale (20), book (13), reserve (11), floorplan (11), diagnose (9),
  interest (7), arbitration (7), segment (6), sublet (5), index (5), allowance, ACV, OEM/aftermarket, prime, ROI, lien.

## Tone (owner feedback, Build 51)

Write for a capable adult who is new to the car trade. Explain dealer jargon (floorplan, ACV, recon, reserve) and how
the game's mechanics work (proxy bidding, fee bands, what Skip does to a repair). Never explain everyday words or
the obvious: what cash or profit is, that higher numbers are better, what an Accept button does. Summary screens
show real numbers, not lessons. Depth stays one click away (sections, list pages, hover terms) for players who
want it.

## Three layers

1. **Surface (everyone, from minute one).** Every screen opens with the one thing you need, in plain words. A car's
   card leads with *Paid · Worth about · Asking · You'd make*, then a suggested next step ("Fix it up first",
   "Ready to sell", "Sell it to a dealer now"). Money shows as one profit number that already counts fees,
   interest and repairs.
2. **Details (one click, for the curious).** "More ▸" sections hold everything that's there today: the part-by-part
   health, the price breakdown, fees by price band, lead times, the market index. Every term has a tooltip with a
   one-line explanation and why it matters.
3. **Levers (when you're ready).** Staff handle the deep systems on sensible defaults: salespeople handle trades,
   the tech follows a standard fix-up policy, parts are ordered automatically. The player can step in and override
   (take over a deal, edit a repair plan, set reserves). The depth becomes optional skill, not required chores.

## Plain-language names (proposal; the code keeps its names)

| Today | Shown as | Tooltip explains |
|---|---|---|
| Floorplan | Car loan | The bank pays for your cars; you pay it back when each sells, plus interest every day it sits. |
| Prime / interest | Interest rate | What the car loan costs per year. |
| Recon | Fix-up (the Shop) | Repairs and cleaning before a car goes on sale. |
| Wholesale | Sell to a dealer | Quick cash, below what a customer would pay. |
| Book / guide | Guide price | What the price guide says a car like this sells for. |
| ACV | What it's worth to you | |
| Allowance | Your offer for their car | |
| Reserve | Minimum price | |
| Arbitration | Return it | |
| Sublet | Send to a specialist | |
| Segment | Type | |
| OEM / aftermarket / rebuild | Best / Cheap / Rebuilt parts | |
| ROI | Fix or sell? | |
| Lien / payoff | Still owes on it | |

## Unlock the systems as the store grows

These are available from the start: buying at auction, pricing, selling, a basic fix-up, and hiring.

Everything else appears with a one-time intro card the first time it becomes useful:

| System | Appears when |
|---|---|
| Market screen | The first month ends |
| Parts Room and parts stock | First parts wait |
| Specialist shops | First car the tech can't handle well |
| Selling at auction | A car has sat 10+ days |
| Trade-in negotiation | First trade deal you open |
| Repair plans | You open the Shop the second time |

The systems run underneath either way. Unlocking only decides when the screens and buttons show up.

## Builds

- **Build 39: plain words and summary first.**
  - Rename pass on UI strings, using the table above.
  - HUD shows cash and car loan, with the market details moved into a tooltip.
  - The car card leads with a summary block and a suggested next step; specs and parts move under "More ▸".
  - Finances opens with "This month: N sold, profit $X" and the full breakdown below it.
  - A glossary tooltip helper is used everywhere.
- **Build 40: auction inspect fix; tips point at buttons** (owner playtest).
- **Build 41: window rework pilot: Cars and Auction.** The owner found the window contents hard to navigate, so this
  comes before autopilot. Every list screen gets the same shape:
  - One plain sentence at the top saying where things stand.
  - A short list on the left with 3 or 4 plain columns, one of them a status or next step.
  - The picked item's details on the right: what it is, one suggested next step in a highlighted box, then the 1 to 3
    buttons that matter.
  - Everything else in collapsible sections that start closed.
  - No key hints in button labels (they move to tooltips), and no "·"-crammed strips.
  - Buttons that can't apply are hidden. When one is greyed out, hovering says why.
- **Build 42: World Wiki.** Linked maker and model histories, engine/transmission pages, rival dealer profiles and
  auction records, published recalls/bulletins and shop findings. Replaces Makers; keeps the C shortcut.
- **Build 43: specialist repair clarity** (owner playtest). Show repair coverage, up-front price, time away,
  and unavailable reasons beside explicit send-for-repairs buttons; no hover needed to understand the action.
- **Build 44: the same shape for Staff, Shop, Market, Money and the Deal screen**, after the owner plays the pilot
  and wiki. The wiki already has its own browse-and-page layout.
  - Implemented: Staff has employee/candidate lists and one person's details; Shop has a car list and one repair
    plan, with approval first and dropdown repair methods. Tools, stock and spending defaults stay in closed sections.
  - Money separates overview, cash flow, car results, recent payments and store policies. Market shows one car
    type or part category with its explanation and full purchase prices beside the actions.
  - Deal keeps offer, mood, profit and negotiation actions together; trade-in terms sit alongside in a scrolling panel.
- **Build 45: comprehensive live Wiki database and world log** (owner priority).
  - Sortable models/model years, makers, hardware, rivals, current cars, staff, parts, markets, notices and findings.
  - Maker/body/year/production filters, numeric column sorting, paginated results and linked detailed pages.
  - Saved career-event archive and public industry chronology; refreshes while open as the world advances.
- **Build 46: repair queue feedback and inspection-state fix** (owner bug report).
  - Confirm successful repair requests, open Shop at the selected car, show paused/closed/queued states, retain
    inspection status after work finishes, and protect existing estimates/parts orders from accidental reinspection.
- **Build 47: main menu and early/mid/late playable scenarios** (owner priority).
- **Build 48: staff breaks fix** (owner bug report: rough days "with no break room" in a store that had one).
- **Build 49: the unlock system with intro cards** (New Game only; the autopilot defaults already existed). Market tab waits for the first month; other systems get a one-time card.
- **Build 50: first-week goals** (done: six goals with Show me buttons, New Game only; see builds.md).
  - A short list of goals that teaches the loop: buy 3 cars, sell one for a profit, fix one up, make $2,000 profit.
  - Each goal points at the button that does it.
  - Replaces the current tip ticker.
- **Build 52: bulk actions** (owner request: "select multiple cars at once, and queue them all for inspection and
  repairs"). Tick cars in Cars to fix up, inspect, approve, reprice, auction or wholesale them together; Approve all
  in Shop. Rule going forward: any action a player repeats car by car gets a bulk form where it makes sense
  (including moving cars between stalls in Build 64).
- **Build 53: bulk bidding at the auction** (owner request). Tick cars and leave a max bid on each at a % of what
  dealers usually pay.
- **Build 54: Shift/Ctrl-click picking** (owner: no tick boxes). Click, Ctrl-click and Shift-click pick cars like a file list.
- **Build 55: more bulk actions.** Inspect several auction cars, jump-start or take back several cars, order
  several factory cars of one model.
- **Build 58: staff needs fix and the game log** (owner report). Needs pause while walking; mechanics break mid-job.
- **Build 59: trims** (owner request). 1-4 trims per model year with factory equipment, shown in the Wiki. Options per
  car and equipment preferences come later (full-game-plan.md section 4.7).
- **Build 63: mixed parts orders.** Set quantities across part types in Market and buy all of them at once.
- **Build 64: bulk parking moves.** Pick cars, then choose the first empty parking space on the lot. Nearby
  empty spaces fill with the other picked cars.
- **Builds 65–66: contextual actions.** Right-click a car, list row, placed object, or other item with actions.
  Keep primary controls visible and put secondary actions in the shared menu. Use a visible Actions button where
  controls moved out of a panel. Confirm dealer sales, staff dismissal, demolition, and walking away from a deal.
- **Build 67: return links.** Auction, Cars, Shop, and Wiki can link to a specific item. Returning restores the
  source selection, sort or filter, and scroll position where applicable.
- **Build 68: stable live lists.** Keep the first visible row in place when the data changes, and reveal the
  selected row when an action opens a linked car or repair plan.
- **Build 69: map shortcuts and overnight skip.** Double-click cars and people to find them. Use 8× speed or
  skip to the next opening once the lot clears.
- **Build 70: Dealership Desk.** See outstanding work across the whole store and open the relevant record.
  Review the last seven trading days from the same panel.
- **Build 71: stock search and filters.** Find stock by name or status and limit bulk work to the displayed results.
- **Build 72: named saves.** Keep separate checkpoints and use Continue to resume the most recent readable save.
- **Build 73: persistent Desk button and actionable alerts.** Open the Desk from either dock mode. Take care
  of flat batteries in place, or follow theft, repair, and parking alerts to their records.
- **Build 74: resizable panels and display settings.** Drag a panel's lower-right grip and choose a window
  resolution or scale under Settings. Closed, empty lots advance automatically to the next opening.
- **Build 75: proactive sales and clearer Desk.** Watch live customer assistance on Sales floor, use Needs
  attention for owner actions, and open inspections and technician work from Repairs.
- **Later (owner request): Buy Here Pay Here.** In-house customer loans, collections and repossessions; turns the
  Route 9 Motors scenario into a true BHPH lot. Design in [full-game-plan.md section 10.1](full-game-plan.md), roadmap Phase 5b.
- **Later (owner request): auction houses that unlock over time.** Start with one general local auction with
  limited options. Unlock a scrap yard, repo, regional, salvage, collector and supercar houses as the store grows.
  Each house has its own stock, risks and rivals. Design in [full-game-plan.md section 8.5](full-game-plan.md),
  roadmap Phase 4b.

## Not changing

The vehicle simulation, hidden information, markets, parts, auctions and trade-in maths stay as they are. Balance is
only touched where a default changes (for example, staff now handle something automatically). Each build checks it
against a same-RNG baseline.
