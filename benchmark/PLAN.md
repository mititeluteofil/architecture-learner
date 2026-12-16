# AI Benchmark: plain agent vs Graphify vs Trail Code

**Question:** if an agent gets a code map (Graphify, Trail Code) instead of grepping its way around, is the work cheaper per iteration, and is the code as good or better?

**Team and time:** 3 people, 1 week, a few hours a day.

This document plans the **tooling** used to run and score the benchmark. The project the agents work on (the "subject") is built in phase 1. Nothing here is final: open questions are listed at the end.

---

## 1. What we measure

Each run records three groups of numbers.

### 1.1 Tokens and context (from the agent transcript)

- **Tokens:** input, output, cache write and cache read, summed per run.
- **Peak context:** the largest per-turn prompt size, i.e. input + cache read + cache write on one assistant turn. This is the "how full did the context get" number.
- **Context growth:** a curve of prompt size over turns.
- **Tool profile:**
  - number of calls per tool (Grep, Glob, Read, Bash, MCP tools from Graphify or Trail Code);
  - **bytes returned by search and read tools**, i.e. how much was pulled into context;
  - **wasted reads:** files read but never edited or cited in the final answer.
- **Turns, wall time, compactions** (a compaction means the context overflowed).

### 1.2 Cost (API-equivalent)

**We report money, not quota.** We all run on Claude subscriptions, but quota use can't be compared across people or plans. So every token is priced *as if it had been paid API usage*: "what would this run have cost in dollars on the API?" Quota use is still visible indirectly: more API-equivalent dollars means more subscription quota burned.

- **Price table:** `benchmark/pricing.yaml` holds the Anthropic list prices per model and token category (input, output, cache write, cache read). It is filled from the official pricing page, dated, and frozen with the plan. Nothing is hard-coded.
- **Cost per run:** Σ tokens × rate, per token category and per model, so a run that mixes models (planning vs implementation, §2.1) is priced correctly. The CLI's own `total_cost_usd` is stored next to ours as a cross-check.
- **Why it cost that much (cost attribution):** every run's cost is split into buckets, so the report can say *why* an arm is cheaper or dearer, not just that it is:

  | Bucket | Counted from |
  |---|---|
  | `index` | building or refreshing the Graphify or Trail Code map, including any LLM calls the tool makes itself |
  | `navigation` | turns whose tool calls are search or read (Grep, Glob, Read, code-map queries) |
  | `editing` | turns that write or edit files |
  | `verification` | turns that build or run tests |
  | `context carry` | cache-read tokens: the price of dragging a big context along on every turn |

  `context carry` is the "bigger context costs more" effect, made visible. `index` is the "graph creation costs more on a greenfield project" effect: on a small, young codebase the map may cost more to build than it saves in navigation, and the report must be able to show that, not hide it.
- **Overhead per arm:** the one-time cost of building the code map plus the cost of refreshing it when code changes. It is measured separately, not hidden inside run cost.
- **Cost per iteration:** for a sequence of N tasks on a growing codebase:

  `cumulative(arm, N) = setup(arm) + Σ refresh(arm, i) + Σ run_cost(arm, i)`

  - The **break-even N** is where `cumulative(arm)` drops below `cumulative(baseline)`.
  - This is the "cheaper after N iterations" claim, with a confidence band from repetitions.
- **Cost per successful task:** total cost ÷ tasks passed, so that a cheap failed run doesn't count as a win.
- **Profitability view:** tokens saved × price, minus tool overhead, minus extra human time. Human time is logged by hand per run.

### 1.3 Code quality (side by side)

Each item below gives a score per run.

| Check | How | Kind |
|---|---|---|
| Acceptance | hidden tests per task, which the agent never sees | pass/fail |
| Regression | the subject's full test suite still passes | pass/fail |
| Architecture | ArchUnit rules (ports and adapters, no domain → infra imports) | violations |
| Test strength | PIT mutation score on the changed classes | % |
| Static analysis | compiler warnings and a lint profile (Error Prone or SpotBugs) | count |
| Diff size | files and lines changed, edits outside the task scope | count |
| Blind review | the 3 of us grade the diffs with the arm label hidden, using a fixed rubric (correctness, fit to existing design, readability, scope) | 1–5 |
| LLM judge (optional) | same rubric, same blinding; reported separately from the human grade | 1–5 |

The **side-by-side report** shows, for one task, the three arms' diffs next to each other, with their scores, tokens and cost.

---

## 2. The three arms

