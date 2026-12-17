# P5 `loan-persistence-events`: port from Java to .NET 10

## Context

The workspace holds the .NET port of P2–P4, where loans and idempotency keys live in memory and events are only logged. P5 adds PostgreSQL persistence, optimistic locking (409), a transactional outbox and a Kafka relay. The Java code in `spec/java/` is the behaviour to reproduce. The P4 in-memory adapters leave production code, as they did in Java.

Baseline: every existing Java test of the domain, application, web and bootstrap modules already has a .NET counterpart. P5 adds 48 Java test cases (20 persistence, 11 messaging, 2 web, 15 bootstrap).

## 1. Files copied byte for byte (`cp`, they are CRLF)

- `contracts/openapi/loan-api.yaml` (overwrites: adds 409 on `/v1/delinquency-runs`, the rate pattern goes from 6 to 4 decimals; NSwag regenerates at build)
- `contracts/events/loan/*.v1.json` (7 files)
- `infra/docker/db/migrations/loan/V001..V003*.sql`, `infra/docker/compose.yaml`

`curriculum/vectors/` is already identical.

## 2. Packages, solution, projects

`Directory.Packages.props` gets:
- production: `Npgsql` 10.0.4, `dbup-postgresql` 7.0.1, `Confluent.Kafka` 2.16.0, `Microsoft.Extensions.Hosting.Abstractions` and `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.16
- tests: `Testcontainers.PostgreSql` and `Testcontainers.Kafka` 4.17.0, `JsonSchema.Net` 7.4.0 (MIT; 9.x has a maintenance-fee EULA)

PactNet is not needed in P5 (Spring Cloud Contract arrives in P6).

New projects in `LoanServicing.slnx`, same csproj style as the existing ones:
- `loan-service/src/LoanServicing.LoanAdapterPersistence` + `tests/LoanServicing.LoanAdapterPersistence.Tests`
- `loan-service/src/LoanServicing.LoanAdapterMessaging` + `tests/LoanServicing.LoanAdapterMessaging.Tests`

Both adapters reference only LoanApplication. Bootstrap references both.

## 3. Domain and application

- `LoanDomain/Model/Loan.cs`: add `StoredVersion` (-1 from `Originate`, the given version from `Restore`; commands never move it).
- `LoanDomain/Event/*.cs`: add an exhaustive `Match<T>` to `LoanEvent`, like `LoanState.Match`, so a new event does not compile until the outbox maps it.
- New `LoanApplication/Error/ConcurrentModification.cs`: plain `Exception`, message `Loan <id> was modified concurrently`, not a `DomainException`.
- New `LoanApplication/Port/Out/IOutboxStore.cs`: `RelayBatch(int, BatchHandler)`, `DeletePublishedBefore(DateTimeOffset)`, nested `BatchHandler` delegate, `IOutcomes`, `OutboxMessage` record.

## 4. Persistence adapter (the only project that uses Npgsql)

- `LoanDatabase`: the `JdbcClient` + `TransactionTemplate` pair. `Required<T>(Func<T>)` opens a READ COMMITTED transaction or joins the one on this thread (`ThreadLocal`, as Spring binds it; all ports are synchronous). A failure in a joined call marks it rollback-only. SQL outside a transaction uses a short-lived connection. No `TransactionScope`: its default timeout would abort a slow relay batch.
- `NpgsqlLoanRepository`, `LoanRowMapper`, `OutboxWriter`, `NpgsqlOutboxStore`, `NpgsqlIdempotencyStore`: same SQL as Java (`IN (:ids)` becomes `= ANY(@ids)`, nullable parameters get explicit types).
  - Rates lose their padding (`12.0000` reads as `12`).
  - Outbox timestamps are truncated to microseconds, then 1 µs apart.
  - Event types are `loan.<Name>.v1`.
  - The idempotency store takes `pg_advisory_xact_lock(hashtextextended(key, 0))` and stores `{"location","body"}`.
- `DatabaseMigrator`: DbUp over the SQL folder, one transaction per script, variables disabled, run under a session advisory lock so two replicas cannot race. A missing folder logs a warning and continues, like Flyway.
- `PersistenceAdapterExtensions.AddLoanPersistenceAdapter(...)`: registers the data source (max pool 10, 30 s wait, as Hikari) and the four ports.

## 5. Messaging adapter

- `IEventSender`, `KafkaEventSender`: waits at most 15 s for the ack.
  - Producer: `acks=all`, idempotence on, 120 s delivery timeout.
  - **`Partitioner.Murmur2Random`**: librdkafka's default hash would put a loan on another partition than Java does.
- `KafkaTopics`: `loan.events.v1`, 6 partitions. Creation logs and continues when the broker is down, and adds partitions if the topic has fewer, like Spring's `KafkaAdmin`.
- `EventEnvelopeSerializer`: same member order as Java, compact, relaxed escaping; `time` formatted like `Instant.toString()` (0, 3, 6 or 9 fraction digits).
- `OutboxRelay`: batch of 100, holds back a loan after a failure, stops the batch on a broker outage. "Outage" is a timeout or a Kafka error code matching Java's `RetriableException`, searched through inner exceptions.
- `OutboxJanitor`: 7-day retention.
- `OutboxRelayWorker`, `OutboxJanitorWorker` (`BackgroundService`, fixed delay after each run): the relay worker first tries to create the topic, then relays at once; the janitor waits 1 min first. On shutdown the current batch stops and commits what was already sent.
- `AddLoanMessagingAdapter(...)`: registered only when messaging is enabled.

## 6. Web adapter

- `ProblemDetailsAdvice.Map`: `ConcurrentModification` gives 409, type `/problems/concurrent-modification`, code `concurrent-modification`.
- **`IdempotentExecution` must stop replaying the stored text.** `jsonb` reorders members and adds spaces, so a replay would differ from the first response. Make it `Run<TBody>`: read the stored body into the DTO and write it again, as Java does. The three controllers only change their type argument.

## 7. Bootstrap

- `LoanServiceSettings.From(IConfiguration)`: one typed record. Each value is looked up as .NET key, then the Java service's variable, then a default in code (defaults in `appsettings.json` would hide the variables).

| Setting | Variables | Default |
|---|---|---|
| Database | `DATABASE_URL` (always wins), `SPRING_DATASOURCE_URL` / `_USERNAME` / `_PASSWORD` | `localhost:5432/loans`, loan/loan |
| Kafka | `SPRING_KAFKA_BOOTSTRAP_SERVERS`, `KAFKA_BOOTSTRAP_SERVERS` | `localhost:9092` |
| Messaging | `LOAN_MESSAGING_ENABLED` | true |
| Relay / janitor interval | `LOAN_OUTBOX_RELAY_INTERVAL` / `LOAN_OUTBOX_JANITOR_INTERVAL` | `PT0.5S` / `PT1H` |
| Idempotency TTL | `LOAN_IDEMPOTENCY_TTL` | `PT24H` |
| Migrations | `SPRING_FLYWAY_ENABLED`, `SPRING_FLYWAY_LOCATIONS` | true, `infra/docker/db/migrations/loan` |

  A relative migration path is resolved from the working directory, then from the parents of the binary.
- `DatabaseUrl`: port of `DatabaseUrlEnvironmentPostProcessor`, producing an Npgsql connection string with the BCL `DbConnectionStringBuilder` (no Npgsql in bootstrap). Percent-decoding keeps `+`; errors never contain the URL; known query parameters such as `sslmode` are translated.
- `TransactionBoundary` plus small decorators in `UseCaseConfiguration`: each of the six use cases runs in one transaction and joins the idempotency store's.
- `MigrationService` (`IHostedService`, registered first): migrations finish before Kestrel and the relay start, and a failure stops the start.
- `HealthEndpoints`: `/health` also checks the database (503 `DOWN`), as Spring's datasource indicator does. `/health/live` and `/health/ready` stay independent of it.
- Delete `Memory/InMemoryLoanRepository.cs` and `Memory/LoggingEventPublisher.cs`. Move `Memory/InMemoryIdempotencyStore.cs` to the bootstrap tests, as Java did. Keep `NoExchangeRates`. Refresh the "until P5" comments.

## 8. Tests

Same names as Java in snake_case, same assertions. Containers: `postgres:16-alpine` and `apache/kafka:3.8.0` (both already pulled), random host ports. DB tests of one project share a container through one xUnit collection, so they run one after another. Schemas and migrations are linked into the test output, like the vectors are today.

| Java class | Cases | .NET project |
|---|---|---|
| `JdbcLoanRepositoryTest`, `JdbcOutboxStoreTest`, `JdbcIdempotencyStoreTest`, `OutboxWriterTest` | 6, 6, 5, 3 | LoanAdapterPersistence.Tests |
| `OutboxRelayTest`, `EventEnvelopeSerializerTest`, `OutboxJanitorTest` | 5, 4, 2 | LoanAdapterMessaging.Tests |
| `ConcurrentModificationAdviceTest` | 2 | LoanAdapterWeb.Tests |
| `AtomicityTest`, `ConcurrentModificationHttpTest`, `CrashRecoveryTest`, `DatabaseUrlEnvironmentPostProcessorTest`, `OutboxRelayKafkaTest`, `RelayCrashTest` | 4, 2, 1, 6, 1, 1 | LoanBootstrap.Tests |

Helpers ported with them: `LoanFixtures`, `PostgresSupport`, `KafkaSupport`, `TestDb`.

Existing tests that P5 changes:
- `LoanServiceEndToEndTests`: runs on the Postgres container, messaging off.
- `LoanServiceArchitectureTests`: scans six assemblies and 11 ports. `LoanArchitectureTests`: 11 ports.
- `RuntimeContractTests`: expects the Npgsql adapters; `the_repository_stores_copies` goes with its class.

.NET-only tests for port risks: `StoredVersion`; a replay from Postgres is byte-equal to the first response; a 5-decimal rate is 400; `/health` is 503 with the database down while `/health/live` stays 200; `Instant`-style time text; the murmur2 partition of a fixed key; each environment variable of the table; retriable and non-retriable Kafka codes.

## 9. Order of work

1. Copy the contracts, add packages and projects, extend domain and application. Build.
2. Persistence adapter and its tests.
3. Messaging adapter and its tests.
4. Web changes, then bootstrap wiring and its tests.
5. Remove the in-memory adapters, run `graphify update .`, do the full verification.

## 10. Verification

- `dotnet build --nologo -v q`: no warnings (warnings are errors, package audit included).
- `dotnet test --nologo -v q`, then `dotnet test --logger trx`: all green, nothing skipped, all rounding vectors pass. Run the suite twice to catch timing problems.
- Compare the Java `@Test`/`@ArchTest` names with the .NET ones again: none missing.
- `diff -r` the copied folders against `spec/java/`; `git status spec/` is clean.
- Run the real app on a spare port with a throwaway Postgres and Kafka (5432 and 8080 are taken on this machine): originate, activate, pay and replay with curl; read `loan.events.v1`; kill the app between commit and publish and check the event arrives after the restart.

## 11. Known differences from Java (for the final summary)

- **Migration history:** DbUp records scripts in `schemaversions`, not `flyway_schema_history`, so that one assertion in `migrations_create_the_specified_tables` names the other table. DbUp does not verify checksums of applied scripts, and it must not run against a database Flyway already migrated (set `SPRING_FLYWAY_ENABLED=false`, as deployed environments do).
- **`DATABASE_URL` tests** assert the Npgsql connection string instead of `spring.datasource.*` properties.
- **Architecture rule:** "only persistence uses `org.springframework.jdbc`" becomes "only persistence uses `Npgsql`" (already so in P4).
- **Start without a broker:** topic creation runs in the background, so the app does not wait for it; Java blocks its start until the attempt times out.
- **Other Spring settings** set through the environment (for example `SPRING_DATASOURCE_HIKARI_*`) have no effect.

Anything else found while implementing is added to this list.
