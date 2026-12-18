# .NET port benchmark, graphify arm, person a (2026-12-17 to 2026-12-18)

The Java subject (`benchmark/subject`, tags `subject-p2` to `subject-p6`) was ported to .NET 10 / C# 14 one project at a time, with the graphify arm, 1 repetition, person a. Opus 5.5 (high) planned, Sonnet 5.5 (medium) implemented, as in the Java runs B2 to B6. The code is in `benchmark/subject-dotnet/`, tags `dotnet-p2` to `dotnet-p6`. The Java benchmark, tags and runs were not touched.

## Result in one paragraph

All five ports exist and build. Four of them passed every check on the agent's own work (P2, P3, P4, P6). **P5 failed grading**: 400 of 401 tests passed, but 1 to 3 Kafka/database tests failed depending on test class order. P5 is counted as failed; I then fixed the two test fixtures by hand (a separate, labelled commit) so that P6 could start from a green base. P6 was the hardest to get through: four attempts were cut off by the 5-hour usage limit or by low memory, and the counted P6 run is a combination of one plan session and two implement sessions (see below). Over P2 to P6 the .NET ports cost about 1.9 times the Java graphify runs (CLI-reported $36.49 against $19.14) and took about the same wall time (110 against 102 minutes), with 2.3 times as many turns (563 against 248).

## Per project, .NET next to the Java graphify run

Java numbers are from `benchmark/runs/graphify/B2` to `B6`. "CLI cost" is the cost the Claude CLI reports; "harness cost" is the harness's own price list calculation (the two differ, see Caveats). Test counts are the totals of the finished solution, not per project.

| Project | CLI cost .NET / Java | Harness cost .NET / Java | Minutes .NET / Java | Turns .NET / Java | Files / lines .NET | Files / lines Java | Tests .NET / Java | Peak context .NET / Java |
|---|---|---|---|---|---|---|---|---|
| P2 | $2.07 / $1.33 | $0.87 / $0.62 | 9 / 6 | 26 / 17 | 35 / 1,611 | 25 / 999 | 139 / 87 | 103,232 / 89,624 |
| P3 | $3.68 / $2.38 | $1.72 / $0.91 | 15 / 11 | 45 / 26 | 58 / 3,655 | 52 / 2,670 | 215 / 138 | 190,174 / 122,095 |
| P4 | $6.61 / $2.55 | $3.08 / $1.09 | 29 / 13 | 69 / 33 | 53 / 3,723 | 30 / 2,079 | 349 / 184 | 307,699 / 124,530 |
| P5 (failed) | $6.00 / $3.89 | $3.13 / $1.70 | 20 / 20 | 82 / 47 | 90 / 3,814 | 60 / 3,812 | 401 / 232 | 245,689 / 201,595 |
| P6 | $18.14 / $9.00 | $11.27 / $4.34 | 37 / 52 | 341 / 125 | 221 / 12,502 | 182 / 12,961 | 548 / 378 | 276,027 / 364,082 |
| **Total** | $36.49 / $19.14 | $20.08 / $8.65 | 110 / 102 | 563 / 248 | | | | |

Run quality, .NET: no skipped tests anywhere; architecture tests 2, 11, 20, 20, 34 and all clean; no fix pass was needed in any run; every counted run got the full plan (`plan_source: plan-file`); context window 1,000,000 for both models in every phase.

## Where the money goes (harness price list, $ per run, .NET / Java)

| Project | navigation | editing | verification | context carry | other | plan phase | implement + fix |
|---|---|---|---|---|---|---|---|
| P2 | $0.51 / $0.17 | $0.01 / $0.05 | $0.05 / $0.23 | $0.25 / $0.14 | $0.04 / $0.04 | $0.60 / $0.48 | $0.26 / $0.15 |
| P3 | $0.78 / $0.24 | $0.02 / $0.11 | $0.27 / $0.29 | $0.60 / $0.24 | $0.05 / $0.03 | $0.81 / $0.48 | $0.91 / $0.43 |
| P4 | $1.05 / $0.46 | $0.05 / $0.11 | $0.64 / $0.18 | $1.29 / $0.31 | $0.05 / $0.03 | $1.21 / $0.58 | $1.87 / $0.50 |
| P5 | $0.70 / $0.72 | $0.02 / $0.10 | $0.11 / $0.21 | $1.57 / $0.63 | $0.73 / $0.03 | $1.90 / $0.73 | $1.23 / $0.97 |
| P6 | $4.82 / $1.46 | $0.38 / $0.07 | $0.33 / $0.59 | $5.34 / $2.18 | $0.40 / $0.05 | $6.95 / $1.32 | $4.33 / $3.02 |

