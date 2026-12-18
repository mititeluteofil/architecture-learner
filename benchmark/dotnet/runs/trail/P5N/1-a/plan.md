# P5 `loan-persistence-events` → .NET 10 port plan

## Context
The workspace holds the .NET port of P2–P4 (in-memory repo, logging publisher, in-memory idempotency store in the Host).
P5 (spec/p5-loan-persistence-events/PLAN.md, ADR-0017..0021, Java in spec/java/) replaces those with PostgreSQL 16
persistence (plain SQL, optimistic locking), shared SQL migrations, a transactional outbox, and a polling relay
to Kafka (`loan.events.v1`, CloudEvents envelope, JSON Schemas). Goal: same behaviour, same tests, all green from
the root `dotnet build` / `dotnet test`.

Stack mapping (spec/stack): JdbcClient → plain **Npgsql** + small hand-written helper (no ORM, ADR-0017);
Flyway → **DbUp** (`dbup-postgresql`) over the same SQL files; KafkaTemplate → **Confluent.Kafka**;
networknt validator → **JsonSchema.Net**; Testcontainers → **Testcontainers.PostgreSql / .Kafka 4.x**;
Spring `TransactionTemplate` → own `TransactionTemplate` with an `AsyncLocal` ambient connection.

## 1. Shared, read-only-derived files (copy verbatim from spec/java)
- `infra/docker/compose.yaml`
- `infra/docker/db/migrations/loan/V001__loans.sql`, `V002__outbox.sql`, `V003__idempotency.sql` (byte-identical)
- `contracts/events/loan/*.v1.json` (7 schemas)

## 2. Packages (`Directory.Packages.props`)
Add: `Npgsql` 10.0.x (dbup-postgresql 7.0.1 requires ≥10.0.1 on net10 — avoids NU1605), `dbup-postgresql` 7.0.1,
`Confluent.Kafka` 2.16.0, `Microsoft.Extensions.Logging.Abstractions` 10.0.x, `Testcontainers.PostgreSql` 4.17.0,
`Testcontainers.Kafka` 4.17.0, `JsonSchema.Net` 9.x. Use builder ctors that take the image (parameterless ones are
obsolete → warnings-as-errors).

## 3. Domain (`LoanServicing.Loans.Domain`)
- `Error/ConcurrentModification.cs`: `sealed class ConcurrentModification(string loanId, long expectedVersion)`,
  code `concurrent-modification`, message `Loan {id} was modified concurrently (expected version {v})`.
- `Model/Loan.cs`: `Version { get; private set; }`; `public static Loan Rehydrate(id, borrower, principal, rate, term,
  schedule, state, version)` (no events); `public void MarkPersisted(long storedVersion)`.

## 4. Web adapter (`LoanServicing.Loans.Adapter.Web`)
- `ProblemDetailsExceptionHandler.Map`: `ConcurrentModification => 409, "concurrent-modification", "Concurrent modification"`.
- `Idempotency/ITransactionWrapper.cs`: `T InTransaction<T>(Func<T> work)` + `TransactionWrapper.None`.
- `IdempotentExecutor`: inject `ITransactionWrapper`; keep the striped lock **outside**, run find/action/save inside
  `InTransaction` (Java order). `AddLoanWebAdapter` does `TryAddSingleton<ITransactionWrapper>(None)`.
- Fix `IIdempotencyStore` doc ("Replaced by a table in P5" stays true; InMemory store stays for web tests).

## 5. New `loan-service/src/LoanServicing.Loans.Adapter.Persistence` (refs Application; Npgsql, DbUp, Logging.Abstractions)
- `PgClient` (JdbcClient analogue): `Execute`, `Query<T>(sql, Func<NpgsqlDataReader,T>)`, `QuerySingleOrDefault`,
  named `@params` (typed: Jsonb, Date, nullable → DBNull). Uses the ambient connection/transaction if any, otherwise
  its own pooled autocommit connection.
- `TransactionTemplate`: `Execute<T>(Func<T>)` / `Execute(Action)`; joins an existing ambient tx (PROPAGATION_REQUIRED),
  else opens connection + tx in an `AsyncLocal`, commits, rolls back on exception, always clears.
- `PostgresLoanRepository : ILoanRepository` — same UPSERT (`ON CONFLICT … WHERE loans.version = @expected`, insert
  version 1), 0 rows → `ConcurrentModification`; diff-based installment delete/insert; `MarkPersisted(version+1)`.
  `FindById` = two queries. Needs `TimeProvider`.
