# Buy Here Pay Here: build plan

Status: **step 1 of the build order is built** (Build 129), approved by the owner on 2026-12-05. Steps 2 to 4 are not
built. This narrows section 10.1 of the
[full game plan](full-game-plan.md) to what the [single-lot 1.0 gate](full-game-plan.md#single-lot-10-release-gate)
needs.

## The decision

Who do you lend to, and how much must they put down: a cash buyer's money today, or more money over 24 days from
someone who may stop paying.

## How a loan works

- Lending is off until you turn it on. Then people who can't pay cash or get a bank loan start coming in. They are
  extra shoppers, so a store that doesn't lend sells exactly as it does today. They take any kind of car and, paying
  over time, look at dearer ones than their pocket would buy outright.
- You set two things: the weakest buyer you'll take (**Fair**, **Shaky** or **Bad** credit) and the smallest down
  payment (a percentage you can type).
- Your salespeople write the loan on those terms. A loan buyer doesn't haggle: the price is the asking price plus
  10%, plus an 8% charge on the amount borrowed.
- Six payments, one every 4 days (twice a game month).
- The bank gets paid for the car the day it leaves, as with any sale, so a loan sale takes money out of your pocket
  first. Salespeople won't write a loan your cash can't cover.
- A buyer who misses two payments gets the car repossessed for a $200 fee. About 6 times in 10 it comes back, worn
  and needing the shop, and you can sell it again. Otherwise it's gone.
- A **Loans** page under Money lists every loan: who, which car, what you've collected, what is still owed, the next
  payment and who is late.

## One example

A used car you paid $2,350 for, asking $3,250.

- **Cash buyer:** about $3,090 after haggling. About $740 profit, today.
- **Your loan, 20% down:** $715 down, then 6 payments of $515. About $1,455 profit if every payment arrives. On the day
  of the sale your cash drops $1,635, and you are not ahead until the fourth payment, 16 days later.

## Average profit on one loan

The estimate the plan was approved on, for the car above; compare with $740 for a cash sale. The built game measured
within about $50 of it over 1,500 loans of each kind (`StoreLoanBalanceReport`).

| Buyer's credit | 10% down | 20% down | 30% down |
|---|---|---|---|
| Fair  | $1,125 | $1,200 | $1,260 |
| Shaky | $530 | $780 | $985 |
| Bad   | loses $190 | $280 | $655 |

It assumes that at 20% down about 14% of Fair, 38% of Shaky and 66% of Bad buyers stop paying, mostly early, and that a recovered car is worth a bit over half of what you paid.

So lending to good buyers pays, lending to bad buyers with little down does not, and the middle depends on whether
that car would have sold for cash anyway. Strict terms also turn people away: fewer shoppers can put 30% down.
All of these numbers are starting guesses to be tuned.

## Build order

1. **Loans from start to finish:** the two settings, loan shoppers, the sale, payments, automatic repossession and
   the Loans page. This is the first thing to playtest. The balance test is written first and checks that, over many
   seeded loans, Fair buyers beat a cash sale, Bad buyers at 10% down lose money, and lending lowers cash before it
   raises it. Needs a save version bump.
2. **Late payers:** for each late loan, or all selected, give more time or repossess now. Repossessing costs a little
   reputation; a paid-off loan earns a little.
3. **Sell loans for cash:** a finance company buys the loans you select for less than they are still owed.
4. **Route 9 Motors** starts as a Buy Here Pay Here lot.

## Left out of section 10.1 on purpose

- **A collections clerk and "how hard to push".** Giving more time or repossessing already is that choice.
- **Buyers walking in to pay.** Money arrives at the start of the day. It can be added later for looks.
- **An interest rate setting and a state limit.** Game months are 8 days, so a real yearly rate would come to a few
  dollars. The down payment and credit settings carry the decision.
- **Credit score numbers.** Three words are enough to choose by.
- **Loan terms in the Deal window.** The two settings apply to every sale, so there is nothing to haggle.
