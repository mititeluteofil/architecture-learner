Port project P5 (p5-loan-persistence-events) of this repository from Java to .NET 10 / C# 14 (target framework net10.0, ASP.NET Core 10).

The behaviour to keep is the Java implementation in spec/java/ (read-only): the full Java code at the end of P5, including its tests. The spec it was built from is spec/p5-loan-persistence-events/PLAN.md, with the decisions in spec/adr/. Do not re-decide them. The plans name Java tools; use the .NET equivalents from the stack pack in spec/stack/ (stack.yaml, idioms.md, verify.yaml) for tooling only. Its version numbers are superseded by .NET 10 here, and its projects/p<N>-<slug>/dotnet/ layout and LEARNER markers do not apply: write complete, working code.

The workspace root already holds the .NET port of P2 to P4. Build on it and keep it compiling and its tests green.

Keep the behaviour the same as the Java code: the same domain rules and error cases, the same rounding results (curriculum/vectors), the same HTTP API (paths, payloads, status codes, OpenAPI), the same Kafka event schemas and topics, and the same DB migrations. Port the Java tests as well: every Java test should have a .NET test that checks the same behaviour. Enforce the hexagonal layering with an architecture test whose class name contains "Architecture" (NetArchTest or ArchUnitNET). The runtime contract every service honours is spec/infra/CONTRACT.md.

Layout: one solution file at the workspace root, so that `dotnet build` and `dotnet test` work from there. Do not create a nested benchmark/subject-dotnet/. spec/ and curriculum/ are read-only input and are not part of the build. Keep nuget.config at the root: it is the only package source for this build.

Environment: Docker is Rancher Desktop (moby engine). Use Testcontainers for .NET (4.x) for tests that need Postgres or Kafka, as the Java tests use Testcontainers.

If some Java behaviour cannot be kept in .NET, keep the closest equivalent and say what differs and why in your final summary.
