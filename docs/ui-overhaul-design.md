# UI overhaul and the tow truck as a real vehicle

Proposal for the owner's approval. **Nothing in sections 1 to 3 is built yet.** Asked for on 2026-12-06 after a
playtest: the tow truck should be a vehicle you own and maintain, the Dealership Desk and the Wiki feel clunky and
look different from the other windows, and staff should show skills, experience and personality at a glance, with
green for good, yellow for mixed and red for bad.

Built already, in Builds 137 and 138: the staff colours and always-visible traits, the Policies window regrouped
into tabs, trade-in terms, the sandbox switch moved to Settings, and the Desk's tab strip restyled to match the
dock's tabs.

## 1. The tow truck as a vehicle (proposed Build 139)

**The decision:** a truck that costs money to keep (parking, wear, repairs, a porter's time) against a tow company
that charges per job.

- **Buying.** Policies, Store loans, "Buy a tow truck" opens a short choice of two used trucks: a rough one for about
  $1,800 and a good one for about $4,500, each a real vehicle with its own mileage, condition and hidden faults
  (the same engine as stock cars). You see what you can see about any car; a shop inspection finds the rest.
- **Owning.** The truck is a car on your books marked as a service vehicle: it is never for sale and never counts as
  stock, but it needs a parking space (an Off sale one is enough), loses value as it ages, and shows up in Cars
  under its own filter so you can open its card, repair it, clean it or sell it.
- **Using.** A repossession sends a porter in the truck. The trip takes the porter away from moving cars for part of
  a day, adds miles and wear to the truck, and costs fuel (about $50). Each trip can wear a part out.
- **Breaking down.** A truck in poor condition, or with a failed part, can't do the job: that repossession goes to
  the tow company at their price and delay, and the Desk says why. Fix the truck in the shop and it works again.
- **Selling it.** You can sell it, or let a bad one go, like any other vehicle. Selling it puts you back on the tow
  company.

Needs a save version bump (a service flag on the car). The balance check changes to count the truck's repairs and
the porter's time, so it tells you whether owning one beats paying per job at the loan volumes a store really has.

Open question for you: one truck only, or can you own several (one per porter)? Recommended: one.

## 2. The Dealership Desk (proposal)

What I can see from the code, without having seen it on screen:

- It used Godot's stock tab strip, so it looked different from every other window. This is already fixed: it now
  uses the dock's look.
- It mixes three kinds of list (owner actions, trading history, the sales floor) with different columns and different
  ways to open something.

Proposed:

- **A strip of four figures at the top** that never moves: cash, cars on sale, shoppers on the lot and today's sales.
  Green, yellow or red depending on whether each is healthy.
- **Three tabs, each laid out like Staff and Cars**: a sortable list on the left, a detail card on the right with its
  one main button. Today (what needs you), History (what happened) and Sales floor (who is shopping).
- **Today as cards**: one card per thing that needs you, with a coloured left edge (red can't wait, yellow soon,
  green is good news) and one button that opens the right window. No hidden menus.

## 3. The Wiki

Build 140 implements the playtest request for an article-first wiki. It has a collapsible left database,
global search, linked article tables, and top-down previews for individual cars, models, and trims.
Employee and customer profile portraits are planned for a future iteration.

### Earlier proposal

What I can see from the code: four rows of controls (Back, Home, World log, category, filter, Search all, maker, body,
production, years, Clear filters, page buttons) sit above the content, and the same row is shown for every category,
including ones where filters mean nothing.

Proposed:

- **A category list down the left** (Cars, Makers, Engines, Transmissions, Chassis, Rivals, World log, and so on)
  instead of a drop-down, so everything in the Wiki is one click away.
- **One search box** at the top. Filters appear only for the categories they make sense for, and fold away into a
  "Filters" section with a count of what is on ("3 filters").
- **A trail instead of Back and Home**: "Home > Cars > 1983 Maker Model", each part clickable.
- **Articles with fact cards**: the numbers a page is about as a small coloured table (green is good for that car, red
  is poor), then the text.
- **A real home page**: tiles for the things people look for, such as "What is my car worth?" and "Who sells what?".

## 4. Staff: what is built and what is not (Build 137)

Built: skill as a coloured five-step bar and a number; the specialty and each personality trait always on show, each
coloured by what it does (green helps, red hurts, yellow does both); a Skill column in the list; for employees, the
needs coloured by how urgent they are.

Not built, because the game does not have the data: **experience**. A candidate has no work history in the game, so
there is nothing honest to show. The proposal waiting for your yes (see the earlier staff idea in the handoff) adds
a years-of-experience figure and a few separate skills (selling, haggling, repair, speed) to each candidate, some of
them hidden until you interview them. That is a save change and touches how sales and repairs are worked out, so it
deserves its own go-ahead.
