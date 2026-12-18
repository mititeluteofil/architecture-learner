# Benchmark results

Valid runs: 5. Invalid runs (wrong model, capped) are excluded. Costs are API-equivalent at list prices.

## Per arm (median over valid runs)

| Arm | Runs (invalid) | Pass | Cost/run (IQR) | Cost/success | Tokens | Peak ctx | Turns | Wasted reads | Bytes read | Compactions |
|---|---|---|---|---|---|---|---|---|---|---|
| trail | 5 (0) | 100% | $2.96 ($2.58–$4.79) | $5.70 | 4,161,948 | 149,571 | 46 | 1 | 275,767 | 0 |

## Where the money goes (median $ per run)

| Arm | index | navigation | editing | verification | context carry | other |
|---|---|---|---|---|---|---|
| trail | $0.000 | $1.39 | $0.844 | $0.081 | $0.472 | $0.262 |

## Quality

| Arm | Arch violations | Mutation | Lint | Diff lines | Out of scope | Blind (1–5) |
|---|---|---|---|---|---|---|
| trail | 0 | n/a | n/a | 2,295 | 0 | n/a |

## Cumulative cost over the task sequence

Tasks in order: P2N, P3N, P4N, P5N, P6N. Setup charged once; refresh charged when the epoch changes.

| Arm | Setup | after 1 | after 2 | after 3 | after 4 | after 5 | Break-even N |
|---|---|---|---|---|---|---|---|
| trail | $0.000 | $1.83 | $4.41 | $7.38 | $12.17 | $28.50 | not reached |

_Refresh cost assumed equal to setup where `bench overhead` was not run._
