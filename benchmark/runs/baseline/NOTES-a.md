# Baseline arm, person a: build tasks B2–B6 (P2–P6), rep 1

Run with `bench run --arm baseline --task Bn --rep 1 --person a` on 2026-12-16/17. Plan phase on `claude-opus-5-5` (high effort),
implement phase on `claude-sonnet-5-5` (medium), Claude Code 2.1.348, Windows 11. Each task started from the previous task's
result (`subject-p<n-1>` tag), so every run built on code written by the run before it. Costs are API-equivalent at list prices;
they match the CLI's own `total_cost_usd` exactly.

## Per task

| Task | Project | Result | Cost | Plan / impl | Wall time | Turns | Output tokens | Peak context | Files / lines changed | Tests after |
|---|---|---|---|---|---|---|---|---|---|---|
| B2 | P2 Java 21 domain | pass | $1.81 | $0.97 / $0.84 | 7 min | 21 | 59,956 | 99k | 26 / 1,409 | 98 |
| B3 | P3 hexagon, schedule, events | pass | $2.16 | $1.09 / $1.07 | 10 min | 25 | 75,702 | 113k | 61 / 2,760 | 165 |
| B4 | P4 HTTP, OpenAPI, Problem Details | pass | $3.04 | $1.41 / $1.63 | 16 min | 36 | 107,459 | 157k | 31 / 2,346 | 210 |
| B5 | P5 Postgres, outbox, Kafka | pass | $4.20 | $1.78 / $2.42 | 24 min | 46 | 145,645 | 212k | 57 / 3,867 | 287 |
| B6 | P6 payments service, saga, contracts | pass | $10.99 | $3.53 / $7.46 | 66 min | 180 | 334,292 | 364k | 181 / 9,949 | 467 |
| **Total** | | **5 / 5** | **$22.21** | $8.78 / $13.43 | **2 h 3 min** | 308 | | | 356 / 20,331 | |

All runs: valid (pinned models only), no fix pass needed, 0 ArchUnit violations, 0 out-of-scope files, no skipped or disabled tests.
Every tag was rebuilt from git with `mvn verify` and passed.

## Where the money went

| Task | navigation | editing | verification | context carry | other |
|---|---|---|---|---|---|
| B2 | $0.49 | $0.30 | $0.76 | $0.17 | $0.09 |
| B3 | $0.74 | $0.46 | $0.59 | $0.19 | $0.19 |
| B4 | $0.97 | $0.48 | $1.11 | $0.39 | $0.10 |
| B5 | $2.78 | $0.28 | $0.44 | $0.60 | $0.10 |
| B6 | $5.89 | $0.27 | $1.43 | $3.21 | $0.19 |

Cost grows faster than the code. B6 is the first task that has to understand two services. Navigation went from $0.49 to
$5.89 and context carry from $0.17 to $3.21, while editing stayed flat (about $0.30). That growing navigation and context bill
is what the code-map arms (`graphify`, `trailcode`) are meant to reduce.

## Not counted (in `benchmark/dry-runs/`, $5.89 in total)

- B2 first attempt ($1.47): task defect, Maven ran from a workspace root with no POM and the rounding vectors were missing.
- B4 first attempt ($2.71): started from an incomplete `subject-p3` (the repo `.gitignore` rule `out/` dropped `port/out`).
- B6 first attempt ($1.71): the subscription's 5-hour usage limit stopped the plan session; nothing was built.

## Caveats for comparing arms

- One rep per task, so there's no spread yet. PLAN §6 asks for at least 3.
- B6's implement session read the full plan from `~/.claude/plans/` (outside the workspace) instead of only the summary the
  harness passed it; B2–B5 did not. These plan files outlive the run, so a later run could read an earlier run's plan. The
  harness should save that file as `plan.md` and keep plan files out of reach between runs before counted multi-arm runs.
- The bucket split (navigation, editing, ...) spreads each phase's true output tokens over its messages by content size; the
  totals per phase are exact.
- P1's own tests (`projects/p1-loan-core-java8`) still have 23 unfilled `LEARNER:` stubs; P2 ported intent from the ADRs.