- `LoanRowMapper` (internal): column lists, state name ⇄ `LoanState` (DRAFT/ACTIVE/DELINQUENT/PAID_IN_FULL/CLOSED,
  unknown → `InvalidOperationException`), `state_since`, `days_past_due`, trim `char(3)`, normalise rate scale
  (strip trailing zeros like `Money`), read `DateOnly` via `GetFieldValue<DateOnly>`.
- `IOutboxEventSerializer` + `Serialized(EventType, PayloadJson, HeadersJson)`.
- `OutboxWriter : ILoanEventPublisher` — aggregate_type `Loan`, `Guid.NewGuid()` id, base time = UTC now truncated to µs,
  +i µs per event, `CAST(@payload AS jsonb)`.
- `PostgresOutboxStore` — `RelayBatch(limit, Action<OutboxRow>)` in one tx: `SELECT … FOR UPDATE SKIP LOCKED`, handler,
  `published_at = now()` / on throw `attempts+1`, log warning, stop batch; `DeletePublishedBefore(DateTimeOffset)`.
- `PostgresIdempotencyStore` — `Stored(RequestHash, ResponseStatus, ResponseBodyJson?)`, TTL 24 h, same SQL;
  0 rows on save → `InvalidOperationException` (Java `IllegalStateException`).
- `DatabaseMigrator.Migrate(connectionString, folder)` — DbUp, scripts from the folder ordered by name, throws on failure.
- `PersistenceServiceCollectionExtensions.AddLoanPersistence(connectionString)` — `NpgsqlDataSource`, PgClient,
  TransactionTemplate, repository, writer, stores.

## 6. New `loan-service/src/LoanServicing.Loans.Adapter.Messaging` (refs Application; Confluent.Kafka, Logging.Abstractions)
- `EventEnvelopeSerializer`: `EventType` (`loan.<Name>.v1`), `Data` (switch over all 7 events, same fields; money
  `{amount (plain string), currency}`, rate as plain string, `termMonths`/`daysPastDue` numbers, dates ISO),
  `Headers` (`{"ce_type":…}`), `Envelope(id, type, subject, time, dataJson)` with `JsonObject` in order
  id,type,source(`/loan-service`),subject,time,dataschema,data; `DataSchema(type)` → `contracts/events/loan/X.v1.json`.
  `time` formatted like Java `Instant.toString()` (UTC, fraction omitted / 3 / 6 / 9 digits).
- `KafkaTopics` (`loan.events.v1`, 6 partitions, RF 1, `TopicSpecification LoanEvents()`), `KafkaProducers.Create(bootstrap)`
  (acks=all, idempotence, max in-flight 1).
- `IOutboxSource`, `OutboxMessage` record, `OutboxRelay(source, envelopes, IProducer<string,string>, sendTimeout, logger)`:
  `Poll()` with batch 100, key = aggregate id, headers `ce_id`, `ce_type`, wait for ack with timeout (TimeoutException),
  swallow+log batch failures. `OutboxJanitor(source, TimeProvider)`: `Purge()` deletes published rows older than 7 days.
- `MessagingServiceCollectionExtensions.AddLoanMessaging(bootstrapServers)` — lazy producer singleton, relay (10 s send
  timeout), janitor, serializer.

## 7. Host (`LoanServicing.Loans.Host`) — composition root (refs Persistence + Messaging)
- Delete `Adapter/InMemoryLoanRepository.cs`, `Adapter/LoggingLoanEventPublisher.cs` (P4 stand-ins; Java removed them).
- `Bridge/`: `EnvelopeOutboxEventSerializer` (IOutboxEventSerializer via EventEnvelopeSerializer), `PostgresOutboxSource`
  (IOutboxSource → store), `TableIdempotencyStore` (IIdempotencyStore ⇄ Stored: serialize `ObjectResult.Value` with MVC
  `JsonOptions`; replay as `ObjectResult(JsonElement){StatusCode}`; Location not replayed, as in Java),
  `TransactionTemplateWrapper : ITransactionWrapper`.
- `Transactional/` decorators for IOriginateLoan, IActivateLoan, IApplyPayment, ICloseLoan, IEvaluateDelinquency (GetLoan
  unwrapped), each running the service inside `TransactionTemplate`.
- `DatabaseUrl.Translate(string)` → `{"ConnectionStrings:Loan": "Host=…;Port=…;Database=…;Username=…;Password=…;SSL Mode=…"}`;
  `postgres`/`postgresql` schemes, URL-decoded credentials, `jdbc:postgresql://` accepted, key=value strings passed through,
  other schemes → `ArgumentException`. Program adds it as last config source only when `DATABASE_URL` is set.
- `OutboxScheduler : BackgroundService` (relay every `Loan:Outbox:Relay:IntervalMs`=500, janitor every
  `Loan:Outbox:Janitor:IntervalMs`=3600000, creates the topic first, logs if broker missing) registered only when
  `Loan:Outbox:Relay:Enabled` (default true).
