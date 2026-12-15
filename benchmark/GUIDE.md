# Benchmark guide

How to run the benchmark in [`PLAN.md`](PLAN.md). The tool is `tools/bench/bench.mjs` (Node, no dependencies):

```bash
node tools/bench/bench.mjs <command>        # or: alias bench='node tools/bench/bench.mjs'
```

This branch is spec-driven: there are no scaffolding agents and no buddy. Agents get a task prompt and the plan files, nothing else.

## The idea in one minute

- A **task** is a folder in `benchmark/tasks/<id>/` (prompt, start commit, caps, grading commands).
- An **arm** is a way of working: `baseline`, `graphify`, `trailcode` (agent runs), or `human` (written by hand, no AI). Arms are just folders in `benchmark/arms/`; add one to try another method.
- A **run** = one arm × one task × one repetition × one person. It leaves `benchmark/runs/<arm>/<task>/<rep>-<person>.json` plus the raw transcripts next to it.
- Every run uses a fresh workspace **outside the repo** (`%TEMP%/bench-work`), so the agent never sees this repo's `CLAUDE.md`.
- Phases per run: `index` (arm setup) → `plan` (plan mode, strong model) → `impl` (edits, mid model) → optional single `fix`. Models come from `models.yaml` only.

## One-time setup (day 1, then freeze)

