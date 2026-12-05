# Market segments: proposal

Status: **waiting for the owner's yes.** Nothing here is built. Written 2026-12-05.

## What's wrong now

- There are 18 segments: 3 body styles × 3 price bands × domestic or import.
- **6 of the 18 never contain a car.** No sedan or pickup is cheap enough to be "Budget", and no hatchback is
  expensive enough to be a "Grand Tourer" or "Turbo Liftback" (ten generated worlds, model years 1975–1985).
- **Shoppers never look at them.** A shopper asks for a body style (or nothing) and has a budget. Segments only move
  guide and auction prices, so the Market screen doesn't tell you who is coming through the door.
- The names promise things the cars don't have. A "4x4 & Heavy Truck" is any expensive pickup, 4x4 or not.

## The idea to borrow from Automation

Automation sorts the market by **what the buyer needs**, and judges each car on its numbers to see which buyers it
suits, with cheaper and dearer versions of a need. Body shape alone doesn't decide it. I couldn't get its exact list
from its wiki or forum, so this description is from memory and the list below is this game's own, not a copy. A
screenshot of its list would be worth having if you want it closer.

## Proposed list

| Buyer | Wants | Cars that suit, today | Added by a later body style |
|---|---|---|---|
| Budget | Anything that runs and fits the money | Any car priced low enough | |
| Commuter | Cheap to run, reliable | Hatchbacks, small thrifty sedans | |
| Family | Room and reliability | Mid-size and large sedans | Wagon, minivan |
| Premium | Comfort, equipment, a good badge | Expensive sedans | |
| Sport | Power | High power for their weight | Coupe, convertible |
| Work truck | A truck for the job | Two-wheel-drive pickups | Van |
| 4×4 | Goes anywhere | Four-wheel-drive pickups | SUV |

- A car shows **one** of Commuter, Family, Premium, Sport, Work truck or 4×4, worked out from its body, price when
  new, power, weight and drive wheels. Budget is a kind of shopper, not a kind of car: any car cheap enough counts.
- Domestic or import stops being a segment. It still matters when tariff news arrives.
- A test will require every segment to contain cars, so empty ones can't come back.

## What changes in play

The decision it adds: **which kinds of buyers am I stocking for?**

- Shoppers arrive as one of these buyers instead of asking for a body style. The Desk would say "Left: nothing for a
  family" and jump to the auction filtered to family cars.
- The Market screen has 6 car segments instead of 18, and each one's demand drives both prices and who walks in.
- Gas, rate and tariff news move those 6.

## Cost and risk

- Prices, shopper demand and the starting stock all shift, so the balance reports need rerunning and tuning.
- It needs save version 24. Old saves keep their cars; the market history restarts. (Antigravity's planned vehicle
  pack was told to use 24 or later and would take 25.)
- About three Builds: the new segments and Market screen; shoppers shopping by them; Desk, auction and cards.

## Body styles afterwards

Each needs drawings (map and side view), catalog generation and trim names. Suggested order: coupe (gives Sport real
cars), wagon, SUV, van and minivan.

## Questions

1. Is this the right list?
2. Should shoppers shop by these segments instead of body style? I recommend yes; otherwise segments stay a price
   chart.
3. Do you want a new body style as part of this, or after? I recommend after.
