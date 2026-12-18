# Port P5 (loan-persistence-events) to .NET 10

## Context

The workspace holds the .NET port of P2 to P4: in-memory repository, logging publisher, in-memory idempotency store.
P5 in Java replaces those with PostgreSQL, a transactional outbox and a Kafka relay, and adds optimistic locking.
Goal: the same behaviour in .NET, every Java test of P5 ported, all earlier tests green.
Decisions come from ADR-0015 to 0021 and are not reopened.

## What P5 changes compared with the current .NET code

| Area | Change |
|---|---|
| OpenAPI | `409` added to `/v1/delinquency-runs`; rate pattern max 4 decimals (was 6) |
| Domain | `Loan.StoredVersion` (-1 when never stored, otherwise the loaded version, never moves) |
| Application | `ConcurrentModification` exception; new port `IOutboxStore` (11 ports now) |
| Web | `ConcurrentModification` -> 409 `concurrent-modification`; replay goes through the response DTO |
| New projects | `LoanAdapterPersistence`, `LoanAdapterMessaging`, each with tests |
| Bootstrap | Transaction per use case, migrations, `DATABASE_URL`, `KAFKA_BOOTSTRAP_SERVERS`, scheduled relay and janitor |
| Removed from main | `InMemoryLoanRepository`, `LoggingEventPublisher`; `InMemoryIdempotencyStore` moves to the bootstrap tests |

## Steps

### 1. Shared files and packages
- Copy unchanged from `spec/java/`: `contracts/openapi/loan-api.yaml`, `contracts/events/loan/*.json` (7),
  `infra/docker/compose.yaml`, `infra/docker/db/migrations/loan/V00{1,2,3}__*.sql`. Vectors are already identical.
- `Directory.Packages.props`: Npgsql 10.0.4, dbup-postgresql 7.0.1, Confluent.Kafka 2.16.0,
  Microsoft.Extensions.Hosting.Abstractions and .DependencyInjection.Abstractions 10.0.16,
  Testcontainers.PostgreSql and .Kafka 4.17.0, JsonSchema.Net 7.4.0 (MIT; 9.x has a EULA).
- Add the 4 new projects to `LoanServicing.slnx`.

### 2. Domain and application
- `Model/Loan.cs`: private constructor takes `storedVersion`; `Originate` passes -1, `Restore` passes `version`.
- `LoanApplication/Error/ConcurrentModification.cs`: `"Loan <id> was modified concurrently"`, not a `DomainException`.
- `LoanApplication/Port/Out/IOutboxStore.cs`: `RelayBatch(limit, handler)`, `DeletePublishedBefore(cutoff)`, nested
  `BatchHandler` delegate, `IOutcomes`, `OutboxMessage`.

### 3. Web adapter
- `ProblemDetailsAdvice.Map`: add the 409 case.
- `IdempotentExecution.Run<T>`: deserialize the stored body to the response DTO and serialize it again, as Java does.
  **Needed:** `jsonb` reorders members, so returning the stored text would change the JSON of a replay.
  The three controllers pass their DTO type.

