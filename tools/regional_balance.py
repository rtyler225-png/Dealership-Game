"""Build the Regional balance tables from detailed English dotnet test logs."""

import argparse
from dataclasses import dataclass
from decimal import Decimal
from pathlib import Path
import re
from statistics import mean, median


CAREERS = {
    "Regional_six_year_growth_validation": "Auctions",
    "Regional_six_year_store_loans_with_auction_only": "+ lending",
    "Regional_six_year_factory_restocking_without_store_loans": "+ factory",
    "Regional_six_year_factory_restocking_with_store_loans": "+ factory and lending",
    "Regional_six_year_delayed_advertising_with_factory_and_lending": "+ factory, lending and ads from month 7",
}
SEEDS = (17, 29, 47)
AD_SEEDS = (*SEEDS, *range(101, 109))
TIMING = "Regional_held_stock_ad_timing"
SELECTION = "Regional_inspection_selection_comparison"
COMBINED = "Regional_held_stock_inspection_priority"
FACTORY_ONLY = "Regional_held_stock_factory_only"
LENDING_ONLY = "Regional_held_stock_lending_only"
MANAGED = {
    (COMBINED, False): "Auctions",
    (LENDING_ONLY, False): "+ lending",
    (FACTORY_ONLY, False): "+ factory",
    (TIMING, "null"): "+ factory and lending",
}
INSPECTIONS = {
    ("Regional_six_year_growth_validation", False): "Original",
    (SELECTION, "Filter"): "Filter only",
    (SELECTION, "HeldFirst"): "Held first only",
    (COMBINED, False): "Held first and filter",
}
ORIGINAL = "Regional_ad_ramp"
PRIORITY = "Regional_held_stock_ad_ramp"
SLOW = "Regional_held_stock_six_month_reach"
HOLDOUT = "Regional_advertising_holdout"
LONG_REACH = "Regional_six_year_gradual_reach"
HOLDOUT_SEEDS = range(201, 213)
RAMP_MONTHS = {ORIGINAL: 3, PRIORITY: 3, SLOW: 6, HOLDOUT: 6, LONG_REACH: 6}
SCHEDULES = {"null": "No ads", "0": "Opening day", "6": "Month seven"}


@dataclass
class Run:
    midyear: int
    equity: list[int]  # Opening equity followed by annual closing balances.
    sales: list[int]
    analytics_by_day: dict[int, int]
    closing_cash: int | None = None
    closing_worth: int | None = None
    receivable: int | None = None
    average_profit: int | None = None
    write_offs: int | None = None
    towing: int | None = None
    loans_written: int = 0
    arrivals: tuple[int, ...] = ()
    available: tuple[Decimal, ...] = ()
    repair: tuple[Decimal, ...] = ()
    held: tuple[Decimal, ...] = ()

    @property
    def analytics_midyear(self):
        return self.analytics_by_day.get(48)

    def first_double_month(self):
        """First month-end at twice opening net worth in a complete one-year run."""
        for month in range(1, 13):
            if self.analytics_by_day[8 * month] >= 2 * self.equity[0]:
                return month
        return None