- `Program.cs`: connection string `ConnectionStrings:Loan` (appsettings default `Host=localhost;Port=5432;Database=loan;
  Username=loan;Password=loan`), `KAFKA_BOOTSTRAP_SERVERS` (default `localhost:9092`), run `DatabaseMigrator` at start when
  `Loan:Migrations:Enabled` (default true) from `Loan:Migrations:Location` (default `infra/docker/db/migrations/loan`).

## 8. Tests (every Java test gets a .NET twin)
New `tests/LoanServicing.Loans.Adapter.Persistence.Tests` — one xUnit collection + `PostgresFixture`
(postgres:16-alpine, migrations from the repo root found via `LoanServicing.slnx`, `TRUNCATE` per test), `PersistenceFixtures`, `FixedClock`:
- `PostgresLoanRepositoryTest` (10): migrations create tables*, round-trip, unknown absent, version 0→1→2, only changed
  installments, stale copy → ConcurrentModification, new loan twice → conflict, failed save leaves no outbox row,
  failed outbox insert ⇒ loan not saved (OriginateLoanService in tx), success commits both.
- `PostgresOutboxStoreTest` (5) incl. SKIP LOCKED (second relay on a thread started under `ExecutionContext.SuppressFlow()`
  so it does not join the ambient tx — mirrors Java ThreadLocal), `OutboxWriterTest` (1), `PostgresIdempotencyStoreTest` (4).

New `tests/LoanServicing.Loans.Adapter.Messaging.Tests` — `KafkaFixture` (apache/kafka:3.8.0, topic created with 6 partitions), `InMemoryOutbox`:
- `EventEnvelopeSchemaTest` (4, JsonSchema.Net 2020-12 vs root `contracts/events/loan`), `OutboxJanitorTest` (1),
  `OutboxRelayTest` (4: per-loan order + same partition, record = envelope keyed by loan id, crash-before-mark duplicate,
  failed send to `localhost:1` increments attempts and stops batch).

Web.Tests: `ConcurrentModificationMappingTest` (409, problem+json, type/code).
Host.Tests: `DatabaseUrlTest` (6), `OutboxDurabilityTest` (relay off, row committed, nothing on topic, `Poll()`, record
arrives, row published), `BootstrapArchitectureTest` (only Persistence uses Npgsql + non-vacuous guard on
`PostgresLoanRepository`; Web/Persistence/Messaging don't depend on each other; Application doesn't depend on
adapters/host; Web doesn't use Persistence/Messaging). `LoanServiceFactory` gets a shared static Postgres container
(migrated once), `ConnectionStrings:Loan`, absolute migrations path, `Loan:Outbox:Relay:Enabled=false`; durability
test uses a subclass adding a Kafka container.

Unavoidable edits to existing tests (called out in the summary):
- `ProblemDetailsAdviceTest.CreateInstance` passes `"x"` to every ctor param; give `long` params a value so the
  reflection test can build `ConcurrentModification(string, long)`.
- `LoanServiceEndToEndTest` replay check compares JSON with `JsonNode.DeepEquals` instead of string equality: the body now
  comes back from a `jsonb` column, which reorders keys (Java compares Maps, so order never mattered there).

## 9. Solution
Add the 4 new projects to `LoanServicing.slnx`; `InternalsVisibleTo` persistence tests (LoanRowMapper).

## Known differences to report
- *Migration history table is DbUp's `schemaversions`, not `flyway_schema_history` (the test checks it instead).
- `DATABASE_URL` becomes an Npgsql connection string, not `spring.datasource.*`; only `sslmode` is mapped from the query.
- Ambient transaction is `AsyncLocal` (flows to child tasks/threads unless suppressed) vs Spring's ThreadLocal.
- Confluent producer has no `max.block.ms`; the send timeout bounds the wait instead.

## Verification
1. `dotnet build` (warnings as errors) from the root.
2. `dotnet test` from the root (Docker/Rancher must be up; Testcontainers pulls postgres:16-alpine, apache/kafka:3.8.0).
3. Filters: `--filter FullyQualifiedName~Architecture`, `~Vector`, `~Property`, `~Idempoten`.
4. Manual: `docker compose -f infra/docker/compose.yaml up -d`, `dotnet run --project loan-service/src/LoanServicing.Loans.Host`
   from the root, POST a loan, check `outbox.published_at` set and the record on `loan.events.v1`.
5. Afterwards: `trail note` for the non-obvious choices (AsyncLocal tx + SuppressFlow, jsonb key order, DbUp journal
   name, Npgsql 10 pin), then `trail check`.
