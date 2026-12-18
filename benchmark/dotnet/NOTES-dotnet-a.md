# Trail arm, person a: .NET port P2N–P6N next to the Java trail build B2–B6

One rep per task. Same models as the Java runs: Opus 5.5 (high effort) plans and Sonnet 5.5 (medium effort) implements.
Every phase ran with the 1M context window. For .NET it is recorded per phase in each run record; for Java it is in the
transcripts (`modelUsage.contextWindow`).

The two task sets ask for different things:
- **Java (B2–B6, `benchmark/runs/trailcode/`, person t):** build each project from its plan.
- **.NET (P2N–P6N, `benchmark/dotnet/runs/trail/`, person a):** port the finished Java code of each project to .NET 10 / C# 14 and keep its behaviour.
  - The port gets the trail arm's own Java tree for that project (local tag `subject-pN`) read-only under `spec/java/`, along with the same plans.
  - It starts from the trail arm's previous .NET port (local tag `dotnet-pN`).

So these numbers compare porting with building. They don't compare Java with .NET for the same task. Both chains are trail's
own: each task builds on what the trail arm produced in the task before.

## Per project

| Project | Stack | Cost | Plan / impl (+fix) | Time | Turns (own + subagent) | Files / lines | Tests after | Peak context |
|---|---|---|---|---|---|---|---|---|
| P2 core | Java | $1.96 | 1.25 / 0.71 | 9 min | 28 | 23 / 1,018 | 78 | 87k |
| | .NET | $1.83 | 1.15 / 0.68 | 7 min | 24 | 24 / 993 | 88 | 86k |
| P3 hexagon | Java | $2.07 | 1.10 / 0.96 | 12 min | 31 | 48 / 1,794 | 115 | 100k |
| | .NET | $2.58 | 1.30 / 1.28 | 12 min | 37 | 45 / 2,295 | 126 | 141k |
| P4 HTTP | Java | $2.26 | 1.13 / 1.13 | 15 min | 31 | 27 / 1,779 | 142 | 113k |
| | .NET | $2.96 | 1.57 / 1.39 | 14 min | 46 | 35 / 1,840 | 159 | 150k |
| P5 Postgres, outbox, Kafka | Java | $4.09 | 2.22 / 1.87 | 24 min | 42 | 63 / 3,474 | 184 | 184k |
| | .NET | $4.79 | 2.29 / 2.50 | 41 min | 73 | 70 / 4,393 | 201 | 226k |
| P6 payments, saga | Java | $12.33 | 2.84 / 9.49 | 104 min | 141 | 181 / 9,406 | 306 | 534k |
| | .NET | $16.33 | 7.93 / 8.22 + 0.18 | 49 min | 57 + 277 | 187 / 10,008 | 320 | 194k |
| **Total** | Java | **$22.71** | 8.55 / 14.17 | 2 h 43 min | | | | |
| | .NET | **$28.50** | 14.25 / 14.26 | 2 h 3 min | | | | |

- **Cost:** API-equivalent at list prices (`pricing.yaml`). It matches the CLI's own total for every run.
- **Time:** the wall time of the plan, impl and fix sessions. Indexing (`trail init`, no LLM) and grading are not included.
- **Tests after:** every test in the solution at the end of that project, from the regression run (surefire for Java, TRX for .NET).
- **Validity:** every .NET run is valid. No phase ended in an API error, no run was capped, and no diff was empty. Each plan
  was saved from the plan-mode plan file. Architecture tests are clean in every run: 9, 16, 21, 26 and 41 of them, 0 failed.
- **Hygiene:**
  - Nothing in `spec/`, `curriculum/` or `nuget.config` changed, and no test is skipped (0 `NotExecuted`, no `Skip =`).
  - The only existing tests a port changed are ones the Java code changed in the same project (P3: `LoanTest`, `LoanTransitionTableTest`, the architecture test), plus fixtures and project files.
- **Tags:** each `dotnet-pN` points at the commit that promoted that run. The promoted tree builds and passes `dotnet test` from a clean copy.
- **Fix pass:** P6N is the only run that needed one (below).

`bench report` for this bench folder is in `RESULTS.md` next to this file: 5 valid runs, 100% pass, $2.96 median per run.

