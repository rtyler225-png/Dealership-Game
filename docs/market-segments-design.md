# Buyer demographics

Status: **built** (Builds 124–126), approved by the owner on 2026-12-05. "Later" below arrives with new body styles.

## What's wrong now

- There are 18 segments: 3 body styles × 3 price bands × domestic or import.
- **6 of the 18 never contain a car.** No sedan or pickup is cheap enough to be "Budget", and no hatchback is
  expensive enough to be a "Grand Tourer" or "Turbo Liftback" (ten generated worlds, model years 1975–1985).
- **Shoppers never look at them.** A shopper asks for a body style (or nothing) and has a budget. Segments only move
  guide and auction prices, so the Market screen doesn't tell you who is coming through the door.
- The names promise things the cars don't have. A "4x4 & Heavy Truck" is any expensive pickup, 4x4 or not.

## The list, from Automation's demographics

The owner supplied Automation's 60 demographics (from spinthewheel.app/automation-car-demographics). Most of them
are one need repeated at different price levels (Family Budget, Family, Family Premium). **This game doesn't need
those:** every shopper already has a budget, so a poor family and a rich family are the same demographic with
different money.

### Now, with sedans, hatchbacks and pickups

| Demographic | Wants | Cars that suit | Covers Automation's |
|---|---|---|---|
| Commuter | Cheap to run, reliable | Hatchbacks, small thrifty sedans | City, City Eco, Commuter |
| Family | Room and reliability | Mid-size and large sedans | Family |
| Premium | Comfort, equipment, a good badge | Expensive sedans | Premium, Luxury |
| Sport | Power and handling | High power for their weight | Sport, Light Sport, Fun, Family Sport |
| Utility | A truck for the job | Two-wheel-drive pickups | Utility |
| Offroad | Goes anywhere | Four-wheel-drive pickups | Offroad, Offroad Utility |

### Later, each arriving with its body style

| Demographic | Needs | Covers Automation's |
|---|---|---|
| Muscle | Coupe | Muscle, Pony |
| GT | Coupe | GT |
| Convertible | Convertible | all the Convertible ones |
| Family Utility | Wagon, minivan, SUV | Family Utility, Utility Sport |
| Delivery | Van | Delivery, Light Delivery |

### Left out

Track, Super, Hyper, Heavy Delivery, Heavy Utility and Passenger Fleet. A small 1985 lot wouldn't stock those cars;
fleet sales could return as contracts much later.

## How it works

- A car shows **one** demographic, worked out from its body, price when new, power, weight and drive wheels.
- A shopper has a demographic and a budget. Some are open to anything, as 3 in 10 are today.
- Domestic or import stops being a segment. It still matters when tariff news arrives.
- A test will require every demographic to contain cars, so empty ones can't come back.

## What changes in play

The decision it adds: **which buyers am I stocking for?**

- The Desk would say "Left: nothing for a family" and open the auction filtered to family cars.
- The Market screen has 6 demographics instead of 18 segments, and each one's demand drives both prices and who
  walks in.
- Gas, rate and tariff news move those 6.

## As built

- Cut-offs are constants in `Market/Demographics.cs`: sport at 42 horsepower per 1,000 lb, premium sedans at $15,500
  new, commuter sedans under $11,000 and at least 22 mpg. Pickups are Utility or Off-road by drive wheels.
- `game/data/segments.json` holds each demographic's text, share of buyers, supply weight and sensitivities.
- Used-car supply is weighted because family sedans were only about 6% of what the world generated. It's about 13%
  now, against 20% of the shoppers who want one thing.
- Family shoppers bring 35% more money than a typical walk-in and premium shoppers 80% more (Build 127, the
  owner's call). The "no rich and poor versions" idea above still holds; the kinds just differ in what they can spend.
- Import taxes became a small factor on each imported car (`importTariffPriceWeight`).

## Body styles afterwards

Each needs drawings (map and side view), catalog generation and trim names. Suggested order: coupe (adds Muscle and
GT, and gives Sport real cars), wagon, SUV, van and minivan, convertible.