Navigation plus context carry (what reading and carrying a large context cost) is the largest part of the .NET bill in P4 to P6. `bench report` (`RESULTS.md`, `RESULTS.html`) has the medians over the five runs: $3.08 per run, 80% pass, no index cost (the graphify arm is AST only, no LLM).

The Graphify map was barely used in either language: one or two `graphify` commands per run, in all ten runs, so the arm comparison says little about the value of the map itself.

## How the counted runs went

- **P2N, P3N, P4N:** one attempt each, all checks passed. P4N's first attempt hit the usage limit in the plan phase (filed as an uncounted attempt).
- **P5N: counted as failed.** The run is valid (no API error, full plan, 90 files, nothing out of scope) but `dotnet test` fails: three test classes (`AtomicityTests`, `RelayCrashTests`, `CrashRecoveryTests`) depend on which class runs first. Two of them query Postgres in their constructors before any service has migrated the shared database ("relation outbox does not exist"), and one subscribes to Kafka before the relay has created the topic. Java's versions of the same tests pass because Spring migrates the database when the test context starts and the Java Kafka consumer waits for a missing topic. Across 9 runs of the bootstrap tests 4 failed, always different tests. The service code itself was not at fault.
  - Commit `4e9cde8` holds the agent's code as it left it (no tag). Commit `4c416e1` is **my manual fix of two test fixtures** (`TestPostgres.cs`: migrate once at start; `KafkaSupport.cs`: keep polling on "unknown topic"), tagged `dotnet-p5`. After it the bootstrap tests passed 8 of 8 and the whole solution (401 tests) passed. P6N started from that tag.
- **P6N: a composite run.** Four attempts were needed:
  1. usage limit after $10.84 of CLI spend;
  2. killed for low memory in the plan phase;
  3. plan phase stopped at the 60-turn cap, because the harness counted a subagent's messages as turns (fixed);
  4. plan phase complete (Opus, $10.93, 11 minutes), implement phase cut off by the usage limit after 2 minutes and 18 changed files.

  The counted P6N is attempt 4, finished with `bench continue`: a new Sonnet implement session in the same workspace, given the same task and the saved plan, told that an earlier session had already changed files. Its cost, turns and time are added to the run (plan $6.95 harness price, implement $4.33). Two things make this differ from a normal run: the second implement session had to re-read the workspace (a small extra cost), and the five hours between the cut-off and the continuation are not in the wall time (2,227 s = plan plus both implement sessions).

## Uncounted attempts (`benchmark/dotnet/dry-runs/`, each with a `REASON.md`)

| Attempt | Why | CLI cost | Harness cost |
|---|---|---|---|
| P4N-usage-limit | usage limit in plan phase | $2.20 | $0.70 |
| P5N-low-memory | killed for low memory during implement | $2.92 (plan only) | $3.13 |
| P5N-usage-limit | usage limit during implement | $5.92 | $2.94 |
| P6N-usage-limit | usage limit during implement | $10.84 | $6.71 |
| P6N-low-memory | killed for low memory in plan | not reported | $3.02 |
| P6N-plan-turn-cap | plan stopped by the turn cap (subagent turns counted) | not reported | $3.16 |
| **Total** | | at least $21.88 | $19.66 |

The Java series also had uncounted attempts (see `benchmark/graphify-p2-p6/discarded-attempts/`); the counted and uncounted spend of the .NET series together is at least $58 CLI-reported.

## Behaviour the port could not keep

This is what the agents reported in their final summaries, plus three things I checked myself (marked *checked*). I did not run the Java and .NET services side by side, so claims about Spring or Jackson texts are the agents' memory of those libraries, not comparisons.

