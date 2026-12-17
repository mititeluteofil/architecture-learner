# Plan: port P5 `loan-persistence-events` to .NET 10

## Context
The workspace root holds the .NET 10 port of P2–P4. In that port, bootstrap wires in-memory adapters behind a global lock (`LockedUseCases`) and drops events (`NoOpEventPublisher`). P5 (spec/p5-loan-persistence-events/PLAN.md, ADR-0016…0021; reference = spec/java) adds these pieces, which this plan ports:
- PostgreSQL persistence with hand-written SQL and migrations;
- optimistic locking (`ConcurrentModification` → 409);
- a transactional outbox, relayed to Kafka with a CloudEvents envelope;
- JSON Schemas per event;
- `DATABASE_URL` support;
- compose for Postgres and Kafka.

The behaviour must match Java exactly, including tests, and every existing test must stay green.

## Packages (add to `Directory.Packages.props`; all on nuget.org, checked)
Npgsql 10.0.4 · dbup-postgresql 7.0.1 (needs Npgsql ≥ 10.0.1; this is the stack pack's "DbUp over the shared SQL") · Confluent.Kafka 2.16.0 · Testcontainers.PostgreSql 4.17.0 · Testcontainers.Kafka 4.17.0 · JsonSchema.Net 9.7.3 (draft 2020-12, in place of networknt). No ORM and no Dapper (ADR-0017).

## Shared input copied to the root (verbatim from spec/java)
- `contracts/openapi/loan-api.yaml`: replace it with the Java P5 version. It adds `409 Conflict` on `POST /v1/loans/{id}/payments` and the concurrent-modification description. NSwag regenerates the code on build.
- `contracts/events/loan/*.v1.json` (7 schemas).
- `infra/docker/db/migrations/loan/V001__loans.sql`, `V002__outbox.sql`, `V003__idempotency.sql`.
- `infra/docker/compose.yaml` (postgres:16 and apache/kafka:3.8.0).

## Domain (`src/LoanService.Domain/Model/Loan.cs`)
- Add `Loan.Reconstitute(id, borrower, principal, rate, term, schedule, state, long version)` and a private constructor that takes the state and version. `Version` stays get-only.
- It throws `ArgumentNullException` for nulls, `ArgumentOutOfRangeException` for a negative version, and `ArgumentException` when `schedule.Currency != principal.Currency`. It records no events.
- Test: `tests/LoanService.Domain.Tests/Model/LoanReconstituteTest.cs` (5 cases, as in Java).

## Application
- `src/LoanService.Application/Error/ConcurrentModification.cs`: `sealed class : Exception`, not a DomainException.
  - `const string ErrorCode = "concurrent-modification"`, plus `Code` and `Guid LoanId`.
  - Message: `"Loan {id} was modified concurrently; retry the request"`.
- The ports stay unchanged.

## Web adapter
- `ProblemDetailsAdvice.cs`: add the arm `ConcurrentModification e => Problem(409, ErrorCode, ErrorCode, "Concurrent modification", e.Message, path)`.
- Test: `tests/LoanService.Adapter.Web.Tests/ConcurrentModificationTest.cs`, using the existing `WebTestHost` and NSubstitute:
  - activation throws → 409, problem+json, type `/problems/concurrent-modification`, code, status, title;
  - the same Idempotency-Key gives 409 twice.

## New project `src/LoanService.Adapter.Persistence` (namespace `…Adapter.Persistence`)
References Application and Npgsql/dbup-postgresql. `InternalsVisibleTo` the persistence tests.

**`LoanDatabase`** stands in for JdbcClient, the TransactionTemplate and `Transactions`.
- It owns an `NpgsqlDataSource` (pool max 10) and is `IDisposable`.
- Ambient transaction: an `AsyncLocal<Scope?>` holding the connection, the transaction, the owning data source and a rollback-only flag. This replaces Spring's thread-bound `TransactionSynchronizationManager`.
- `T InTransaction<T>(Func<T>)` / `void InTransaction(Action)`:
  - with no scope, it opens a connection, begins READ COMMITTED, sets the scope, then commits, or rolls back and rethrows;
  - with a scope, it joins it (PROPAGATION_REQUIRED). An exception marks the scope rollback-only, and the outer commit then refuses.
- `T InReadOnlyTransaction<T>(Func<T>)`: REPEATABLE READ plus `SET TRANSACTION READ ONLY`. It joins if a scope exists.
- `internal void RequireActive(string what)` throws `InvalidOperationException("… needs the surrounding use case's transaction, but none is active")`.
- SQL helpers (`Update`, `Query<T>(sql, Func<NpgsqlDataReader,T>, params)`, `Single<T>`) use the ambient connection, or else a fresh autocommit connection. They are public so that tests can run SQL like `db.jdbc`.

**`LoanMigrations.Apply(connectionString, folder)`** (DbUp):
- `WithScriptsFromFileSystem`, `WithTransactionPerScript`, `WithVariablesDisabled`;
- the run is wrapped in a session `pg_advisory_lock`, so parallel starts serialize, as Flyway's lock does;
- it throws on failure.

**Port the Java classes 1:1, with the same SQL** (named `:x` becomes `@x`):
- `JdbcLoanRepository`: UPSERT … `WHERE loans.version = @version`, `rows != 1 → ConcurrentModification`, changed-installments-only delete+insert.
- `LoanRowMapper`:
  - state names DRAFT/ACTIVE/DELINQUENT/PAID_IN_FULL/CLOSED and `char(3)` trim;
  - `RateFromColumn` strips trailing zeros (decimal normalisation);
  - `RateForColumn` throws `ArgumentException("Interest rate has more than 4 decimals: …")`;
  - unknown state → `InvalidOperationException`.
- `JdbcIdempotencyStore(LoanDatabase, TimeProvider)` implements `IIdempotencyStore`:
  - `pg_advisory_xact_lock(hashtextextended(@key,0))`;
  - 24 h retention, delete of the expired key, insert `CAST(@body AS jsonb)` (null allowed).
- `OutboxWriter : ILoanEventPublisher`: RequireActive, one insert per event, `clock_timestamp()`, headers `{}`.
- `OutboxEvents.Map(LoanEvent)` uses `System.Text.Json.Nodes`:
  - types `loan.<Name>.v1`;
  - amounts as `Amount.ToString(InvariantCulture)`, rate stripped, dates `yyyy-MM-dd`;
  - a `default` arm throws `UnreachableException`.
- `JdbcOutbox`: `Row` record, `LockBatch` (`FOR UPDATE SKIP LOCKED` plus the per-aggregate "older unpublished row not locked" filter), `MarkPublished`, `RecordFailure`, `DeletePublishedBefore`.
  - `IN (:aggregateIds)` becomes `= ANY(@aggregateIds)` with a `Guid[]` parameter.

## New project `src/LoanService.Adapter.Messaging` (no reference to Domain, Application or Persistence, as in Java)
FrameworkReference `Microsoft.AspNetCore.App` (for Hosting, Logging and DI, like Adapter.Web) plus Confluent.Kafka. `InternalsVisibleTo` the messaging tests.

**Outbox abstractions:**
- `IOutbox` with a nested `sealed record Message(Guid Id, string AggregateType, Guid AggregateId, string EventType, string Payload, DateTimeOffset OccurredAt)` and the 4 methods.
- `ITransactionOperations { T Execute<T>(Func<T>) }` plus `WithoutTransaction`. This is the counterpart of Spring's `TransactionOperations`.

**`EventEnvelopeSerializer`:**
- Fields `id`, `type`, `source=/loan-service`, `subject`, `time`, `dataschema`, `data`.
- `time` reproduces `ISO_INSTANT`: UTC, with a fraction of 0, 3, 6 or 9 digits.
- `dataschema` = `https://architecturelearner.dev/contracts/events/loan/PaymentApplied.v1.json`.
- A payload that is not JSON → `InvalidOperationException`.

**`OutboxRelay(IOutbox, IProducer<string,string>, EventEnvelopeSerializer, ITransactionOperations, ILogger)`:**
- BatchSize 100, send timeout 30 s.
- `ProduceAsync(...).WaitAsync(30s)` is awaited synchronously.
- On a failure it calls `RecordFailure`. If the failure is retriable, the batch ends; otherwise that aggregate is held back.
- `MarkPublished` sits outside the try.
- Retriable means `TimeoutException`, `KafkaRetriableException`, or a `KafkaException`/`ProduceException` whose `Error.Code` is a transient code:
  - `Local_Transport`, `Local_AllBrokersDown`, `Local_MsgTimedOut`, `Local_TimedOut`;
  - `NetworkException`, `RequestTimedOut`, `LeaderNotAvailable`, `NotLeaderForPartition`, `NotEnoughReplicas(AfterAppend)`, `BrokerNotAvailable`, `UnknownTopicOrPart`.
- `OperationCanceledException` breaks the batch (the counterpart of the interrupt).
- `internal ScheduledPoll()` logs a WARN and swallows the exception.

**Other messaging classes:**
- `OutboxJanitor(IOutbox, TimeProvider, ILogger)`: `Retention` = 7 days, `Clean()`, `internal ScheduledClean()`.
- `KafkaTopics`: `LoanEvents = "loan.events.v1"`, `Partitions = 6`.
- `KafkaTopicsInitializer` (IHostedService): AdminClient `CreateTopics` (6 partitions, broker-default replication). It ignores TopicAlreadyExists and logs other failures, as KafkaAdmin does.

**Schedulers and registration:**
- `OutboxSchedulers`: two `BackgroundService`s with fixed-delay loops.
  - Options `Loan:Outbox:Relay:{InitialDelay,Interval}` (default 0.5 s / 0.5 s).
  - Options `Loan:Outbox:Janitor:{InitialDelay,Interval}` (default 1 h / 1 h).
- `MessagingServiceCollectionExtensions.AddLoanMessaging(IConfiguration)` registers:
  - the producer (`KAFKA_BOOTSTRAP_SERVERS`, default `localhost:9092`, `Acks.All`, `EnableIdempotence`, `MaxInFlight=5`);
  - the serializer, relay, janitor, topic initializer and schedulers.
- Bootstrap supplies `IOutbox` and `ITransactionOperations`.

## Bootstrap
- **csproj:** reference both new adapters. Remove the reference to `Application.Testing`, and delete `LockedUseCases.cs`.
- **`DatabaseUrl.cs`** (the counterpart of `DatabaseUrlEnvironmentPostProcessor`):
  - `Translate(url)` returns ordered Npgsql settings: `Host`, `Port` (default 5432), `Database`, query params passed through, `Username`, and `Password` when present;
  - it percent-decodes the credentials, and a `+` stays a plus;
  - it rejects other schemes, a missing host and a non-URL with `ArgumentException`;
  - `ConnectionString(IConfiguration)`: `DATABASE_URL` wins, else `ConnectionStrings:Loan`, else `InvalidOperationException`;
  - it quotes values by hand, because `System.Data.Common` is barred outside persistence by the architecture rule.
- **`LoanServiceConfiguration.AddLoanService(IServiceCollection, IConfiguration)`** registers:
  - `TimeProvider` (UTC), `LoanDatabase`;
  - `JdbcLoanRepository`, with `ILoanRepository` resolving to it;
  - `OutboxWriter` as `ILoanEventPublisher`, `JdbcIdempotencyStore` as `IIdempotencyStore`, `JdbcOutbox`;
  - `NoExchangeRates`, `DelinquencyPolicy.Standard()`;
  - `JdbcOutboxBridge : IOutbox` (maps Row to Message);
  - `LoanDatabaseTransactions : ITransactionOperations`.
- **`TransactionalUseCases`** replaces `LockedUseCases` and implements the 6 ports. Commands run in `InTransaction`, and `GetLoan` runs in `InReadOnlyTransaction`.
- **`LoanServiceApplication.Build`:**
  - adds messaging;
  - after `builder.Build()`, runs `LoanMigrations.Apply` when `Loan:Migrations:Enabled` is set (location `Loan:Migrations:Location`).
- **Settings files:**
  - `appsettings.json` gets `Loan:Migrations:Enabled=false` (ADR-0018);
  - new `appsettings.Local.json` holds the localhost connection string, migrations on with `infra/docker/db/migrations/loan`, and `KAFKA_BOOTSTRAP_SERVERS=localhost:29092`. An environment variable still wins.

## Tests

**New `tests/LoanService.Adapter.Persistence.Tests`:**
- `[assembly: CollectionBehavior(DisableTestParallelization = true)]`.
- Migrations and schemas are copied to the output, as Domain.Tests does for the vectors.
- `PostgresFixture`:
  - a static lazy postgres:16 Testcontainer that is migrated with `LoanMigrations` and has one shared `LoanDatabase`;
  - `Clean()` runs `TRUNCATE`, and the test class constructor calls it (the counterpart of `@BeforeEach`);
  - helpers `InTx` and `Count`.
- `Loans.cs` builds the test loans.
- Ported tests: `JdbcLoanRepositoryTest` (17), `JdbcIdempotencyStoreTest` (8, local movable clock at 2026-03-01T10:00Z), `OutboxTest` (11), `EventSchemasTest` (3).
- For concurrency the tests use `Task.Factory.StartNew(LongRunning)` with `Barrier`/`ManualResetEventSlim`.
- Extra `OutboxEventsCompletenessTest`: every concrete `LoanEvent` maps. It stands in for Java's exhaustive switch, as `ProblemDetailsMappingCompletenessTest` already does for the domain exceptions.

**New `tests/LoanService.Adapter.Messaging.Tests`:**
- `FakeOutbox`, `EventEnvelopeSerializerTest` (3), `OutboxJanitorTest` (2), `OutboxRelayTest` (8).
- `IProducer` is mocked with NSubstitute. The Java exceptions map to Confluent ones:
  - RecordTooLarge → `ProduceException(ErrorCode.MsgSizeTooLarge)`;
  - NetworkException → `ErrorCode.NetworkException`;
  - `TimeoutException` stays `TimeoutException`.

**`tests/LoanService.Bootstrap.Tests` (add Testcontainers.PostgreSql/Kafka):**
- `[assembly: CollectionBehavior(DisableTestParallelization = true)]` (AtomicityTest alters tables).
- `TestInfrastructure`: lazy postgres:16 (loan_servicing/loan_user/loan_pass) and `apache/kafka:3.8.0`. If Testcontainers.Kafka refuses that image, use its default image.
- `TestInfrastructureStartup : IHostingStartup` replaces the Java test `EnvironmentPostProcessor` from spring.factories:
  - a `[ModuleInitializer]` sets `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=LoanService.Bootstrap.Tests`;
  - the startup inserts a memory source just before the command-line source, so command-line arguments still win;
  - that source sets `DATABASE_URL`, `KAFKA_BOOTSTRAP_SERVERS`, migrations on (output folder), relay/janitor at 1 h;
  - every app start (`WebApplicationFactory<Program>` and `LoanServiceApplication.Build`) then gets real infrastructure, so the existing `LoanServiceEndToEndTest` and `RuntimeContractTest` run unchanged;
  - CA2255 is suppressed locally.
- New test classes:
  - `ApiClient`;
  - `AtomicityTest` (4);
  - `ConcurrentModificationHttpTest` (2): `WithWebHostBuilder(ConfigureTestServices)` registers a racing `ILoanRepository` decorator around `JdbcLoanRepository` with a static `Barrier`;
  - `DatabaseUrlTest` (9);
  - `OutboxRelayKafkaTest` (4): it drives `OutboxRelay.Poll()` from DI, uses a Confluent consumer, and for the restart case runs `LoanServiceApplication.Build(["--PORT=0", "--Loan:Outbox:Relay:InitialDelay=00:00:00", "--Loan:Outbox:Relay:Interval=00:00:00.2"])`.
- The existing `BootstrapArchitectureTest` (the 5 ADR-0012 rules, including "only Persistence uses System.Data/Npgsql") now covers the new assemblies automatically.

**Solution:** add the 4 new projects to `LoanServicing.slnx`.

## Verification
1. `dotnet build` from the root. The build must not produce warnings, because warnings are errors. If NuGet audit flags a transitive package, pin a patched version.
2. Check that Docker / Rancher is up, then run `dotnet test` from the root. All projects must be green, including the existing P2–P4 tests.
3. Run the filtered checks: `dotnet test --filter FullyQualifiedName~Architecture` and `~Vector`.
4. Optionally: `docker compose -f infra/docker/compose.yaml up -d`, then run the app with `ASPNETCORE_ENVIRONMENT=Local`, then originate a loan and watch `loan.events.v1`.

## Differences from Java to report in the final summary
1. The ambient transaction is `AsyncLocal` instead of Spring's thread-bound transaction.
2. DbUp replaces Flyway. The journal table is `schemaversions`, and an advisory lock emulates Flyway's lock.
3. `IN (:ids)` becomes `= ANY(@ids)`.
4. `DATABASE_URL` becomes an Npgsql connection string instead of a JDBC URL.
5. Interval settings use `Loan:Outbox:*` keys with TimeSpan values instead of ISO-8601 durations.
6. Kafka "retriable" comes from Confluent error codes, because there is no `RetriableException` hierarchy.
7. The topic is created by an AdminClient hosted service instead of KafkaAdmin/NewTopic.
8. Test infrastructure is injected through `IHostingStartup` instead of spring.factories.
9. HTTP tests use TestServer, not a random port (as in the existing port), except the restart and runtime-contract tests, which use real Kestrel.
10. Exception mapping: IllegalStateException becomes InvalidOperationException, NullPointerException becomes ArgumentNullException, IllegalArgumentException becomes ArgumentException.