1. **Prices.** Fill `benchmark/pricing.yaml` from the [official pricing page](https://platform.claude.com/docs/en/about-claude/pricing) and set `as_of`. All rates are USD per million tokens. It ships empty on purpose: the 5.x prices were inconsistent across the sources I found.
2. **Models.** Confirm the model and effort for `plan` and `impl` in `benchmark/models.yaml`.
3. **Arms.** Decide the exact Graphify / Trail Code tool and version (PLAN open question 1), then edit `benchmark/arms/<arm>/`:
   - `setup.sh` builds the map; `refresh.sh` updates it. Both read the command from an env variable (`GRAPHIFY_CMD`, `TRAILCODE_CMD`), so set that in your shell or edit the script.
   - `.mcp.json` registers the tool as an MCP server, if it has one.
   - `CLAUDE.append.md` is the only text that differs between arms: it tells the agent its tool exists.
   - If the tool calls an LLM while indexing, the script must write its token usage to `.bench/index-usage.json` (`{"model","input","output","cache_write","cache_read"}`). That is how index cost gets counted.
   - `arm.yaml` `ignore:` lists generated paths so the map does not count as the agent's diff.
4. `node tools/bench/bench.mjs check` must print `✓ ok`.
5. Tag the commit `bench-v1` before the first counted run.

## The subject and its tags

Tasks start from `subject-pN` tags of `benchmark/subject/` (see `curriculum/plans/README.md`). Someone builds the reference subject once (the **build tasks** below can do it) and tags each project. Until a tag exists, `bench run` stops with a message saying so.

## Tasks

- **Normal tasks** (`T01`…): copy `benchmark/tasks/_template/`. `locate` tasks use `phases: [plan]` and `answer_must_contain:` (the plan-phase answer is graded). Other tasks put their acceptance tests in `hidden/`; they are copied in only at grading time.
- **Build tasks** `B2`…`B6` (scope: **P2–P6**; P1 is the hand-written input). Each says "implement project Pn from `curriculum/plans/`". They give you **the full project built by each method** to compare with a manual build. `B2` starts from the hand-written P1 (copied in); `B3` starts from `subject-p2`, … `B6` from `subject-p5`. `B7`–`B9` (P7–P9: images/compose, k8s, cloud) are **stretch**: only after P2–P6 are done. They have no meaningful automated acceptance yet (add `hidden/` tests or change `grade:` first), and `B9` forbids real AWS. For a fair comparison start every arm from the *same* tag.

## Run one task with an agent arm

```bash
node tools/bench/bench.mjs run --arm baseline --task B3 --rep 1 --person a
```

This builds the workspace, runs `setup.sh`, runs the plan phase and the implement phase with the pinned models, runs the visible tests (one fix pass if they fail), saves the transcripts, computes metrics and grades. Phases stop at their turn cap (`models.yaml`, or `max_turns_*` in the task).

Rotate people across arms (Latin square, PLAN §6) and do at least 3 reps per arm × task.

## Run a task by hand (interactive session, or no AI at all)

For a session in the Claude Code UI:

```bash
node tools/bench/bench.mjs prepare --arm graphify --task B3 --person b     # prints the workspace path
# work in that folder following benchmark/PROTOCOL.md (set the model/effort per phase)
node tools/bench/bench.mjs ingest --arm graphify --task B3 --person b \
  --plan <plan-session>.jsonl --impl <impl-session>.jsonl --workspace <path> --human-min 25
```

Session files are in `~/.claude/projects/<workspace>/*.jsonl`. For code written **entirely by hand**, use arm `human` and leave out the transcripts:

```bash
node tools/bench/bench.mjs prepare --arm human --task B3 --person a
# write the code in the workspace, time yourself
node tools/bench/bench.mjs ingest --arm human --task B3 --person a --workspace <path> --human-min 240
```

Hand-written runs get no token or dollar figures, only quality and human minutes.

## Measure the code map's own cost

```bash
node tools/bench/bench.mjs overhead --arm graphify --from subject-p5 --to subject-p6
```

Builds the map at `--from`, moves the code to `--to`, refreshes, and stores both costs in `benchmark/overhead/`. The report uses it for the cumulative-cost curve. Without it, the report assumes a refresh costs as much as the setup and says so.

## Blind review

```bash
node tools/bench/bench.mjs review --build                               # anonymised bundles in benchmark/review/bundles/
# each person reads a bundle (not review/.key.json) and scores it with RUBRIC.md
node tools/bench/bench.mjs review --grade 3fa9c1 --by a --scores 4,3,5,4  # correctness,fit,readability,scope
node tools/bench/bench.mjs review --apply                               # merge into the run records
```

## Report

```bash
node tools/bench/bench.mjs report --rate 60      # --rate = hourly cost of a developer, for the profitability view
```

Writes `benchmark/RESULTS.md` and `benchmark/RESULTS.html` (tables, cumulative-cost curves with break-even, context growth, tool-call mix, side-by-side diffs). Medians and IQR are over valid runs only.

## Other commands

- `bench grade <run.json>`: re-grade a run (needs its workspace to still exist).
- `bench metrics [<run.json>]`: recompute every number from the stored transcripts, for example after fixing `pricing.yaml`.

## Reading the results

- **Invalid runs** (a message came from another model, or a turn/time cap was hit) are listed in the report's run counts and excluded from the numbers.
- `context carry` in the cost table is cache-read cost: what a big context costs per turn. `index` is the code map's own LLM cost. If the map costs more than it saves on a young codebase, the cumulative table shows break-even as `not reached`.
- Cost per success divides all spend by passing tasks, so a cheap failure does not look like a win.

## Known limits

- Your personal `~/.claude/CLAUDE.md` may still load. Check the first message of a transcript on the first dry run. `--bare` would avoid it but needs an API key rather than a subscription login.
- Edits made by `bench overhead` overwrite files but do not delete files removed between tags.

## Branching and CI

- `ai-benchmark` stays clean and green. Each colleague branches from it (`git switch -c bench/<name> ai-benchmark`), runs their slots, and commits only `benchmark/runs/**`, `benchmark/overhead/**`, `benchmark/review/grades/**` and their subject work. Open a PR into `ai-benchmark`.
- CI (`.github/workflows/ci.yml`) runs the `tools/bench` and `tools/masterplan-lint` tests on every PR, and builds `benchmark/subject` with Maven once it exists. The old learner/Junie/cloud-sync workflows were removed.
- Run records have unique names (`<rep>-<person>.json`), so PRs from different people do not conflict.
