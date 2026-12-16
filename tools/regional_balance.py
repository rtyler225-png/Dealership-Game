"""Build the Regional balance tables from detailed English dotnet test logs."""

import argparse
from dataclasses import dataclass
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


@dataclass
class Run:
    midyear: int
    equity: list[int]  # Opening equity followed by annual closing balances.
    sales: list[int]


def read_runs(paths):
    runs = {}
    for path in paths:
        log = path.read_text(encoding="utf-8-sig")
        if "Test Run Successful." not in log:
            raise ValueError(f"{path} is incomplete or failed")
        for case in re.split(r"(?m)^ +Passed .*?PlaythroughReport\.", log)[1:]:
            name = case.split("(", 1)[0]
            if name not in CAREERS and name != "Regional_ad_ramp":
                continue
            for run in case.split("== regional_late seed ")[1:]:
                header = run.splitlines()[0]
                seed = int(header.split(",")[0])
                key = (name, seed, "experimental linear ad ramp over 3 months" in header)
                if key in runs:
                    raise ValueError(f"Duplicate run {key}")
                if "auction bid 110%" not in header or "8% markup" not in header:
                    raise ValueError(f"Unexpected bid or markup in {header}")
                factory = "factory" in name or name == "Regional_ad_ramp"
                lending = name not in ("Regional_six_year_growth_validation",
                                       "Regional_six_year_factory_restocking_without_store_loans")
                ad_month = {"Regional_ad_ramp": 1,
                            "Regional_six_year_delayed_advertising_with_factory_and_lending": 7}.get(name)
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
                if name in CAREERS:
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
                runs[key] = Run(days[48], equity, sales)
    expected = {(name, s, False) for name in CAREERS for s in SEEDS}
    expected.update(("Regional_ad_ramp", s, ramp) for s in AD_SEEDS for ramp in (False, True))
    if expected != runs.keys():
        raise ValueError(f"Missing or unexpected runs {expected.symmetric_difference(runs)}")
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
        rates = [mean(e[y] / e[y - 1] - 1 for e in group) for y in range(1, 7)]
        gains = [mean(e[y] - e[y - 1] for e in group) for y in (5, 6)]
        print("|", label, "|", " | ".join(f"{r:.1%}" for r in rates),
              "|", " | ".join(f"${v:,.0f}" for v in [*gains, mean(e[-1] for e in group)]), "|")

    year_six(runs)
    print("\n## Advertising from opening\n")
    print("Both schedules use factory orders and lending. Gradual reach is experimental. "
          "It builds to the full traffic bonus by day 24 at the same daily cost.\n")
    print("| Seed | Immediate at 6 months | Gradual at 6 months | Immediate at 1 year | Gradual at 1 year | Difference ($) |")
    print("| ---: | ---: | ---: | ---: | ---: | ---: |")
    differences = []
    counts = [0, 0]
    for seed in AD_SEEDS:
        pair = [runs["Regional_ad_ramp", seed, ramp] for ramp in (False, True)]
        growth = [run.midyear / run.equity[0] - 1 for run in pair]
        for i, run in enumerate(pair):
            counts[i] += run.midyear * 10 >= run.equity[0] * 19
        a, b = [run.equity[-1] for run in pair]
        differences.append(b - a)
        print(f"| {seed} | {growth[0]:.1%} | {growth[1]:.1%} | ${a:,} | ${b:,} | {b-a:+,} |")
    print(f"\nAt six months, {counts[0]} immediate and {counts[1]} gradual openings reached 90% growth. "
          f"Gradual reach finished ahead in {sum(d > 0 for d in differences)} of {len(differences)} pairs. "
          f"The mean year-end difference was {mean(differences):+,.0f} dollars "
          f"and the median was {median(differences):+,.0f} dollars.")
    print("""
## Reproduce the comparison

Run from the repository root in PowerShell with English test output and US number formatting.
The filter runs only Regional. Leave BID_PCT unset for the default auction bid.

```powershell
$env:PLAYTHROUGH = '1'
dotnet test tests/DealershipTycoon.Sim.Tests -c Release --filter "Regional_six_year_|Regional_ad_ramp" --logger "console;verbosity=detailed" | Set-Content -Encoding utf8 regional.test.log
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