**Value ranges and nulls (P2, P3)**
- `decimal` holds 96 bits, so amounts above about 7.9e26 (at 2 decimals) throw `OverflowException`; Java's `BigDecimal` is unbounded. Inputs keep at most 28 to 29 digits; the schedule maths uses a 34-digit internal type.
- `DateOnly` stops at year 9999; a schedule running past it throws.
- Null checks on value types (`decimal`, `Guid`, `DateOnly`) cannot be written, so the Java assertions for null amount, null id and null dates have no exact counterpart.
- Exception types differ: `ArgumentNullException` / `ArgumentException` / `InvalidOperationException` instead of `NullPointerException` / `IllegalArgumentException` / `IllegalStateException`. `ArgumentNullException` is an `ArgumentException`, which Java's two types are not.
- Exhaustiveness over sealed hierarchies (loan state, domain exceptions, events) is enforced through a `Match` method, not a compiler-checked `switch`; a sixth state breaks callers of `Match`, not every `switch`. Other assemblies cannot add states, but the compiler does not enforce it as it does for Java's `sealed`.
- The message for amounts below 0.000001 printed `1E-7` in Java; fixed in P4 by a `DecimalText` class.
- **Currency table** (*checked*): written from memory, since the JDK's table is not in `spec/`. Compared with JDK 21.0.6, the 228 codes in the port have the same fraction digits as the JDK for every code both know, but 6 JDK codes are missing (AYM, RUR, USS, VEB, XCG, ZWG) and 2 extra ones exist (PLZ, UYW). An unknown code throws `ArgumentException` with the default .NET message.

