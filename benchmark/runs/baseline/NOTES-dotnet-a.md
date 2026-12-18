# Baseline arm, person a: .NET port P2N–P6N next to the Java build B2–B6

One rep per task. Same models as the Java runs: Opus 5.5 (high effort) plans and Sonnet 5.5 (medium effort) implements,
both with the 1M context window, recorded per phase in each run record.

The two task sets ask for different things:
- **Java (B2–B6):** build each project from its plan.
- **.NET (P2N–P6N):** port the finished Java code of each project to .NET 10 / C# 14, keeping its behaviour.
  - The port gets the Java tree of that project read-only under `spec/java/`, along with the same plans.
  - It starts from the previous .NET tag.

So these numbers compare the cost of porting with the cost of building. They don't compare Java with .NET for the same task.

## Per project

| Project | Stack | Cost | Plan / impl | Time | Turns (own + subagent) | Files / lines | Tests after | Peak context |
|---|---|---|---|---|---|---|---|---|
| P2 core | Java | $1.81 | 0.97 / 0.84 | 7 min | 21 | 26 / 1,409 | 98 | 99k |
| | .NET | $2.03 | 1.35 / 0.68 | 8 min | 28 | 33 / 1,423 | 114 | 100k |
| P3 hexagon | Java | $2.16 | 1.09 / 1.07 | 10 min | 25 | 61 / 2,760 | 165 | 113k |
| | .NET | $3.35 | 2.06 / 1.28 | 12 min | 36 | 57 / 3,452 | 183 | 154k |
| P4 HTTP | Java | $3.04 | 1.41 / 1.63 | 16 min | 36 | 31 / 2,346 | 210 | 157k |
| | .NET | $3.40 | 2.06 / 1.34 | 13 min | 44 | 39 / 2,340 | 229 | 158k |
| P5 Postgres, outbox, Kafka | Java | $4.20 | 1.78 / 2.42 | 24 min | 46 | 57 / 3,867 | 287 | 212k |
| | .NET | $5.61 | 3.20 / 2.40 | 20 min | 66 | 70 / 4,010 | 319 | 234k |
| P6 payments, saga | Java | $10.99 | 3.53 / 7.46 | 66 min | 180 | 181 / 9,949 | 467 | 364k |
| | .NET | $14.84 | 8.52 / 6.31 | 34 min | 42 + 226 | 201 / 13,972 | 521 | 237k |
| **Total** | Java | **$22.21** | 8.78 / 13.42 | 2 h 3 min | | | | |
| | .NET | **$29.23** | 17.19 / 12.01 | 1 h 27 min | | | | |

- **Validity:** every run is valid. None needed a fix pass, and every architecture test passes (0 violations).
- **Hygiene:** no file outside the task changed, and there are no skipped tests or stubs.
- **Tags:** I rebuilt each `dotnet-pN` tag from git, and it passes `dotnet test`.
- **Edited tests:** the only existing tests a port changed are the ones the Java code changed in the same project (P3 and P6), plus test fixtures and project files.

## What the numbers say

1. **Porting cost about a third more than building ($29.23 vs $22.21).**
   - The extra cost is in planning: $17.19 vs $8.78. Implementing cost slightly less ($12.01 vs $13.42).
   - Before planning, the planner reads two codebases: the Java code it has to match, and the .NET code it builds on.
2. **Navigation is the biggest cost, and it grows faster than the code.** Navigation cost rose from $1.04 at P2N to $6.85 at P6N. The Java runs went from $0.49 to $4.03.
3. **P6N used subagents and ran in half the time.**
   - The planner and the implementer handed reading to Explore subagents: 226 of the 268 messages are subagent messages.
   - P6N took 34 min against 66 for B6. The main session needed only 42 turns, and its context peaked at 237k against 364k.
   - It was not cheaper: the subagents' reads are priced too.
   - No Java run used subagents, so the turn counts of P6N and B6 are not comparable.
4. **Edits and test runs share shell commands.** The .NET runs often wrote files and ran `dotnet test` in the same command (`sed -i … && dotnet test`), and the bucket classifier counts such a command as editing.
   - For .NET, only editing and verification added together are reliable.
   - Navigation and context carry are reliable in both stacks.

Cost buckets ($, estimated split; the totals are exact and match the CLI):

