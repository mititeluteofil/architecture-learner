I've written the plan to `.bench/plans/port-project-p4-p4-loan-service-boot-logical-kettle.md`; nothing has been built or run yet. The workspace already has the P2–P3 port (Domain and Application projects plus tests). P4 needs four new projects: a web adapter, a host, and a test project for each.

**Main choices** (the .NET equivalents of the fixed Java/ADR decisions):
- **Contract-first API:** copy `loan-api.yaml` to `contracts/openapi/` at the root. NSwag.MSBuild generates the server code from it at build time into `obj/`, where it is not committed. NSwag's controller generator in "Partial" style makes a controller per tag that hands off to a generated interface (`ILoansApi`, `IDelinquencyRunsApi`). My classes implement those interfaces, just as the Java controllers implement the generated `LoansApi`. An invalid YAML fails the build, which covers the plan's spec check.
- **Error mapping:** one exception handler maps each domain error to its status and `/problems/<code>` type, with a `code` field:
  - not found → 404
  - illegal transition → 409
  - currency mismatch or invalid amount → 422
  - idempotency conflict → 422
  - `ArgumentException` (bad UUID version, term, rate, currency, amount) → 400 `/problems/validation`

  Every 400 that ASP.NET raises itself also gets the validation type. Body fields match Spring's (`detail`, `instance` = request path).
- **Idempotency:** in-memory store with a 24-hour expiry, read through `TimeProvider`. Each request is hashed with SHA-256 over the operation name plus the JSON-serialised body. Only 2xx responses are stored, and 64 lock stripes serialise requests per key, as in Java.
- **Host:**
  - Reads `PORT`, default 8080.
  - Wires the in-memory repository, a logging event publisher and an exchange-rate adapter that refuses every conversion.
  - Serves `/health`, `/health/live` and `/health/ready`, returning `{"status":"UP"}`.
- **Tests:** every Java test gets a .NET test with the same name and assertions, 27 in all:
  - 7 for loans, 5 for delinquency runs, 10 for error mapping and 2 for idempotency expiry.
  - The web tests run in an in-memory test server with the use cases mocked by NSubstitute.
  - 2 health tests and the end-to-end test run against the real app on a random port.

  Two tests are new:
  - **Architecture test:** `LoanServiceArchitectureTest`, run over all four assemblies.
  - **Error-mapping check:** a check that every domain error maps to a non-500 status, standing in for Java's compile-time check.

  P4 needs no Testcontainers, since it has no database or Kafka.

**Risks I'll check right after the first build:**
- **Generated code:** the details I can only see in the generated file:
  - whether the required `Idempotency-Key` header and its length limits are enforced;
  - whether loan states serialise as `PAID_IN_FULL`;
  - how dates are handled;
  - whether it adds a catch-all property for unknown JSON fields. If it does, I'll leave it out of the idempotency hash, because Java ignores unknown fields.

  Where it falls short, the controller or mapper does the check instead, so the HTTP behaviour stays the same.
- **NSwag runtime:** NSwag 14.8 should run on .NET 10. If it only ships an older runtime build, I'll run it with roll-forward to .NET 10.
- **End-to-end server:** the test relies on .NET 10's real-port test server. If that doesn't work, I'll fall back to the in-memory test server and say so.

**Differences I expect to report:**
- Amounts beyond `decimal`'s 28–29 digits get a 400; Java's BigDecimal accepts them.
- Health responses are `application/json` instead of Spring Actuator's own content type.
- Exhaustive error mapping is checked by a test rather than the compiler.

To verify, I'll run:
- `dotnet build` and `dotnet test` from the root;
- the `verify.yaml` filters (Architecture, Idempoten, Vector, Property);
- a curl pass over all endpoints against `dotnet run` with `PORT` set.

Both existing learnings shape the plan. The P3 one led me to use `TimeProvider` for the idempotency clock and to write C# files with the Write tool rather than bash heredocs. The P2 one led me to end every switch over a closed hierarchy with an `UnreachableException` arm, with a reflection test as the safety net.

📝 Used Bench's P2 and P3 learnings: skipped re-deciding the clock, switch and file-writing approaches.