| Arm | What the agent has |
|---|---|
| `baseline` | plain Claude Code: Grep/Glob/Read/Bash |
| `graphify` | baseline plus a Graphify code map of the subject (index file and/or skill or MCP) |
| `trailcode` | baseline plus Trail Code |

Everything else is held fixed and recorded on every run:

- the model ID and effort level;
- the CLI version;
- the system prompt and `CLAUDE.md` (identical across arms, apart from the lines that tell the agent its tool exists);
- the permission mode and the max-turns cap;
- the starting commit.

### 2.1 Model protocol per phase (identical for every developer and every arm)

Every task is done in the same fixed phases, and **each phase has exactly one pinned model and effort level**. No developer chooses a model; the harness sets it.

| Phase | What happens | Model | Effort | Mode |
|---|---|---|---|---|
| 0. Index | arm's `setup.sh` / `refresh.sh` (Graphify or Trail Code only) | the tool's own LLM, if it uses one, pinned to `M_INDEX` | `E_INDEX` | scripted |
| 1. Plan | agent reads the task and the code, writes `plan.md`; no edits | `M_PLAN` | `E_PLAN` | plan mode |
| 2. Implement | agent applies `plan.md`, makes the change, runs the visible tests | `M_IMPL` | `E_IMPL` | edits allowed |
| 3. Fix (optional, max 1) | only if the visible tests fail: one repair pass | `M_IMPL` | `E_IMPL` | edits allowed |

- **Pinned values:** the `M_*` and `E_*` values are fixed in `benchmark/models.yaml` and frozen with the plan. The suggested default is the strongest model for `M_PLAN` and a mid-tier model for `M_IMPL`, but the team picks the exact IDs once, on day 1.
- **Subagents:** any subagents the agent starts use the model of the phase they run in; the harness sets the subagent-model setting, so they can't fall back to a default.
- **Workspace settings:** the harness writes the model and effort into the run workspace's settings and passes them on the command line. Personal user settings are ignored.
- **Turn caps:** phases 1 and 2 each have their own max-turns cap, so one arm can't buy quality by planning longer.
- **Hand-made runs:** developers who run a task interactively instead of through `bench run` follow `benchmark/PROTOCOL.md`, a step-by-step script that tells them which model and effort to set, which prompt to paste, and when to move to the next phase. The transcript is then imported with `bench ingest`.
- **Enforcement:** every assistant message in the transcript names the model that answered. `bench metrics` checks each phase against `models.yaml` and marks the run **invalid** if any message came from another model, including an automatic fallback. Invalid runs are reported but excluded from the results.

An arm is a folder, `benchmark/arms/<arm>/`, holding the files copied into the run's workspace: `.mcp.json`, skills, a `setup.sh` that builds the index, and a `refresh.sh` that updates it.

---

## 3. The subject project

- **Domain:** Loan Servicing, from `curriculum/masterplan.yaml`. It uses p5 (Postgres plus the transactional outbox) and p6 (a payments context with a saga and contracts). This gives a real multi-module codebase where finding the right file is the hard part.
- **Stack:** Java only: Java 21, Spring Boot 3.3, Maven multi-module (per `stacks/java/`).
- **Location:** `benchmark/subject/`, kept apart from `projects/`, so that:
  - the curriculum stays the learner's own work;
  - the subject can be complete, with no `LEARNER:` markers.
- **Spec:** the subject is built from [`curriculum/plans/`](../curriculum/plans/README.md): the P2–P9 plans and ADRs 0005–0036. Decisions are fixed there, not re-made per run.
- **Epochs:** each project ends with a tag (`subject-p2` … `subject-p9`). Later tasks start from later tags, so the codebase grows the way it would over real iterations. This is what the "after N iterations" curve needs. Code-change tasks start from `subject-p5` or later.
- **Hidden tests:** `benchmark/tasks/<id>/hidden/` is copied in only at grading time, after the agent has finished.

## 4. Tasks

- **Count:** about 15 tasks in `benchmark/tasks/T01..T15/`.
- **Files per task:**
  - `task.md`: the exact prompt;
  - `task.yaml`: starting epoch, category, time cap and turn cap;
  - `hidden/`: the acceptance tests.

| Category | Example | Why |
|---|---|---|
| Locate / explain | "Where is the outbox row written, and in which transaction?" | pure navigation, where a code map should win most |
| Local change | add a field to `Loan` through all layers | small edits across several files |
| Cross-context | add a compensation step to the payment saga | needs the whole picture across services |
| Bug fix | a seeded bug: an outbox event published twice | search under uncertainty |
| Refactor | extract a port; move an adapter | an architecture-rule check |

The same sequence of tasks is run in the same order for every arm.