def read_runs(paths):
    runs = {}
    for path in paths:
        log = path.read_text(encoding="utf-8-sig")
        if "Test Run Successful." not in log:
            raise ValueError(f"{path} is incomplete or failed")
        for case in re.split(r"(?m)^ +Passed .*?PlaythroughReport\.", log)[1:]:
            name = case.split("(", 1)[0]
            managed = name in (TIMING, COMBINED, FACTORY_ONLY, LENDING_ONLY)
            if name not in CAREERS and name not in RAMP_MONTHS and not managed and name != SELECTION:
                continue
            if name == TIMING:
                timing = re.search(r"monthsBeforeAdvertising: (null|0|6)\)", case.splitlines()[0])
                if timing is None:
                    raise ValueError(f"Unknown advertising schedule in {path}")
                schedule = timing[1]
            for run in case.split("== regional_late seed ")[1:]:
                header = run.splitlines()[0]
                seed = int(header.split(",")[0])
                ramp = name in RAMP_MONTHS and f"experimental linear ad ramp over {RAMP_MONTHS[name]} months" in header
                variant = schedule if name == TIMING else ramp
                if name == SELECTION:
                    policy = re.search(r"policy: (Filter|HeldFirst)\)", case.splitlines()[0])
                    if not policy:
                        raise ValueError(f"Unknown inspection policy in {path}")
                    variant = policy[1]
                key = (name, seed, variant)
                if key in runs:
                    raise ValueError(f"Duplicate run {key}")
                if "auction bid 110%" not in header or "8% markup" not in header:
                    raise ValueError(f"Unexpected bid or markup in {header}")
                factory = "factory" in name or name in RAMP_MONTHS or name == TIMING
                lending = name not in (SELECTION, COMBINED, FACTORY_ONLY, "Regional_six_year_growth_validation",
                                       "Regional_six_year_factory_restocking_without_store_loans")
                ad_month = 1 if name in RAMP_MONTHS else None
                if name == "Regional_six_year_delayed_advertising_with_factory_and_lending":
                    ad_month = 7
                if name == TIMING:
                    ad_month = None if schedule == "null" else int(schedule) + 1
                both = managed or name in (PRIORITY, SLOW, HOLDOUT, LONG_REACH)
                # Early combined-policy logs used one phrase for both flags.
                legacy = "inspect oldest eligible held cars first" in header
                if ((legacy or "inspect oldest held cars first" in header) != (both or variant == "HeldFirst")
                        or (legacy or "skip queued" in header) != (both or variant == "Filter")
                        or ("experimental" in header) != (variant is True)):
                    raise ValueError(f"Unexpected inspection or advertising policy in {header}")
                if factory != ("replenish up to 24 new cars" in header) or (
                    lending != ("Fair credit or better, 35% down, 24% APR" in header)
                ):
                    raise ValueError(f"Unexpected stock or loan policy in {header}")
                for campaign in ("Highway Billboard", "Radio & Newspaper"):
                    starts = re.findall(campaign + r" from month (\d+)", header)
                    if starts != ([str(ad_month)] if ad_month else []):
                        raise ValueError(f"Unexpected campaign in {header}")
                data = run.replace(",", "")
                result = re.search(r"result: equity (\d+) -> (\d+) \([^)]*\) (\d+) sold", data)
                days = {int(day): int(value) for day, value in
                        re.findall(r"day +(\d+): cash +[-\d]+ +equity +(\d+)", data)}
                years = re.findall(r"year (\d+): equity (\d+) gain (-?\d+) \([^)]*\) (\d+) sold", data)
                if not result or 48 not in days or int(result[1]) != 750000:
                    raise ValueError(f"Missing checkpoint or unexpected opening in {key}")
                equity = [int(result[1])]
                sales = []
                if name in CAREERS or managed or name in (LONG_REACH, SELECTION):
                    for year, value, gain, sold in years:
                        if int(year) != len(equity) or int(value) - equity[-1] != int(gain):
                            raise ValueError(f"Inconsistent year {year} in {key}")
                        equity.append(int(value))
                        sales.append(int(sold))
                    if len(equity) != 7:
                        raise ValueError(f"Expected six years in {key}")
                else:
                    if set(days) != set(range(8, 97, 8)):
                        raise ValueError(f"Expected a full advertising year in {key}")
                    equity.append(days[96])
                    sales.append(int(result[3]))
                if sum(sales) != int(result[3]):
                    raise ValueError(f"Annual sales do not match total sales in {key}")
                if equity[-1] != int(result[2]):
                    raise ValueError(f"Closing equity mismatch in {key}")
                checkpoints = re.findall(r"day +(\d+):.*\n +Analytics net worth (-?\d+)", data)
                if name in RAMP_MONTHS:
                    required = [48] if name == LONG_REACH else list(range(8, 97, 8))
                    if ([int(day) for day, _ in checkpoints] != required or
                            "opening: equity 750000 Analytics net worth 750000" not in data):
                        raise ValueError(f"Unexpected Analytics checkpoints or opening net worth in {key}")
                runs[key] = Run(days[48], equity, sales, {int(day): int(value) for day, value in checkpoints})
                if (name, variant) in MANAGED:
                    closing = re.search(r"year 6: equity .* sold cash (-?\d+)(?: (\d+) receivable)?\n"
                                        r" +Analytics net worth (-?\d+)", data)
                    if not closing or (closing[2] is not None) != lending:
                        raise ValueError(f"Missing or inconsistent closing balances in {key}")
                    runs[key].closing_cash = int(closing[1])
                    runs[key].receivable = int(closing[2] or 0)
                    runs[key].closing_worth = int(closing[3])
                    profit = re.search(r"sold \(avg profit (-?\d+)\)", data)
                    if not profit:
                        raise ValueError(f"Missing sale profit in {key}")
                    runs[key].average_profit = int(profit[1])
                    traffic = re.findall(
                        r"year (\d+): equity .*\n +Analytics net worth .*\n"
                        r" +(\d+) arrivals ([\d.]+)% sales per arrival .*\n"
                        r" +[1-9]\d* open-hour samples \d+ empty averages: ([\d.]+) for sale "
                        r"([\d.]+) in repair or queue ([\d.]+) held outside repair", data)
                    if [int(t[0]) for t in traffic] != list(range(1, 7)):
                        raise ValueError(f"Missing annual traffic or inventory in {key}")
                    for sold, (_, visits, rate, _, _, _) in zip(sales, traffic):
                        if int(visits) <= 0 or abs(100 * sold / int(visits) - float(rate)) > 0.005001:
                            raise ValueError(f"Inconsistent sales per arrival in {key}")
                    runs[key].arrivals = tuple(int(t[1]) for t in traffic)
                    runs[key].available = tuple(Decimal(t[3]) for t in traffic)
                    runs[key].repair = tuple(Decimal(t[4]) for t in traffic)
                    runs[key].held = tuple(Decimal(t[5]) for t in traffic)
                    if lending:
                        losses = re.search(r"store loan default write-offs: (-?\d+) net of recovered cars", data)
                        fees = re.search(r"money by category: .*Repossession -(\d+)", data)
                        loans = re.search(r"store loans: (\d+) written (\d+) paid off (\d+) repossessed "
                                          r"(\d+) lost 0 notes sold (\d+) receivable after 72 months", data)
                        if (not loans or not losses or int(loans[5]) != runs[key].receivable or
                                not sum(map(int, loans.groups()[1:4])) <= int(loans[1]) <= sum(sales) or
                                (not fees and int(loans[3]) + int(loans[4]) > 0)):
                            raise ValueError(f"Missing or inconsistent loan losses in {key}")
                        runs[key].loans_written = int(loans[1])
                        runs[key].write_offs = int(losses[1])
                        runs[key].towing = int(fees[1]) if fees else 0
    expected = {(name, s, False) for name in CAREERS for s in SEEDS}
    expected.update((ORIGINAL, s, ramp) for s in AD_SEEDS for ramp in (False, True))
    included = {key[0] for key in runs}
    if included.intersection((FACTORY_ONLY, LENDING_ONLY)):
        expected.update((name, s, variant) for name, variant in MANAGED for s in SEEDS)
    if included.intersection((SELECTION, COMBINED)):
        expected.update((name, s, policy) for name, policy in INSPECTIONS for s in SEEDS)
    if LONG_REACH in included:
        expected.update((LONG_REACH, s, True) for s in SEEDS)
        included.update((TIMING, SLOW))
    if PRIORITY in included or SLOW in included:
        expected.update((PRIORITY, s, ramp) for s in AD_SEEDS for ramp in (False, True))
    if SLOW in included:
        expected.update((SLOW, s, True) for s in AD_SEEDS)
    if HOLDOUT in included:
        expected.update((HOLDOUT, s, ramp) for s in HOLDOUT_SEEDS for ramp in (False, True))
    if TIMING in included:
        expected.update((TIMING, s, schedule) for s in SEEDS for schedule in SCHEDULES)
    if expected != runs.keys():
        raise ValueError(f"Missing or unexpected runs {expected.symmetric_difference(runs)}")
    for seed in SEEDS:
        if (TIMING, seed, "6") in runs and runs[TIMING, seed, "6"].midyear != runs[TIMING, seed, "null"].midyear:
            raise ValueError(f"Equity diverged before advertising started for seed {seed}")
        for career_key, opening_key in (
            ((TIMING, seed, "0"), (PRIORITY, seed, False)),
            ((LONG_REACH, seed, True), (SLOW, seed, True)),
        ):
            career, opening = runs.get(career_key), runs.get(opening_key)
            if career and opening and (career.midyear != opening.midyear or career.analytics_midyear != opening.analytics_midyear
                                       or career.equity[1] != opening.equity[1]
                                       or career.sales[0] != opening.sales[0]):
                raise ValueError(f"Opening differs from six-year career for {career_key}")
    return runs