## What the numbers say

1. **Porting cost about a quarter more than building ($28.50 vs $22.71).**
   - All of the difference is in planning: $14.25 vs $8.55. Implementing cost the same ($14.26 vs $14.17).
   - P2 was cheaper to port than to build. From P3 on, the planner reads two codebases before it writes: the Java code to match and the .NET code to build on.
   - For reference, emarcu's baseline .NET port (no trail) cost $29.23 in total.
2. **P6N used subagents, so its turns and time are not comparable with B6.**
   - The planner made 3 Agent calls and the implementer 7. 277 of P6N's 334 messages are subagent messages.
   - P6N's main sessions needed only 57 turns. Its largest context was 194k across all sessions, subagents included, against B6's 534k.
   - P6N took 49 min against 104 for B6, because the subagents ran in parallel. It was still the most expensive run: subagent reads are priced too.
   - No other run, Java or .NET, used subagents.
3. **Navigation is the biggest bucket in the .NET runs, and it grows with the code.**
   - .NET navigation rose from $0.64 at P2N to $6.60 at P6N. The Java runs went from $0.81 to $3.22.
   - In the Java runs, editing was about as large as navigation (B6: $3.85 editing vs $3.22 navigation).
4. **Context carry grows fastest in the longest sessions.** P5N carried $1.13 against B5's $0.47: 73 turns in one implementer session, against 42.
5. **Two numbers need a caveat.**
   - **Plan handed to impl:** in the Java trail runs, impl got only the plan phase's short final answer (see Harness below). In the .NET runs it got the full plan file, which is longer.
   - **CLI:** the Java runs used CLI 2.1.302, the .NET runs 2.1.305.

Cost buckets ($, estimated split; the totals are exact). Both stacks are split with the current classifier: the Java records
were recomputed in memory only, and their stored files are unchanged.

| Project | Stack | navigation | editing + verification | context carry | other |
|---|---|---|---|---|---|
| P2 | Java / .NET | 0.81 / 0.64 | 0.64 / 0.64 | 0.20 / 0.15 | 0.31 / 0.39 |
| P3 | Java / .NET | 0.83 / 1.10 | 0.81 / 0.92 | 0.24 / 0.37 | 0.19 / 0.19 |
| P4 | Java / .NET | 0.96 / 1.39 | 0.94 / 0.84 | 0.25 / 0.47 | 0.11 / 0.26 |
| P5 | Java / .NET | 1.59 / 2.10 | 1.77 / 1.35 | 0.47 / 1.13 | 0.26 / 0.21 |
| P6 | Java / .NET | 3.22 / 6.60 | 4.63 / 3.58 | 4.33 / 4.04 | 0.15 / 2.11 |
| **Total** | Java / .NET | 7.41 / 11.83 | 8.79 / 7.33 | 5.49 / 6.16 | 1.02 / 3.16 |

- **Editing and verification are added together:** a shell command that writes a file and runs `dotnet test` counts as editing.
- **P6N's "other":** mostly the turns that start subagents.

## Behaviour the port could not keep exactly

These come from each run's final summary (`impl.jsonl`, last result). P6N's implementer ended before writing its
summary, so its items come from its plan's "Differences to report" section, checked against the code where marked.

- **Numbers:**
  - `decimal` holds 28–29 significant digits, where `BigDecimal` has no limit.
    - P2: an amount past that limit throws `OverflowException`.
    - P4: an HTTP amount past it gets a 400.
  - The P3 schedule maths uses `decimal` where Java uses `DECIMAL128` (34 digits). The results are rounded to cents, so they could differ only at a half-cent knife-edge below 1e-20. Unlike the baseline port, there is no exact 34-digit helper.
  - Java's UP, HALF_DOWN and UNNECESSARY rounding modes have no .NET equivalent. No vector or test uses them, and every rounding vector passes.
- **Types and errors:**
  - `Currency` is a hard-coded ISO 4217 table, because .NET has no `java.util.Currency`.
  - `Guid` and `decimal` can't be null, so null-uuid tests check `Guid.Empty` instead, and the null-amount check is dropped.
  - `NullPointerException` and `IllegalArgumentException` become `ArgumentNullException` and `ArgumentException`.
  - Sealed interfaces become closed hierarchies (private or `private protected` constructors). A reflection test replaces compiler exhaustiveness.
  - `Optional` becomes nullable, `Clock` becomes `TimeProvider`, and package-private becomes `internal`.