| Project | Stack | navigation | editing + verification | context carry | other |
|---|---|---|---|---|---|
| P2 | Java / .NET | 0.49 / 1.04 | 1.06 / 0.65 | 0.17 / 0.23 | 0.09 / 0.11 |
| P3 | Java / .NET | 0.37 / 1.79 | 1.41 / 0.96 | 0.19 / 0.43 | 0.19 / 0.17 |
| P4 | Java / .NET | 0.97 / 1.89 | 1.59 / 0.84 | 0.39 / 0.52 | 0.10 / 0.15 |
| P5 | Java / .NET | 1.68 / 2.77 | 1.81 / 1.55 | 0.60 / 1.15 | 0.10 / 0.14 |
| P6 | Java / .NET | 4.03 / 6.85 | 3.57 / 2.71 | 3.21 / 3.37 | 0.19 / 1.91 |

P6N's "other" is mostly the turns that start subagents.

## Behaviour the port could not keep exactly

Each run listed these in its final summary (`impl.jsonl`, last result).

- **Numbers:**
  - `decimal` holds about 28 significant digits, where `BigDecimal` has no limit. An amount past that limit returns 422 `invalid-amount`.
  - Java's UP, HALF_DOWN and UNNECESSARY rounding modes have no .NET equivalent. The modes the vectors use all map exactly, and all 15 vectors pass.
  - The schedule maths uses a small `ExactDecimal` helper to reproduce Java's 34-digit arithmetic. A parity test covers it.
- **Closed type hierarchies:** C# can't check that a switch is exhaustive. Abstract records with private constructors take the place of sealed interfaces, and reflection tests catch a new subtype.
- **Null checks on value types:** `DateOnly`, `decimal` and `Guid` can't be null. The ported null-argument tests check the parameter types instead.
- **Exception types:** NPE, IAE, `IllegalStateException` and `UnsupportedOperationException` become the matching .NET exceptions.
- **HTTP:**
  - The 400 `title` and `detail` texts for binding errors come from ASP.NET model state. `type`, `code` and `status` are the same as in Java.
  - The health content type is `application/json`, not Actuator's own type.
  - NSwag generates `double` for numbers, so the build rewrites the generated code to `decimal`.
- **Persistence:**
  - DbUp replaces Flyway: the journal table is `schemaversions`, and a Postgres advisory lock stands in for Flyway's lock.
  - Transactions use an `AsyncLocal` scope, not Spring's thread-bound one.
  - `DATABASE_URL` is an Npgsql connection string.
- **Kafka:**
  - The retry-then-DLT loop is written by hand, with the same backoff and partitioning. Spring's `kafka_dlt-*` headers are not reproduced.
  - Retriable errors are a list of Confluent error codes.
- **Contracts:** PactNet replaces Spring Cloud Contract, with committed pact files. Message provider states are registered per interaction.
- **Configuration:**
  - Settings injected by tests rank above environment variables. In Java they ranked below.
  - Durations are `TimeSpan` values, not ISO-8601 strings.

## Not counted

Two P6N attempts are archived in `benchmark/dry-runs/baseline/P6N/`, $3.12 in total:
1. **$3.05:** the harness counted the subagents' messages toward the planner's 60-turn cap, which cut the plan off after 2 minutes.
2. **$0.07:** the usage limit stopped it on its first turn.

## Harness changes made for this series

- **Plan file:** plan mode writes it into the workspace (`.bench/plans`). The harness saves it as `plan.md`, saves the final answer as `plan-answer.md`, and deletes the plan file before the implementation phase. Every .NET run handed the implementer the full plan file. The Java runs handed over the final answer.
- **Run records:** each one now holds the model, effort, context window and peak context per phase.
- **Task options:**
  - An include can copy a tagged tree (`subject-pN@benchmark/subject:spec/java`).
  - A task can name its subject folder and its `CLAUDE.md`.
- **Results:**
  - Architecture test failures are also counted from .NET TRX files.
  - `bin`, `obj` and `TestResults` are left out of diffs.
- **Limits:**
  - The turn cap counts only the session's own turns.
  - A run that hits a cap is not graded.
- **Cost buckets:** they treat PowerShell like Bash, shell file writes as editing, and `dotnet build` as verification. I recomputed all runs; the totals didn't change.

## Machine notes

- **.NET:** SDK 10.0.405 with ASP.NET Core 10. There is no ASP.NET Core 8 runtime, which is why the port targets .NET 10, not the stack pack's .NET 8.
- **NuGet:** the user's NuGet config has no package source, so each workspace gets a `nuget.config` that points at nuget.org.
- **Containers:** Testcontainers for .NET 4.x works with Rancher Desktop without pinning a version.
- **Firewall:** Windows asks about `testhost.exe` when tests start Kestrel. Denying it doesn't break the tests, because they only connect from this machine.