def year_six(runs):
    print("\n### Did growth keep slowing?\n")
    print("Each row compares the same dealership in years five and six. "
          "The change in annual gain is the difference between the two dollar gains.\n")
    print("| Strategy | Seed | Y5 growth | Y6 growth | Change in annual gain ($) | Y5 sales | Y6 sales |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: |")
    slower = larger = both = more_sales = 0
    for name, label in CAREERS.items():
        for seed in SEEDS:
            run = runs[name, seed, False]
            y4, y5, y6 = run.equity[-3:]
            gain5, gain6 = y5 - y4, y6 - y5
            slowed = gain6 * y4 < gain5 * y5
            slower += slowed
            larger += gain6 > gain5
            both += slowed and gain6 > gain5
            sold5, sold6 = run.sales[-2:]
            more_sales += gain6 > gain5 and sold6 > sold5
            print(f"| {label} | {seed} | {gain5 / y4:.1%} | {gain6 / y5:.1%} | "
                  f"{gain6 - gain5:+,} | {sold5} | {sold6} |")
    print(f"\nPercentage growth slowed in {slower} of {len(CAREERS) * len(SEEDS)} careers. "
          f"In {both} of those, the dealership still added more equity in dollars. "
          f"Sales rose in {more_sales} of the {larger} careers with larger dollar gains. "
          "The five strategies reuse the same three seeds, so these counts describe the sample only.")