### 4. `LoanServicing.LoanAdapterPersistence` (the only project that uses Npgsql)
- `LoanDatabase`: the `JdbcClient` + `TransactionTemplate` counterpart. `Required(work)` joins the open transaction of
  the thread or starts one (read committed); `Query`/`Update` use it, or a connection of their own. Thread-bound like
  Spring, because the ports are synchronous. Pool size 10 (Hikari's default) and no command timeout, as in Java.
- `JdbcLoanRepository`, `LoanRowMapper`, `JdbcIdempotencyStore`, `JdbcOutboxStore`, `OutboxWriter`: same SQL
  (Npgsql accepts `:name`; `IN (:ids)` becomes `= ANY(:ids)`), same class names.
  - The header row is read fully before the installments: Npgsql allows one open reader per connection.
  - Rates lose trailing zeros (`12.0000` -> `12`), because `InterestRate` equality includes the scale.
  - Event times are cut to microseconds, then +1 microsecond per event.
  - Advisory lock on the key, `created_at > now - ttl`, upsert; `response_body` is `{"location","body"}`.
- `SchemaMigrator`: DbUp over a folder; files `V<n>__*.sql`, one transaction per script, variables off, under a
  Postgres advisory lock (Flyway locks too, DbUp does not). A missing folder logs a warning, as Spring's Flyway does.
- `PersistenceAdapterExtensions.AddLoanPersistenceAdapter(options)`.

### 5. `LoanServicing.LoanAdapterMessaging`
- `EventEnvelopeSerializer`: attribute order `id,type,source,subject,time,dataschema,data`; `time` formatted like
  `Instant.toString()` (0, 3, 6 or 9 fraction digits).
- `IEventSender`, `KafkaEventSender`: waits for the ack. Producer: `acks=all`, idempotence on, linger 0, 15 s message
  timeout, **`Murmur2Random` partitioner** (librdkafka's default would put a key on another partition than Java).
  No record headers. A producer with a fatal error is replaced.
- `KafkaTopics` (`loan.events.v1`, 6 partitions) and `KafkaTopicInitializer` (the `KafkaAdmin` counterpart): creates the
  topic, adds missing partitions, only logs when the broker is down.
- `OutboxRelay` (batch 100; a failed send blocks that loan; a retriable or timeout error stops the batch; cancellation
  stands in for `InterruptedException`) and `OutboxJanitor` (7 days). Both catch and log every failure.
- `OutboxRelayService`, `OutboxJanitorService`: hosted services with a fixed delay (0.5 s at once; 1 h after 1 min).
- `AddLoanMessagingAdapter(...)`: registers nothing when messaging is disabled.

### 6. Bootstrap
- `DatabaseUrl`: translates `DATABASE_URL` into `Datasource:ConnectionString|Username|Password`. Percent-decodes, keeps
  `+`, default port 5432, maps `sslmode` and the like, never echoes the URL. Without user info the defaults stay.
- `LoanServiceSettings`: defaults in code, because `appsettings.json` is not found when started from the workspace root.
  Reads the Java property name or its environment form: `loan.messaging.enabled`, `loan.outbox.relay.interval`,
  `loan.outbox.janitor.interval`, `loan.idempotency.ttl`, `spring.flyway.enabled`, `spring.flyway.locations`
  (for example `LOAN_MESSAGING_ENABLED`, `SPRING_FLYWAY_ENABLED`). Durations accept ISO-8601 and `500ms`.
- `TransactionBoundary` over `LoanDatabase.Required`, and `TransactionalUseCases.cs`: six small decorators
  (C# lambdas cannot implement an interface).
- `SchemaMigrationService`: the first hosted service, so migrations finish before the relay and Kestrel start.
- `/health` gains a `db` check (Actuator adds one with JDBC); live and ready stay independent of the database.
- `UseCaseConfiguration`: wire the above, delete the in-memory registrations.

### 7. Tests (same scenario names, snake_case)

| Project | Ported from Java |
|---|---|
| Persistence.Tests (new) | idempotency store 5, loan repository 6, outbox store 6, outbox writer 3; `LoanFixtures`, `PostgresSupport` |
| Messaging.Tests (new) | envelope 4, janitor 2, relay 5 |
| AdapterWeb.Tests | `ConcurrentModificationAdviceTests` 2 |
| Bootstrap.Tests | atomicity 4, concurrent modification over HTTP 2, crash recovery 1, `DATABASE_URL` 6, relay with Kafka 1, relay crash 1; `TestDb`, `KafkaSupport` |

- One static Postgres 16 container per test project and one Kafka 3.8 container for bootstrap. Test classes in those
  projects run one after another, since they share a database (triggers, `TRUNCATE`, row counts).
- Schemas and migrations are linked into the test output, like the vectors are today.
- A shared `LoanServiceFactory` sets `DATABASE_URL`, the migration folder and `loan.messaging.enabled=false`.
- Existing tests that P5 makes wrong:
  - both architecture classes: 11 ports, six projects, the new assemblies in `All`;
  - `RuntimeContractTests`: new implementation types; the in-memory copy test goes with its class;
  - `LoanServiceEndToEndTests`: runs on the factory;
  - `InMemoryIdempotencyStoreTests`: unchanged, its subject now lives beside it.
- .NET-only checks for the places that could drift: replay bytes equal the first response, `StoredVersion`, 5-decimal rate
  is 400, partitioner, retriable Kafka codes, `Instant` format, setting names, `/health` 503 with the database down.

### 8. Finish
Run `graphify update .` so the map matches the code.

## Verification

1. `dotnet build --nologo -v q` (warnings are errors).
2. `dotnet test --nologo -v q`, then once with `--logger trx`: all green, none skipped. Docker must be running.
3. `diff` the copied contracts, schemas, SQL and compose file against `spec/java/`; `git status spec` is clean.
4. Compare Java and .NET test names per module again, to prove no test is missing.
5. Run the service against throwaway Postgres and Kafka containers on free ports (5432 is taken on this machine) with
   only `PORT`, `DATABASE_URL`, `KAFKA_BOOTSTRAP_SERVERS`: originate, activate, pay, replay; check the topic and health.
6. Search the new code for `TODO`, `LEARNER`, `NotImplementedException`.

## Differences to report in the final summary

- The migration journal is DbUp's `schemaversions`, not `flyway_schema_history`, without checksums; the migration test
  asserts that name. A database already migrated by Flyway needs `SPRING_FLYWAY_ENABLED=false`.
- Other Spring variables (`SPRING_DATASOURCE_*`, `SPRING_KAFKA_*`) are not read; the contract's variables are.
- JDBC URL parameters without an Npgsql equivalent are ignored.
- The outbox event mapping is checked by a test over all seven types, not by the compiler.
- Broker outage: a send gives up after 15 s; Java can block up to 60 s first. The outcome is the same.