- **HTTP (P4):**
  - The same `loan-api.yaml` (byte-identical) generates the controllers through NSwag.
  - NSwag ignores `numberType`, so the interest rate arrives as `double` and is converted to `decimal`.
  - The 400 `detail` text differs from Spring's. Status, `type` and `code` match.
  - Health endpoints return `application/json`, not Actuator's vendor content type.
  - The `Idempotency-Key` 1..255 length is checked by hand.
- **Persistence (P5, P6):**
  - The SQL migrations are byte-identical. DbUp journals them to `schemaversions`, not `flyway_schema_history`.
  - From `DATABASE_URL`, only `sslmode` is read from the query.
  - An idempotent replay returns the stored body from a `jsonb` column, so the JSON is equal but its key order may differ.
  - Tests migrate once up front, so the host's own start-up migration is not covered by a test.
- **Messaging (P5, P6):**
  - The event and message schemas are byte-identical.
  - Confluent's producer has no `max.block.ms`: a send timeout bounds the wait for the ack instead.
  - The P6 retry and dead-letter handling is a hand-written consumer loop. It keeps the same backoff (1–16 s, 5 retries), the same no-retry rule for malformed messages and the same `<topic>.dlt` name, but its DLT headers only approximate Spring's.
- **Contracts (P6):**
  - Spring Cloud Contract's Groovy contracts (`contracts/scc/`, 7 files) are not ported.
  - PactNet replaces them: 3 committed pact files in `contracts/pact/` with provider and consumer tests, covering the same HTTP, command and reply interactions.
- **Configuration (P6):**
  - The payments host reads `payments.json`, not `appsettings.json`.
  - The saga timeout accepts a TimeSpan as well as ISO 8601.

## Quality findings in the port

- **P6N's implementer ended before it finished.**
  - It started the system-tests project in a background subagent, then ended its own session waiting for it. The CLI stopped the subagent 10 minutes later.
  - As a result, the session never ran its final build and test, and saved no trail learning (P2N–P5N each saved one).
  - The visible tests then failed once, so the harness ran its single fix pass. That pass couldn't reproduce the failure and changed nothing. Grading passed twice.
- **One test is flaky:** `PaymentsConsumesLoanRepliesContractTest.ARedeliveredReplyDoesNotRefundTwice`.
  - It failed in the impl verify run and in 1 of 5 standalone reruns of the system tests. It passed in both grading runs and in the clean-copy check.
  - It was left as the agent wrote it.
- **Two schema tests depend on the checkout path:** in `PaymentsMessagingTest`, they fail when the checkout path is long enough for Windows `\\?\` paths, because a relative path with `/` goes through `Path.Combine`. They pass at a normal path such as the repo's.

## Harness changes made for these runs

- **(a) Plan handoff:**
  - Plan mode now writes its plan file into the workspace (`.bench/plans`). The run saves it as `plan.md` and the final answer as `plan-answer.md`, and deletes it before impl.
  - `~/.claude/plans` is denied for Read and Edit. That holds even with all permissions bypassed, which I tested.
  - The Java trail runs' `plan.md` holds only the short final answer; their full plans stayed in `~/.claude/plans`.
- **(b) Run record:** each phase now records its model, effort, context window (`modelUsage.contextWindow`) and peak context.
- **(c) Invalid runs:**
  - A phase that ends in an API error stops and invalidates the run, and so does an empty diff.
  - Capped runs are not graded, and only the session's own turns count toward the turn cap.
- **Bugs found during the runs:**
  - TRX architecture tests are matched by class name too, because xUnit display names drop the class. Each is counted once per test id, since acceptance and regression both leave a `.trx`.
  - A session resumed by background subagents emits several `result` events. Its wall time is now its transcript span; before, it was only the last segment (P6N read 376 s instead of 2,952 s).
  - `bench report` skips each run's `index.json`.
- **Not done:** `trail update .` does not exist in trail 0.30.5, so the arm keeps the Java arm's `trail init … --plain` and `trail build`. Both are AST only, with no LLM.
