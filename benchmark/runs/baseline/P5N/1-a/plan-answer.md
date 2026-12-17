The plan for porting P5 is ready. I haven't changed anything yet, so nothing is built or tested. It is saved at `.bench/plans/port-project-p5-p5-loan-persistence-even-witty-harp.md`.

## Context
Today the .NET port of P2–P4 keeps loans in memory behind one global lock and throws events away. P5 adds:
- PostgreSQL storage with plain SQL and migrations;
- version-checked saves, where a lost race returns HTTP 409;
- an outbox table relayed to Kafka in a standard event envelope;
- one JSON Schema per event;
- support for the `DATABASE_URL` setting;
- a compose file for Postgres and Kafka.

The Java code in `spec/java` is the reference, tests included.

## Packages to add
All are on nuget.org; I checked the dependencies:
- Npgsql 10.0.4
- dbup-postgresql 7.0.1 (the stack pack's "DbUp over the shared SQL"; it needs Npgsql 10.0.1 or later)
- Confluent.Kafka 2.16.0
- Testcontainers.PostgreSql and Testcontainers.Kafka 4.17.0
- JsonSchema.Net 9.7.3 (validates the draft 2020-12 schemas)

No ORM and no Dapper, per ADR-0017.

## Steps
1. **Shared input, copied from `spec/java` to the root:**
   - Replace `contracts/openapi/loan-api.yaml`. The Java version adds a 409 response to the payments endpoint; NSwag regenerates on build.
   - Add `contracts/events/loan/*.v1.json` (7 schemas), `infra/docker/db/migrations/loan/V001–V003`, and `infra/docker/compose.yaml`.
2. **Domain:** add `Loan.Reconstitute(...)` with the same checks as Java: missing parts, a negative version, and a schedule in another currency are rejected. Add `LoanReconstituteTest`.
3. **Application:** add `Error/ConcurrentModification`, code `"concurrent-modification"`. It is not a domain error.
4. **Web adapter:** map `ConcurrentModification` to 409 in `ProblemDetailsAdvice`. Port `ConcurrentModificationTest` on the existing `WebTestHost`.
5. **New `src/LoanService.Adapter.Persistence`** (Npgsql and DbUp):
   - `LoanDatabase` stands in for Spring's `JdbcClient` and transactions. It keeps the current transaction in an `AsyncLocal`, and a nested call joins the outer transaction. Commands run at READ COMMITTED; reads run at REPEATABLE READ and read-only. `RequireActive` refuses writes when no transaction is open.
   - `LoanMigrations` runs DbUp over the shared SQL folder, one transaction per script, inside a Postgres advisory lock so parallel starts wait for each other.
   - These classes are ported one to one with the same SQL: `JdbcLoanRepository` (version-checked upsert, rewrites only changed installments), `LoanRowMapper` (rate trailing zeros, the "more than 4 decimals" error), `JdbcIdempotencyStore` (per-key lock, 24 h expiry), `OutboxWriter`, `OutboxEvents`, and `JdbcOutbox` (skip-locked batch plus the per-loan ordering filter).
6. **New `src/LoanService.Adapter.Messaging`:**
   - It references no other layer, as in Java. It contains `IOutbox` (with its `Message` record), `ITransactionOperations`, `EventEnvelopeSerializer`, `OutboxRelay`, `OutboxJanitor`, `KafkaTopics` and a topic initializer.
   - The envelope `time` field copies Java's format exactly.
   - The relay waits up to 30 s for each Kafka ack. On a failed send it counts the attempt; a temporary broker error ends the batch, any other error holds back only that loan's later events.
   - It polls every 0.5 s and the janitor runs every hour, set by `Loan:Outbox:*` settings.
   - The producer uses acks=all, idempotence on, 5 requests in flight, and reads `KAFKA_BOOTSTRAP_SERVERS`.
7. **Bootstrap:**
   - Remove `LockedUseCases` and the reference to the in-memory test adapters.
   - Add `DatabaseUrl`, which turns `postgres://…` into an Npgsql connection string; `DATABASE_URL` wins over `ConnectionStrings:Loan`.
   - Add `TransactionalUseCases` (one transaction per use case) and a bridge from the persistence outbox to the messaging `IOutbox`.
   - Migrations run at start only when `Loan:Migrations:Enabled` is set. Add `appsettings.Local.json` for running against compose.
8. **Tests:**
   - New `Adapter.Persistence.Tests`: repository 17, idempotency 8, outbox 11, schemas 3, plus an extra check that every event type is mapped. They run against a shared postgres:16 container, with parallel runs turned off.
   - New `Adapter.Messaging.Tests`: serializer 3, janitor 2, relay 8, with the Kafka producer mocked.
   - Bootstrap tests: Atomicity 4, ConcurrentModificationHttp 2, DatabaseUrl 9, OutboxRelayKafka 4. Shared Postgres and Kafka containers are injected into every app start through an `IHostingStartup`, the counterpart of Java's spring.factories hook. That is how the existing end-to-end and runtime-contract tests keep working unchanged.
   - The existing architecture tests already forbid database libraries outside Persistence, and now cover the new assemblies.
9. Add the 4 new projects to `LoanServicing.slnx`.

## Verification
- Run `dotnet build` from the root. Warnings are errors here, so if NuGet's vulnerability audit flags a transitive package I'll pin a patched version.
- Run `dotnet test` from the root with Rancher Desktop running; every project must pass, including the P2–P4 tests.
- Run the filtered checks: `--filter FullyQualifiedName~Architecture` and `~Vector`.
- Optionally, start compose and run the app with `ASPNETCORE_ENVIRONMENT=Local` as a manual smoke test.

## Where .NET will differ from Java
These go in the final summary:
- **Current transaction:** held in an `AsyncLocal`, not bound to the thread as in Spring.
- **Migrations:** DbUp instead of Flyway, so its history table is `schemaversions`; an advisory lock reproduces Flyway's locking.
- **SQL list parameter:** `IN (:ids)` becomes `= ANY(@ids)`.
- **`DATABASE_URL`:** becomes an Npgsql connection string, not a JDBC URL.
- **Interval settings:** `Loan:Outbox:*` keys with TimeSpan values, not ISO-8601 durations.
- **Temporary Kafka errors:** decided by Confluent error codes, since .NET has no `RetriableException` family.
- **Topic creation:** done at start-up with Kafka's admin client, not Spring's KafkaAdmin.
- **Test containers:** wired into the app through `IHostingStartup`.
- **HTTP tests:** run on the in-memory TestServer, except the restart and runtime-contract tests, which use a real port.
- **Exception types:** `InvalidOperationException`, `ArgumentNullException` and `ArgumentException` replace Java's IllegalState, NullPointer and IllegalArgument.

## Risks to check first
- **Test settings injection:** if `IHostingStartup` doesn't fire under `WebApplicationFactory`, the fallback is a module initializer that starts the containers up front and sets the environment variables directly.
- **Kafka test image:** if Testcontainers.Kafka won't run the `apache/kafka:3.8.0` image, I'll use its default image.