**HTTP (P4)**
- Dates outside years 1 to 9999 get a 400 (Java's `LocalDate` accepts them). Text after the closing brace of a JSON body is a 400 (Jackson ignores it).
- The `detail` of a bad `Idempotency-Key` length names the parameter (`activateLoan.idempotencyKey: size must be between 1 and 255`); Java's text depends on compiler flags.
- No automatic HEAD or OPTIONS answers, since they are not in the OpenAPI file; Spring answers them implicitly.
- Health responses use `application/json`, not Actuator's vendor type; the order of `groups` in `/health` is a guess.
- NSwag abstract base classes instead of openapi-generator interfaces.
- The 404, 405, 406 and 415 `detail` strings, the `Accept` / `Allow` headers and Jackson's coercion rules (ints, UUIDs, dates) follow Spring 6.1 and Jackson as the agent remembered them; **not verified against a running Java service**. The 415 detail repeats the raw `Content-Type` header, so a charset shows as `text/plain; charset=utf-8` where Spring prints it without the space.
- `OpenAPI` file for P4 identical to the Java one (*checked*, byte comparison); for P5 the contract and infra files are identical to Java (*checked*). Not checked for P6.

**Persistence and messaging (P5)**
- The migration journal table is DbUp's `schemaversions`, not Flyway's `flyway_schema_history`. `DATABASE_URL` becomes an Npgsql connection string instead of `spring.datasource.*`.
- SQL parameters are `@x`; `IN (:ids)` became `= ANY(@ids)`. Results are identical.
- Retriable Kafka errors are a fixed set of librdkafka error codes, not Java's `RetriableException` hierarchy. The relay service retries topic creation up to 5 times, 2 seconds apart, which Spring's `KafkaAdmin` does not.
- Test exceptions map differently (`RecordTooLargeException` to `KafkaException(MsgSizeTooLarge)`, outage to `AggregateException(Local_MsgTimedOut)`).

**Payments service and contracts (P6)**
- **Contracts:** Spring Cloud Contract's Groovy DSL cannot be read in .NET, so the contracts are Pact V4 JSON files in `contracts/pact/`, translated one to one, and PactNet's verifier replaces the generated producer tests. The Pact files carry no Kafka key or header, as the Groovy contracts did not.
- The dead-letter headers (`kafka_dlt-exception-*`) carry .NET type names and stack traces. Retry with backoff and dead-lettering are hand-written in-process code, not Spring's `DefaultErrorHandler`.
- The `payments.saga.failed` metric is a `System.Diagnostics.Metrics` counter, with no Micrometer registry or metrics endpoint.
- Tests whose exception types differ: duplicate refund (`PostgresException` 23505 instead of `DuplicateKeyException`), permission-denied checks (`PostgresException` instead of `SQLException`), rollback (a thrown exception inside the transaction instead of `setRollbackOnly`), null refund reason (`InvalidOperationException` instead of `NullPointerException`).
- The retry listener test counts handler calls for its own loan id so records from earlier test classes cannot make it flaky; it still expects exactly 5 calls and then the dead-letter topic. This is a changed test, not a straight port.
- `PaymentAllocationSagaTests` has 18 methods, matching the Java class, where the plan said 16. One extra test (`the_command_id_is_the_javas_name_based_uuid`) has no Java counterpart.
- The planned script that compares Java and .NET test cases class by class was **not run**; the per-class test counts in the agent's summary are not a checked match. Total counts are 548 .NET against 378 Java.

## Caveats on the numbers

- **Harness cost is far below CLI cost** (about half, $20.08 against $36.49). The cause was not investigated. A likely contributor: `pricing.yaml` uses the 5-minute cache write rate while the transcripts show 1-hour cache writes. Both figures are given everywhere; use the ratio .NET to Java, which is similar in both (2.3 and 1.9), not the absolute dollars.
- **One run per project, one person**: no spread, no significance. P5 failed and P6 is a composite, so single projects should not be over-read. The sums are over the five runs as they happened.
- **The Java runs had a weaker plan hand-over.** Their `plan.md` held only the closing chat summary of the plan phase (they say "the plan is also saved at ~/.claude/plans/..."), so the Java implement phase received the summary, not the full plan. The .NET runs received the full plan file (for example 18.8 KB for P6). That may make the .NET implement phase cheaper or better directed than Java's, and its plan phase no more expensive; the comparison is not exactly like for like.
- **Different tasks, not the same task twice**: a port against a spec in front of the agent (the finished Java code is in `spec/java/`) is a different job from building from a plan. The .NET code is larger in test count (more tests than Java in every project) because the plans required one .NET test per Java test and the agents added .NET-specific ones.
- Wall time of a phase with several result events is now the timestamp span (see the harness list); earlier runs had one result event each, so they are unchanged.
- Memory: Claude Code stopped background runs because the machine ran low on memory (the end of P4N's first attempt, P5N once, P6N once); the P5N and P6N ones are among the uncounted attempts. Free memory had to be cleared by hand before P5N and P6N could run.

## Harness changes (all in `tools/bench`, committed before or during the series)

Before any counted run (as asked):
1. **Plan saved as `plan.md`**: in plan mode the plan is a file and the chat reply is only a summary. The harness now sets `plansDirectory` to `.bench/plans` in the workspace, denies reading or editing `~/.claude/plans`, saves the latest plan file as `plan.md` and the reply as `plan-reply.md`. A run is invalid if a tool call names `~/.claude/plans`.
2. **Context window and effort per phase** are recorded in each run record (`env.phases.<phase>.context_window`, `.effort`), the window from `modelUsage.contextWindow`.
3. **Invalid runs**: a phase that ends with an API error or without a result event, or an implement phase with an empty diff, marks the run invalid; the later phases are skipped after a failed phase.

Added during the series:
- .NET test results are read from `.trx` files (test counts, skipped, architecture classes); `dotnet build` counts as verification in the cost buckets.
- Only the main agent's messages count toward a phase's turn cap (a subagent's did before).
- A phase that hits the usage limit now waits for the reset time in the transcript and resumes the same session; segments are summed (cost, turns, time) and the wait is not counted. **This code path was never exercised by a real usage limit.** `bench continue` finishes a cut-off run in its workspace; it was used once (P6N).
- Phase wall time uses the timestamp span when a phase has several result events.

Known and not fixed: `diffStats` in `grade.mjs` drops the shared part of a renamed path (`loan-service/{src/A => tests/B}/X.cs`), which wrongly flagged one file as out of scope in P5N. `benchmark/dotnet/promote.mjs` does its own scope check from the plain file list, so the .NET checks are not affected.

## Files

- `benchmark/dotnet/`: `tasks/P2N` to `P6N`, `arms/graphify`, `shared/`, `models.yaml`, `pricing.yaml` (copies of the Java ones), `runs/graphify/P*N/`, `dry-runs/`, `RESULTS.md`, `RESULTS.html`, this file.
- `benchmark/dotnet/promote.mjs`: checks a run the way the Java runs were checked, then copies the workspace to `benchmark/subject-dotnet/`, commits and tags. `benchmark/dotnet/compare.mjs`: the table above.
- `benchmark/subject-dotnet/`: the .NET code at `dotnet-p6`; tags `dotnet-p2` to `dotnet-p6` are local only.
- Everything is committed locally; nothing was pushed.
