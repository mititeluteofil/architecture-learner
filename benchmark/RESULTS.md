# Benchmark results

Valid runs: 5. Invalid runs (wrong model, capped) are excluded. Costs are API-equivalent at list prices.

## Per arm (median over valid runs)

| Arm | Runs (invalid) | Pass | Cost/run (IQR) | Cost/success | Tokens | Peak ctx | Turns | Wasted reads | Bytes read | Compactions |
|---|---|---|---|---|---|---|---|---|---|---|
| graphify | 5 (0) | 100% | $1.09 ($0.906–$1.70) | $1.73 | 2,873,660 | 124,530 | 33 | 1 | 265,355 | 1 |

## Where the money goes (median $ per run)

| Arm | index | navigation | editing | verification | context carry | other |
|---|---|---|---|---|---|---|
| graphify | $0.000 | $0.460 | $0.096 | $0.227 | $0.310 | $0.034 |

## Quality

| Arm | Arch violations | Mutation | Lint | Diff lines | Out of scope | Blind (1–5) |
|---|---|---|---|---|---|---|
| graphify | 0 | n/a | n/a | 2,670 | 0 | n/a |

## Cumulative cost over the task sequence

Tasks in order: B2, B3, B4, B5, B6. Setup charged once; refresh charged when the epoch changes.

| Arm | Setup | after 1 | after 2 | after 3 | after 4 | after 5 | Break-even N |
|---|---|---|---|---|---|---|---|
| graphify | $0.000 | $0.622 | $1.53 | $2.61 | $4.31 | $8.65 | not reached |

_Refresh cost assumed equal to setup where `bench overhead` was not run._
