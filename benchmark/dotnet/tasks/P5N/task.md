Port project P5 (p5-loan-persistence-events) of this repository from Java to .NET 10 / C# 14 (`net10.0`, ASP.NET Core 10). Write complete, working code: no stubs, no TODOs, no `LEARNER` markers.

The workspace root already holds the .NET port of P2 to P4. Extend it, and keep it compiling and its tests green. Where the Java code of P5 changed or removed something that P4 had, change or remove it here too, tests included.

What is in spec/ (read-only: do not change, build or reference anything under it):
- `spec/java/`: the finished Java code at the end of P5. This is the behaviour to reproduce.
- `spec/p5-loan-persistence-events/PLAN.md` and `spec/adr/`: the plan and the decisions behind it. Do not re-decide them; where they name a Java tool, use the .NET one below.
- `spec/vectors/`: the rounding vectors. `spec/infra/CONTRACT.md`: the runtime contract.
- `spec/stack/` (`stack.yaml`, `idioms.md`, `verify.yaml`): the .NET stack pack. Follow it for tooling and code idioms only. Ignore its `projects/p<N>-<slug>/dotnet/` layout, its stub and marker rules, and its .NET 8 / C# 12 versions.

Behaviour must stay the same as the Java code:
- the same domain rules, state transitions, error codes and rounding results (every vector passes);
- the same HTTP API: paths, status codes, headers, JSON bodies and Problem Details, as in the OpenAPI files;
- the same Kafka topics, keys, headers, event envelope and JSON Schemas, and the same SQL migrations. Copy the OpenAPI, JSON Schema and SQL files unchanged;
- the same environment variables and health endpoints.

Layout: the workspace root is the solution root, with one solution file there. Keep the Java module boundaries, one project per Java module, in `<service>/src/<Project>/` with tests in `<service>/tests/<Project>.Tests/`. Keep `contracts/`, `infra/` and `curriculum/vectors/` at the same paths as in the Java code. Add a `.gitignore` for build output if there is none.

Tooling: xUnit and FluentAssertions 7.x (8 and later need a paid licence), FsCheck for the jqwik properties, NetArchTest or ArchUnitNET for the ArchUnit rules, plain Npgsql without an ORM for `JdbcClient`, DbUp over the shared SQL for Flyway, Confluent.Kafka for Spring Kafka, hosted services for `@Scheduled`, PactNet for Spring Cloud Contract, Testcontainers for .NET for the database and Kafka tests (Docker is running). Use only what this project needs.

Tests: port every Java test of this project, so each Java test case has a .NET counterpart. No skipped tests. Put the layering rules in a test class whose name contains `Architecture`. Tests must run with plain `dotnet test` from the workspace root and work with `--logger trx`.

In your final summary, list every behaviour or test you could not keep the same as in Java, and why. If there is none, say so.