## 5. Harness (`tools/bench/`)

- **Language:** Node with no dependencies, like the other tools in `tools/`.
- **Tests:** written with `node:test`.

| Command | What it does |
|---|---|
| `bench run --arm A --task T --rep R` | 1. Makes a fresh workspace from the task's epoch tag.<br>2. Copies in the arm's files and runs `setup.sh`, timed and with its tokens counted.<br>3. Runs `claude -p` headless with `--output-format stream-json`, the pinned model and caps.<br>4. Saves the raw transcript.<br>5. Grades the result. |
| `bench ingest <transcript.jsonl> --arm A --task T` | Imports a run done interactively by a person, from the session JSONL under `~/.claude/projects/`. Lets us compare manual sessions too. |
| `bench grade <run>` | Copies in the hidden tests; runs the tests, ArchUnit, PIT and lint; computes diff stats. |
| `bench metrics <run>` | Parses the transcript into the numbers in §1.1–1.2. |
| `bench review` | Writes anonymised diff bundles for blind human review and collects the 1–5 grades. |
| `bench report` | Builds `benchmark/RESULTS.md` and an HTML report with side-by-side diffs, cumulative-cost curves with break-even, context-growth curves and the tool-call mix. |

### Run record

Each run produces one file, `benchmark/runs/<arm>/<task>/<rep>-<person>.json`:

```json
{
  "arm": "graphify", "task": "T07", "rep": 2, "person": "a",
  "env": { "cli": "...", "subject_epoch": "subject-p6", "valid": true,
           "phases": { "plan": { "model": "...", "effort": "..." }, "impl": { "model": "...", "effort": "..." } } },
  "tokens": { "input": 0, "output": 0, "cache_write": 0, "cache_read": 0 },
  "context": { "peak": 0, "per_turn": [], "compactions": 0 },
  "tools": { "calls": { "Grep": 0, "Read": 0 }, "bytes_returned": { "Grep": 0, "Read": 0 }, "wasted_reads": 0 },
  "cost": { "api_equiv_usd": 0, "cli_usd": 0,
            "by_phase": { "index": 0, "plan": 0, "impl": 0, "fix": 0 },
            "by_bucket": { "index": 0, "navigation": 0, "editing": 0, "verification": 0, "context_carry": 0 } },
  "time": { "wall_s": 0, "human_min": 0, "turns": 0 },
  "quality": { "acceptance": true, "regression": true, "arch_violations": 0, "mutation": 0.0, "lint": 0, "diff": { "files": 0, "lines": 0, "out_of_scope": 0 }, "blind": [] }
}
```

The raw transcript is stored next to it, so the numbers can be recomputed if a metric changes.

## 6. Fairness and noise

- **Repetitions:** at least 3 per arm × task. Report the median and interquartile range, not single runs.
- **Rotation:** each person runs each arm about equally (a Latin-square rotation), so the person isn't a factor.
- **Fresh starts:** a fresh workspace and a fresh session for every run. No memory or cache carried between arms.
- **Code-map cost:** the arm's index cost is always included in the cumulative curve. Reporting run cost alone would flatter the tool.
- **Pre-registration:** this file, the tasks and the rubric are frozen in a tagged commit before the first counted run.

## 7. Week plan

| Day | Person A | Person B | Person C |
|---|---|---|---|
| 1 | `bench metrics` (transcript parser), `pricing.yaml`, `models.yaml`, `PROTOCOL.md` | subject P2–P3 (domain, hexagon) | task specs T01–T05 and hidden tests |
| 2 | `bench run` (workspace, arms, headless run) | subject P4–P5 (HTTP, outbox) | T06–T10, arm setup for Graphify |
| 3 | `bench grade` | subject P6 (payments, saga), seeded bugs | T11–T15, arm setup for Trail Code, dry run |
| 4 | **Freeze (tag `bench-v1`).** Counted runs, rotation slot 1 | slot 1 | slot 1 |
| 5 | Runs, slots 2–3; `bench report` | runs | blind review of the diffs |

## 8. Open questions

1. **Trail Code:** exactly which tool and version, and how it plugs into the agent (MCP, CLI, skill)? Same question for the Graphify mode we use.
2. **Budget:** about 15 tasks × 3 arms × 3 reps is roughly 135 runs. The cost cap per run, and the total budget, are still to set.

Decided:
- **Stack:** Java only.
- **Pricing:** API-equivalent cost at list prices, with cost attribution (§1.2).
- **Models:** one pinned model and effort per phase, the same for everyone, enforced from the transcript (§2.1). The exact model IDs are picked on day 1.
