# Benchmark results

Valid runs: 5. Invalid runs (wrong model, capped) are excluded. Costs are API-equivalent at list prices.

## Per arm (median over valid runs)

| Arm | Runs (invalid) | Pass | Cost/run (IQR) | Cost/success | Tokens | Peak ctx | Turns | Wasted reads | Bytes read | Compactions |
|---|---|---|---|---|---|---|---|---|---|---|
| graphify | 5 (0) | 80% | $3.08 ($1.72–$3.13) | $5.02 | 11,553,594 | 245,689 | 69 | 5 | 602,544 | 0 |

## Where the money goes (median $ per run)

| Arm | index | navigation | editing | verification | context carry | other |
|---|---|---|---|---|---|---|
| graphify | $0.000 | $0.784 | $0.024 | $0.267 | $1.29 | $0.055 |

## Quality

| Arm | Arch violations | Mutation | Lint | Diff lines | Out of scope | Blind (1–5) |
|---|---|---|---|---|---|---|
| graphify | 0 | n/a | n/a | 3,723 | 0 | n/a |

## Cumulative cost over the task sequence

Tasks in order: P2N, P3N, P4N, P5N, P6N. Setup charged once; refresh charged when the epoch changes.

| Arm | Setup | after 1 | after 2 | after 3 | after 4 | after 5 | Break-even N |
|---|---|---|---|---|---|---|---|
| graphify | $0.000 | $0.866 | $2.59 | $5.67 | $8.81 | $20.08 | not reached |

_Refresh cost assumed equal to setup where `bench overhead` was not run._