def inspection_growth(runs):
    print("\n### Does inspection order change the slowdown?\n")
    print("These auction-only owners select up to two cars per day. Filtering skips cars awaiting repair "
          "or with no further work the shop can identify. Held-first owners prioritize the oldest cars "
          "held off sale. Each row averages the same three seeds. The last column counts individual "
          "careers where the percentage return fell from year five to year six.\n")
    print("| Inspections | Y1 | Y2 | Y3 | Y4 | Y5 | Y6 | Y5 gain | Y6 gain | Closing equity | Slower in Y6 |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    for (name, policy), label in INSPECTIONS.items():
        group = [runs[name, s, policy].equity for s in SEEDS]
        slower = sum(e[6] * e[4] < e[5] ** 2 for e in group)
        equity_row(label, group, f" {slower} of {len(group)} |")


def managed_growth(runs):
    print("\n### What do factory orders and lending add with held cars inspected first?\n")
    print("All four owners filter inspections and prioritize held cars. None buys ads. "
          "Factory orders target 24 new cars. Store loans require Fair credit or better "
          "and 35% down at 24% APR. Each row averages seeds 17, 29 and 47.\n")
    print("| Strategy | First six months | Y1 | Y2 | Y3 | Y4 | Y5 | Y6 | Y5 gain | Y6 gain | Closing equity |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    slower = 0
    for (name, variant), label in MANAGED.items():
        group = [runs[name, s, variant] for s in SEEDS]
        opening = mean(r.midyear / r.equity[0] - 1 for r in group)
        balances = [r.equity for r in group]
        slower += sum(e[6] * e[4] < e[5] ** 2 for e in balances)
        equity_row(f"{label} | {opening:.1%}", balances)

    print(f"\nAnnual percentage growth slowed from year five to year six in {slower} of "
          f"{len(MANAGED) * len(SEEDS)} careers.")

    print("\nAnalytics values inventory at total invested cost. Both equity measures include outstanding "
          "loan balances, including finance charges. Cash excludes those future collections. "
          "These are year-six closing averages.\n")
    print("| Strategy | Cash | Loan balance outstanding | Analytics net worth |")
    print("| --- | ---: | ---: | ---: |")
    for (name, variant), label in MANAGED.items():
        group = [runs[name, s, variant] for s in SEEDS]
        print(f"| {label} | ${mean(r.closing_cash for r in group):,.0f} | "
              f"${mean(r.receivable for r in group):,.0f} | ${mean(r.closing_worth for r in group):,.0f} |")

    print("\nEach difference below compares purchase-cost equity for the same seed after six years.\n")
    print("| Change | " + " | ".join(f"Seed {s} ($)" for s in SEEDS) + " | Mean ($) |")
    print("| --- |" + " ---: |" * (len(SEEDS) + 1))
    for label, before, after in (
        ("Add lending to auctions", COMBINED, LENDING_ONLY),
        ("Add lending with factory orders", FACTORY_ONLY, TIMING),
        ("Add factory orders to auctions", COMBINED, FACTORY_ONLY),
        ("Add factory orders with lending", LENDING_ONLY, TIMING),
    ):
        diffs = [runs[after, s, "null" if after == TIMING else False].equity[-1]
                 - runs[before, s, False].equity[-1] for s in SEEDS]
        print(f"| {label} |", " | ".join(f"{v:+,.0f}" for v in [*diffs, mean(diffs)]), "|")
    lending_outcomes(runs)


def profit_bounds(run):
    """Recover the possible integer totals from C# division toward zero."""
    count = sum(run.sales)
    truncated = run.average_profit * count
    remainder = max(0, count - 1)
    return (truncated - (remainder if truncated <= 0 else 0),
            truncated + (remainder if truncated >= 0 else 0))


def lending_outcomes(runs):
    pairs = [(label, seed, runs[before, seed, False], runs[after, seed, variant])
             for label, before, after, variant in (("Auctions", COMBINED, LENDING_ONLY, False),
                                                   ("With factory", FACTORY_ONLY, TIMING, "null"))
             for seed in SEEDS]
    print("\n### How did lending affect sales and credit losses?\n")
    print("Each row compares six years with and without lending. Sales and profit per car cover "
          "all vehicles sold. Sale profit includes contracted finance charges before defaults. "
          "Write-offs already credit the value of recovered cars. Towing is a separate expense.\n")
    print("| Stock | Seed | Sales change | Profit per sale change ($) | Total sale profit change ($) | Net write-offs | Towing | Equity change ($) |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    for label, seed, base, loan in pairs:
        base_min, base_max = profit_bounds(base)
        loan_min, loan_max = profit_bounds(loan)
        print(f"| {label} | {seed} | {sum(loan.sales) - sum(base.sales):+,} | "
              f"{loan.average_profit - base.average_profit:+,} | {loan_min - base_max:+,} to "
              f"{loan_max - base_min:+,} | ${loan.write_offs:,} | "
              f"${loan.towing:,} | {loan.equity[-1] - base.equity[-1]:+,} |")
    print("\nThe ranges account for the test log truncating average profit per sale to whole dollars. "
          "Equity also reflects expenses and changes in unsold stock. The comparisons include "
          "changes in inventory and customer traffic, so they cannot isolate the cause of a sales change.")
    print("\n### Did lending bring in more shoppers?\n")
    print("Offering loans attracts additional shoppers, including some who fail the credit or down "
          "payment checks. The rates divide six years of sales by all arrivals. Each new store loan "
          "counts as one sale, even if the borrower later defaults.\n")
    print("| Stock | Seed | Extra arrivals | Sales per arrival without lending | With lending | Store loan sales | Change in other sales | Net sales change |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    for label, seed, base, loan in pairs:
        visits, visits_with_lending = sum(base.arrivals), sum(loan.arrivals)
        change = sum(loan.sales) - sum(base.sales)
        print(f"| {label} | {seed} | {visits_with_lending - visits:+,} | {sum(base.sales) / visits:.2%} | "
              f"{sum(loan.sales) / visits_with_lending:.2%} | {loan.loans_written:,} | "
              f"{change - loan.loans_written:+,} | {change:+,} |")

    print("\n### How did lending affect stock during opening hours?\n")
    print("Each row subtracts the dealership without lending from its matched lending run. "
          "Inventory differences average six annual means with equal weight. Repair counts include "
          "cars awaiting work, in the shop or sent out for repair. The held column excludes those cars. "
          "The sales column totals all six years.\n")
    print("| Stock | Seed | Cars for sale | In or awaiting repair | Held outside repair | Sales change |")
    print("| --- | ---: | ---: | ---: | ---: | ---: |")
    for label, seed, base, loan in pairs:
        stock = [mean(b - a for a, b in zip(left, right)) for left, right in
                 ((base.available, loan.available), (base.repair, loan.repair), (base.held, loan.held))]
        print(f"| {label} | {seed} | {stock[0]:+.1f} | {stock[1]:+.1f} | {stock[2]:+.1f} | "
              f"{sum(loan.sales) - sum(base.sales):+,} |")

    label, seed, base, loan = min(pairs, key=lambda p: sum(p[3].sales) - sum(p[2].sales))
    print(f"\n**{label}, seed {seed}** had the worst sales result relative to its control. "
          "Stock figures average cars available for sale during opening hours. "
          "These comparisons cannot track whether individual buyers switched to financing.\n")
    print("| Year | Arrivals without lending | With lending | Stock without lending | With lending | Sales without lending | With lending | Sales change |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    for i in range(6):
        print(f"| {i+1} | {base.arrivals[i]:,} | {loan.arrivals[i]:,} | "
              f"{base.available[i]:.1f} | {loan.available[i]:.1f} | {base.sales[i]:,} | "
              f"{loan.sales[i]:,} | {loan.sales[i] - base.sales[i]:+,} |")


def ad_timing(runs):
    print("\n## Advertising with held cars inspected first\n")
    print("All three schedules prioritize the oldest held cars and skip queued or ineligible inspections. "
          "Each owner uses factory orders and lending. The billboard and radio campaigns run at full reach "
          "from the indicated start. The table averages the same three seeds as the six-year careers above.\n")
    print("| Ad start | Six-month growth | Year 1 equity | Year 5 growth | Year 6 growth | Year 6 sales | Year 6 equity |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: |")
    for schedule, label in SCHEDULES.items():
        group = [runs[TIMING, s, schedule] for s in SEEDS]
        opening = mean(r.midyear / r.equity[0] - 1 for r in group)
        y5, y6 = [mean(r.equity[y] / r.equity[y - 1] - 1 for r in group) for y in (5, 6)]
        print(f"| {label} | {opening:.1%} | ${mean(r.equity[1] for r in group):,.0f} | {y5:.1%} | {y6:.1%} | "
              f"{mean(r.sales[-1] for r in group):,.0f} | ${mean(r.equity[-1] for r in group):,.0f} |")

    print("\n| Seed | Six-month growth with immediate ads | Six-month growth with delayed ads | Year 6 equity difference, delayed minus immediate ($) |")
    print("| ---: | ---: | ---: | ---: |")
    for seed in SEEDS:
        early, late = [runs[TIMING, seed, schedule] for schedule in ("0", "6")]
        print(f"| {seed} | {early.midyear / early.equity[0] - 1:.1%} | {late.midyear / late.equity[0] - 1:.1%} | "
              f"{late.equity[-1] - early.equity[-1]:+,} |")
    immediate = mean(runs[TIMING, s, "0"].equity[-1] for s in SEEDS)
    delayed = mean(runs[TIMING, s, "6"].equity[-1] for s in SEEDS)
    print(f"\nDelaying both campaigns changed mean closing equity by {delayed - immediate:+,.0f} dollars "
          f"({delayed / immediate - 1:+.2%}). These are player choices under the same Regional tuning.")
    if (LONG_REACH, SEEDS[0], True) in runs:
        gradual_careers(runs)


def gradual_careers(runs):
    print("\n### Six-year experiment with gradually increasing reach\n")
    print("The experimental owner pays for both campaigns from day one. Their traffic bonus reaches "
          "full strength on day 48. Differences compare mean closing equity with each control on the "
          "same three seeds. Positive values favor gradual reach.\n")
    print("| Year | Mean equity | Annual gain | Growth | Versus immediate ($) | Versus month seven ($) |")
    print("| ---: | ---: | ---: | ---: | ---: | ---: |")
    group = [runs[LONG_REACH, s, True].equity for s in SEEDS]
    for y in range(1, 7):
        closing = mean(e[y] for e in group)
        gain = mean(e[y] - e[y - 1] for e in group)
        rate = mean(e[y] / e[y - 1] - 1 for e in group)
        immediate, delayed = [mean(runs[TIMING, s, start].equity[y] for s in SEEDS) for start in ("0", "6")]
        print(f"| {y} | ${closing:,.0f} | ${gain:,.0f} | {rate:.1%} | {closing - immediate:+,.0f} | {closing - delayed:+,.0f} |")
    deltas = [runs[LONG_REACH, s, True].equity[-1] - runs[TIMING, s, "0"].equity[-1] for s in SEEDS]
    print(f"\nYear-six differences against immediate reach ranged from {min(deltas):+,} to {max(deltas):+,} dollars. "
          f"Gradual reach finished ahead in {sum(d > 0 for d in deltas)} of {len(SEEDS)} careers.")


def analytics_growth(runs):
    print("\n### What players see at six months\n")
    print("Analytics values unsold inventory at total invested cost, including buyer fees, interest and repairs. "
          "The equity figures elsewhere in this report use purchase cost. Both start at $750,000. "
          "The counts below use unrounded values. Each group uses the same held-first inspection policy.\n")
    print("| Seeds | Reach | Mean equity growth | Mean Analytics growth | Peak Analytics growth | Equity 90%+ | Analytics 90%+ | Analytics 100%+ |")
    print("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |")
    crossings = []
    pairs = []
    for label, seeds, immediate, gradual in (("Initial", AD_SEEDS, PRIORITY, SLOW),
                                             ("Fresh", HOLDOUT_SEEDS, HOLDOUT, HOLDOUT)):
        if (gradual, seeds[0], True) not in runs:
            continue
        pairs.extend((runs[immediate, s, False], runs[gradual, s, True]) for s in seeds)
        for name, ramp, reach in ((immediate, False, "Immediate"), (gradual, True, "Six months")):
            group = [runs[name, s, ramp] for s in seeds]
            equity = [r.midyear for r in group]
            worth = [r.analytics_midyear for r in group]
            n = len(group)
            for seed, run in zip(seeds, group):
                if run.midyear < 1425000 <= run.analytics_midyear:
                    crossings.append((seed, reach, run))
            print(f"| {label} | {reach} | {mean(equity) / 750000 - 1:.1%} | {mean(worth) / 750000 - 1:.1%} | "
                  f"{max(worth) / 750000 - 1:.1%} | {sum(x >= 1425000 for x in equity)}/{n} | "
                  f"{sum(x >= 1425000 for x in worth)}/{n} | {sum(x >= 1500000 for x in worth)}/{n} |")
    if crossings:
        print("\nThese openings reached 90% growth in Analytics while remaining below 90% on purchase cost.\n")
        print("| Seed | Reach | Purchase-cost equity | Analytics net worth | Analytics growth |")
        print("| ---: | --- | ---: | ---: | ---: |")
        for seed, reach, run in crossings:
            print(f"| {seed} | {reach} | ${run.midyear:,} | ${run.analytics_midyear:,} | "
                  f"{run.analytics_midyear / run.equity[0] - 1:.2%} |")
    doubling_times(pairs)


def doubling_times(pairs):
    print("\n### When did net worth double?\n")
    print(f"These {len(pairs)} matched pairs use held-first inspections. The first month-end at or above "
          "$1.5 million in Analytics counts as a doubling. The logs do not show the exact day.\n")
    times = [(a.first_double_month(), b.first_double_month()) for a, b in pairs]
    print("| First month-end at twice opening net worth | Immediate | Six-month buildup |")
    print("| --- | ---: | ---: |")
    for month in [*range(1, 13), None]:
        counts = [sum(pair[i] == month for pair in times) for i in (0, 1)]
        if any(counts):
            label = f"Month {month}" if month else "Not reached in year one"
            print(f"| {label} | {counts[0]} | {counts[1]} |")
    changes = [b - a for a, b in times if a is not None and b is not None]
    if changes:
        shift = median(changes)
        unit = "month" if abs(shift) == 1 else "months"
        print(f"\nBoth schedules reached the milestone in {len(changes)} pairs. With gradual reach, "
              f"{sum(d > 0 for d in changes)} reached it later, {changes.count(0)} in the same month "
              f"and {sum(d < 0 for d in changes)} earlier. The median change was {shift:+g} {unit}.")


def equity_row(label, group, suffix=""):
    rates = [mean(e[y] / e[y - 1] - 1 for e in group) for y in range(1, 7)]
    gains = [mean(e[y] - e[y - 1] for e in group) for y in (5, 6)]
    print("|", label, "|", " | ".join(f"{r:.1%}" for r in rates),
          "|", " | ".join(f"${v:,.0f}" for v in [*gains, mean(e[-1] for e in group)]), "|" + suffix)


def report(runs):
    print("# Regional balance\n")
    print("All careers start with $750,000 equity, 110% auction bids and 8% markup. "
          "Inventory is valued at purchase cost. Equity includes outstanding store loans.\n")
    print("## Six-year careers\n")
    print("These runs use the original inspection order. [Prioritizing held cars](builds.md#regional-stock-available-during-opening-hours) "
          "substantially changed the auction-only results in a separate test.\n")
    print("Each row starts with auctions and adds only the choices listed. Factory orders target 24 new cars. "
          "Lending requires Fair credit or better and 35% down at 24% APR. "
          "Rates average the individual annual returns on seeds 17, 29 and 47.\n")
    print("| Strategy | Y1 | Y2 | Y3 | Y4 | Y5 | Y6 | Y5 gain | Y6 gain | Closing equity |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    for name, label in CAREERS.items():
        group = [runs[name, s, False].equity for s in SEEDS]
        equity_row(label, group)

    year_six(runs)
    if (COMBINED, SEEDS[0], False) in runs:
        inspection_growth(runs)
    if (FACTORY_ONLY, SEEDS[0], False) in runs:
        managed_growth(runs)
    if (TIMING, SEEDS[0], "0") in runs:
        ad_timing(runs)
    print("\n## Advertising from opening\n")
    print("All schedules use factory orders and lending. The experimental campaigns build to the full "
          "traffic bonus by day 24 or 48 at the same daily cost.\n")
    if (PRIORITY, SEEDS[0], False) in runs:
        print("| Inspection order | Ad reach | Mean six-month growth | Peak growth | At least 90% | Mean year-end equity |")
        print("| --- | --- | ---: | ---: | ---: | ---: |")
        for name, policy in ((ORIGINAL, "Original"), (PRIORITY, "Held cars first"), (SLOW, "Held cars first")):
            for ramp, label in ((False, "Immediate"), (True, "Six months" if name == SLOW else "Three months")):
                if (name, SEEDS[0], ramp) not in runs:
                    continue
                group = [runs[name, s, ramp] for s in AD_SEEDS]
                growth = [r.midyear / r.equity[0] - 1 for r in group]
                count = sum(r.midyear * 10 >= r.equity[0] * 19 for r in group)
                print(f"| {policy} | {label} | {mean(growth):.1%} | {max(growth):.1%} | "
                      f"{count} of {len(group)} | ${mean(r.equity[-1] for r in group):,.0f} |")
    if (SLOW, SEEDS[0], True) in runs or (HOLDOUT, HOLDOUT_SEEDS[0], True) in runs:
        analytics_growth(runs)
    for name, heading in ((ORIGINAL, "Original inspection order"), (PRIORITY, "Held cars first")):
        if (name, SEEDS[0], False) in runs:
            print(f"\n### {heading} with three-month buildup\n")
            reach_pairs(runs, name)
    if (SLOW, SEEDS[0], True) in runs:
        print("\n### Held cars first with six-month buildup\n")
        reach_pairs(runs, PRIORITY, SLOW)
    if (HOLDOUT, HOLDOUT_SEEDS[0], False) in runs:
        print("\n### Six-month buildup on fresh seeds\n")
        print("These seeds were reserved for testing after the initial schedule comparison. "
              "Both groups inspected held cars first and paid the full advertising cost from opening.\n")
        reach_pairs(runs, HOLDOUT, seeds=HOLDOUT_SEEDS)
        for ramp, label in ((False, "Immediate reach"), (True, "The six-month buildup")):
            group = [runs[HOLDOUT, s, ramp] for s in HOLDOUT_SEEDS]
            rates = [r.midyear / r.equity[0] - 1 for r in group]
            print(f"\n{label} averaged {mean(rates):.1%} growth at six months, "
                  f"peaked at {max(rates):.1%} and closed year one at ${mean(r.equity[-1] for r in group):,.0f} on average.")
    print_reproduction()


def reach_pairs(runs, name, gradual=None, seeds=AD_SEEDS):
    print("| Seed | Immediate at 6 months | Gradual at 6 months | Immediate at 1 year | Gradual at 1 year | Difference ($) |")
    print("| ---: | ---: | ---: | ---: | ---: | ---: |")
    differences = []
    counts = [0, 0]
    for seed in seeds:
        pair = [runs[name, seed, False], runs[gradual or name, seed, True]]
        growth = [run.midyear / run.equity[0] - 1 for run in pair]
        for i, run in enumerate(pair):
            counts[i] += run.midyear * 10 >= run.equity[0] * 19
        a, b = [run.equity[-1] for run in pair]
        differences.append(b - a)
        # Keep borderline results such as 89.964% distinct from the 90% threshold.
        rates = [f"{g:.2%}" if abs(g - 0.90) < 0.0005 else f"{g:.1%}" for g in growth]
        print(f"| {seed} | {rates[0]} | {rates[1]} | ${a:,} | ${b:,} | {b-a:+,} |")
    print(f"\nAt six months, {counts[0]} immediate and {counts[1]} gradual openings reached 90% growth. "
          f"Gradual reach finished ahead in {sum(d > 0 for d in differences)} of {len(differences)} pairs. "
          f"The mean year-end difference was {mean(differences):+,.0f} dollars "
          f"and the median was {median(differences):+,.0f} dollars.")


def print_reproduction():
    print("""
## Reproduce the comparison

Run from the repository root in PowerShell with English test output and US number formatting.
The filter runs only Regional. Leave BID_PCT unset for the default auction bid.

```powershell
$env:PLAYTHROUGH = '1'
dotnet test tests/DealershipTycoon.Sim.Tests -c Release --filter "Regional_six_year_|Regional_ad_ramp|Regional_held_stock_|Regional_inspection_selection_comparison|Regional_advertising_holdout" --logger "console;verbosity=detailed" | Set-Content -Encoding utf8 regional.test.log
python tools/regional_balance.py regional.test.log
```

The script also accepts multiple log paths from separate test runs. Include each case once.""")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", type=Path, nargs="+")
    args = parser.parse_args()
    try:
        report(read_runs(args.logs))
    except (OSError, ValueError) as error:
        parser.error(str(error))
