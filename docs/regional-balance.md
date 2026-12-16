# Regional balance

All careers start with $750,000 equity, 110% auction bids and 8% markup. Inventory is valued at purchase cost. Equity includes outstanding store loans.

## Six-year careers

Each row starts with auctions and adds only the choices listed. Factory orders target 24 new cars. Lending requires Fair credit or better and 35% down at 24% APR. Rates average the individual annual returns on seeds 17, 29 and 47.

| Strategy | Y1 | Y2 | Y3 | Y4 | Y5 | Y6 | Y5 gain | Y6 gain | Closing equity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Auctions | 100.4% | 25.6% | 11.6% | 9.2% | 8.0% | 10.5% | $185,621 | $256,896 | $2,746,359 |
| + lending | 112.7% | 22.5% | 13.5% | 10.9% | 10.1% | 8.4% | $249,290 | $231,271 | $2,956,066 |
| + factory | 110.3% | 48.8% | 24.0% | 19.2% | 17.1% | 12.2% | $594,358 | $493,034 | $4,565,607 |
| + factory and lending | 130.0% | 46.1% | 25.1% | 20.7% | 14.7% | 12.0% | $562,252 | $518,619 | $4,894,341 |
| + factory, lending and ads from month 7 | 148.1% | 41.0% | 23.2% | 19.7% | 15.3% | 13.1% | $582,892 | $583,950 | $5,045,376 |

## Advertising from opening

Both schedules use factory orders and lending. Gradual reach is experimental. It builds to the full traffic bonus by day 24 at the same daily cost.

| Seed | Immediate at 6 months | Gradual at 6 months | Immediate at 1 year | Gradual at 1 year | Difference ($) |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 17 | 83.5% | 92.2% | $1,802,585 | $2,088,671 | +286,086 |
| 29 | 79.4% | 73.5% | $1,731,832 | $1,689,286 | -42,546 |
| 47 | 91.3% | 79.1% | $1,953,128 | $1,918,142 | -34,986 |
| 101 | 67.6% | 68.6% | $1,738,171 | $1,732,067 | -6,104 |
| 102 | 80.5% | 73.4% | $1,841,598 | $1,853,069 | +11,471 |
| 103 | 81.0% | 78.1% | $1,806,154 | $1,897,219 | +91,065 |
| 104 | 80.7% | 82.3% | $1,833,664 | $1,791,364 | -42,300 |
| 105 | 100.0% | 88.4% | $2,021,621 | $2,031,908 | +10,287 |
| 106 | 92.2% | 82.0% | $1,984,307 | $2,008,398 | +24,091 |
| 107 | 95.2% | 82.3% | $1,964,638 | $1,955,169 | -9,469 |
| 108 | 79.6% | 66.5% | $1,841,216 | $1,759,601 | -81,615 |

At six months, 4 immediate and 1 gradual openings reached 90% growth. Gradual reach finished ahead in 5 of 11 pairs. The mean year-end difference was +18,725 dollars and the median was -6,104 dollars.

## Reproduce the comparison

Run from the repository root in PowerShell with English test output and US number formatting.
The filter runs only Regional. Leave BID_PCT unset for the default auction bid.

```powershell
$env:PLAYTHROUGH = '1'
dotnet test tests/DealershipTycoon.Sim.Tests -c Release --filter "Regional_six_year_|Regional_ad_ramp" --logger "console;verbosity=detailed" | Set-Content -Encoding utf8 regional.test.log
python tools/regional_balance.py regional.test.log
```

The script also accepts multiple log paths from separate test runs. Include each case once.
