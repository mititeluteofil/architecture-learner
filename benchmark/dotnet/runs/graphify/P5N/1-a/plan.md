# Port P5 `loan-persistence-events` to .NET 10

## Context
The workspace holds the .NET port of P2–P4: domain, application, web adapter and bootstrap, with in-memory adapters. Java P5 (`spec/java`) adds these:
- PostgreSQL persistence (hand-written SQL, Flyway, optimistic locking);
- a transactional outbox with a polling relay to Kafka;
- event JSON Schemas;
- compose for Postgres and Kafka.

It also changes P4 in a few places:
- `Loan.storedVersion`;
- the `ConcurrentModification` → 409 mapping;
- the OpenAPI file;
- the in-memory adapters are removed from production code;
- the architecture rules.

The goal is the same behaviour in .NET, with every Java test ported, and with `dotnet test` green from the root.

## Contract files (copy unchanged from `spec/java`)
- `contracts/openapi/loan-api.yaml`: overwrite it. It differs from the current copy: the rate pattern is now `{1,4}` and `/v1/delinquency-runs` gains a `409`. NSwag regenerates the DTOs at build, so the `ContractPattern` picks up the new pattern.
- `contracts/events/loan/*.v1.json`: 7 schemas.
- `infra/docker/db/migrations/loan/V001__loans.sql`, `V002__outbox.sql`, `V003__idempotency.sql`.
- `infra/docker/compose.yaml`.

## Packages (`Directory.Packages.props`; all are already in the local NuGet cache)
| Package | Version |
|---|---|
| Npgsql | 10.0.4 |
| dbup-postgresql | 7.0.1 |
| Confluent.Kafka | 2.16.0 |
| Testcontainers.PostgreSql | 4.17.0 |
| Testcontainers.Kafka | 4.17.0 |
| JsonSchema.Net | 7.4.0 |

Adapters use `<FrameworkReference Include="Microsoft.AspNetCore.App"/>` for the DI, Hosting, Logging and Configuration abstractions, as the web adapter already does. `TreatWarningsAsErrors` is on, so use the non-obsolete Testcontainers 4.x builder constructors (they take the image).

## Domain (`LoanServicing.LoanDomain`)
- `Model/Loan.cs`:
  - add `public long StoredVersion { get; }` and a 9-arg private constructor;
  - `Originate` sets `StoredVersion` to -1;
  - `Restore(..., version)` sets `Version = StoredVersion = version`;
  - copy the Java doc comments.
- `Event/LoanEvent.cs`: add an abstract `Match<T>` over the 7 events, overridden in each event record. This is the same idiom as `LoanState.Match`, and gives the Java exhaustive `switch` over the sealed events. `OutboxWriter` uses it.

## Application (`LoanServicing.LoanApplication`)
- New `Error/ConcurrentModification.cs`: `sealed class ConcurrentModification : Exception`, message `"Loan {id} was modified concurrently"`. It is not a `DomainException`.
- New `Port/Out/IOutboxStore.cs`:
  - `void RelayBatch(int limit, BatchHandler handler)`;
  - `int DeletePublishedBefore(DateTimeOffset cutoff)`;
  - nested `delegate void BatchHandler(IReadOnlyList<OutboxMessage>, IOutcomes)`;
  - nested `interface IOutcomes { Published(Guid); Failed(Guid); }`;
  - nested `sealed record OutboxMessage(Guid Id, string AggregateType, Guid AggregateId, string EventType, string Payload, DateTimeOffset OccurredAt, int Attempts)`.
- `IIdempotencyStore` doc comment: says "a table in P5". The signature stays the same.

## New project `loan-service/src/LoanServicing.LoanAdapterPersistence` (namespace `LoanServicing.LoanAdapterPersistence`)
It references Application and Npgsql, and `InternalsVisibleTo` its tests. This is the only project that uses Npgsql types.

**Infrastructure:**
- `JdbcClient`: the `JdbcClient` analogue over `NpgsqlDataSource`. It has `Query<T>(sql, Action<NpgsqlParameterCollection>, Func<NpgsqlDataReader,T>)`, `Single<T>`, `Update(...)`, with `@name` parameters. It uses the ambient connection when a transaction is open, otherwise its own autocommit connection.
- `TransactionTemplate`:
  - `Execute<T>(Func<T>)` and `Execute(Action)`;
  - it joins an open ambient transaction (PROPAGATION_REQUIRED), otherwise it opens a connection, `BeginTransaction()` (READ COMMITTED), stores it in a static `AsyncLocal`, and commits, or rolls back and rethrows;
  - `TransactionScope` is not used: several pooled connections in one scope would escalate to a distributed transaction.

**Port implementations (port the Java classes 1:1, same SQL):**
- `JdbcLoanRepository`:
  - `FindById` reads the header row fully, then the installments, because Npgsql has no MARS;
  - `Save` inserts when `StoredVersion < 0`; otherwise it runs a version-checked `UPDATE … version = version + 1`, and 0 rows throws `ConcurrentModification`;
  - it then runs the `WriteInstallments` diff: decimals compared by value, delete-and-insert changed rows only.
- `LoanRowMapper`:
  - `StateName`, `StateSince` and `DaysPastDue` via `LoanState.Match`;
  - `State(name, since, days)`, where an unknown name throws `InvalidOperationException`;
  - `Rate(decimal)` strips trailing zeros (`12.0000` → `12`);
  - `Currency.GetInstance(code.Trim())`.
- `OutboxWriter : ILoanEventPublisher`:
  - `AggregateType = "loan"`, `EventType(e) = "loan." + e.GetType().Name + ".v1"`;
  - `occurred_at` is the clock truncated to microseconds, plus `i` µs per event;
  - the `data` JSON (via `Utf8JsonWriter`, `loanId` first) has amounts and rates as invariant plain strings and dates as `yyyy-MM-dd`;
  - it inserts `'{}'::jsonb` headers.
- `JdbcOutboxStore : IOutboxStore`:
  - `RelayBatch` runs in a `TransactionTemplate`, with `FOR UPDATE SKIP LOCKED LIMIT @limit`;
  - the "blocked" query uses `= ANY(@ids)` / `<> ALL(@ids)` with a `Guid[]` in place of Java's `IN (:ids)`;
  - outcomes run `UPDATE` statements on the ambient connection;
  - `DeletePublishedBefore`.
- `JdbcIdempotencyStore : IIdempotencyStore`:
  - in one transaction: `pg_advisory_xact_lock(hashtextextended(@key,0))`, find (`created_at > now - ttl`), else run the action and upsert;
  - `response_body` holds `{"location":…,"body":…}`, so a replayed body is re-serialized from the `jsonb`, as in Java;
  - JSON uses `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`, to match Jackson.
- `PersistenceAdapterExtensions.AddLoanPersistenceAdapter(this IServiceCollection, Func<IServiceProvider,string> connectionString, Func<IServiceProvider,TimeSpan> idempotencyTtl)`: registers `NpgsqlDataSource`, `JdbcClient` and `TransactionTemplate` as singletons, plus the 4 ports.
- `ITransactionRunner` (public, Npgsql-free) is implemented by `TransactionTemplate`, so the bootstrap never sees Npgsql types.

## New project `loan-service/src/LoanServicing.LoanAdapterMessaging` (namespace `LoanServicing.LoanAdapterMessaging`)
It references Application and Confluent.Kafka, and not the persistence adapter.

**Core classes:**
- `KafkaTopics`:
  - `LoanEvents = "loan.events.v1"`, `Partitions = 6`;
  - `internal static TopicSpecification LoanEventsTopic()` with replication factor -1, i.e. the broker default, like `TopicBuilder` with no replicas.
- `EventEnvelopeSerializer`:
  - `Source = "/loan-service"`, `SchemaBase = "https://schemas.loan-servicing.example/events/loan/"`;
  - `Serialize(OutboxMessage)` writes `id, type, source, subject, time, dataschema, data`, with `data` taken from the payload `JsonNode` and its key order kept;
  - `time` uses an `InstantText.Format` that reproduces Java `Instant.toString()` (fraction in groups of 3 digits, `Z`);
  - `internal static SchemaFile(type)`.
- `IEventSender.Send(topic, key, value)` (Java's `EventSender`). `KafkaEventSender` runs `ProduceAsync(...).WaitAsync(15 s)` synchronously.
- `OutboxRelay`:
  - `BatchSize = 100`;
  - `Relay()` catches and logs store failures;
  - `internal SendBatch` keeps the blocked-loans set and treats `OperationCanceledException` as an interrupt (return);
  - `BrokerUnavailable` walks `InnerException`s for `TimeoutException`, or a `KafkaException` whose `ErrorCode` is in a retriable set: `Local_MsgTimedOut`, `Local_TimedOut`, `Local_Transport`, `Local_AllBrokersDown`, `RequestTimedOut`, `NetworkException`, `BrokerNotAvailable`, `LeaderNotAvailable`, `NotLeaderForPartition`, `NotEnoughReplicas`, `NotEnoughReplicasAfterAppend`, `UnknownTopicOrPart`, `KafkaStorageError`.
- `OutboxJanitor`: `Retention = 7 days`; `Clean()` logs and swallows failures.

**Hosted services and wiring:**
- `OutboxRelayService` (a `BackgroundService` standing in for `@Scheduled` fixed delay):
  - it returns at once when messaging is disabled;
  - otherwise it first creates the topic with an `IAdminClient`: `TopicAlreadyExists` is ignored, other errors are logged. This must happen before the first send, or the broker auto-creates the topic with 1 partition;
  - then it loops `Relay()` + `Task.Delay(interval)`, with the first run immediately.
- `OutboxJanitorService`: initial delay 1 min, then the janitor interval.
- `MessagingAdapterExtensions.AddLoanMessagingAdapter(services, Func<IServiceProvider, MessagingSettings>)`, where `MessagingSettings(bool Enabled, string BootstrapServers, TimeSpan RelayInterval, TimeSpan JanitorInterval)`. It registers:
  - a lazy `IProducer<string,string>` with `Acks.All`, `EnableIdempotence=true`, and `Partitioner.Murmur2Random`. Murmur2Random matches the Java client's key→partition mapping; the librdkafka default does not;
  - the serializer, the relay, the janitor and both hosted services.

## Web adapter
`ProblemDetailsAdvice.Map`: add `ConcurrentModification c => Problem.Of(409, "concurrent-modification", "concurrent-modification", c.Message)` before the fallback.

## Bootstrap (`LoanServicing.LoanBootstrap`)
**Remove from production code:**
- delete `Memory/InMemoryLoanRepository.cs` and `Memory/LoggingEventPublisher.cs`;
- move `Memory/InMemoryIdempotencyStore.cs` to the bootstrap tests (Java moved it to `src/test`);
- keep `NoExchangeRates`.

**New or changed classes:**
- `DatabaseUrl` (Java's `DatabaseUrlEnvironmentPostProcessor`):
  - `Translate(string)` → connection string built with `System.Data.Common.DbConnectionStringBuilder` (Host, Port defaulting to 5432, Database, Username, Password, plus query pairs such as `sslmode`);
  - percent-decoding keeps `+`;
  - the same error messages, never echoing the URL;
  - `ConnectionString(IConfiguration)`: `DATABASE_URL` if not blank, else `ConnectionStrings:Loans`. The default in `appsettings.json` is `Host=localhost;Port=5432;Database=loans;Username=loan;Password=loan`, matching `application.yml` and compose.
- `LoanSettings`:
  - reads the Spring-named keys `loan.messaging.enabled` (default true), `loan.outbox.relay.interval` (PT0.5S), `loan.outbox.janitor.interval` (PT1H) and `loan.idempotency.ttl` (PT24H);
  - each key also accepts its env form `LOAN_MESSAGING_ENABLED` etc.;
  - durations are ISO-8601 via `XmlConvert.ToTimeSpan`;
  - `KAFKA_BOOTSTRAP_SERVERS` defaults to `localhost:9092`;
  - everything is read lazily from `IConfiguration` inside DI factories, so `WebApplicationFactory` settings apply.
- `DatabaseMigrations : IHostedLifecycleService`:
  - `StartingAsync` runs DbUp before Kestrel starts, like Flyway at context refresh;
  - DbUp: `PostgresqlDatabase(cs).WithScriptsFromFileSystem(dir).WithTransactionPerScript()`;
  - `dir` is `migrations.location`, defaulting to `<AppContext.BaseDirectory>/migrations/loan`;
  - `migrations.enabled` defaults to true;
  - the csproj links `../../../infra/docker/db/migrations/loan/*.sql` into the output, so the SQL keeps one source of truth.
- `TransactionBoundary`: `T Required<T>(Func<T>)` via `ITransactionRunner`.
- `UseCaseConfiguration`:
  - calls `AddLoanPersistenceAdapter` and `AddLoanMessagingAdapter`;
  - each of the 6 use cases is wrapped in a small private decorator `command => tx.Required(() => service.Execute(command))`;
  - drop the in-memory registrations and the `IdempotencyTtl` constant (it moves to `LoanSettings`).
- csproj: add references to persistence, messaging and dbup-postgresql. The bootstrap code must not touch Npgsql types, so the architecture rule keeps holding.

## Solution and hygiene
- Add the 4 new projects to `LoanServicing.slnx`. `.gitignore` already covers `bin/`, `obj/` and `TestResults/`.
- Run `graphify update .` at the end.

## Tests
xUnit, FluentAssertions 7, snake_case names. DB and Kafka test assemblies get `[assembly: CollectionBehavior(DisableTestParallelization = true)]`, because they share one database and truncate `outbox`.

**New `tests/LoanServicing.LoanAdapterPersistence.Tests`.** Schemas and SQL are linked into the output, as the domain tests do for the vectors.
- `PostgresSupport`: one static lazy `postgres:16-alpine` container, migrated with DbUp from the linked SQL; exposes `Jdbc()` and `Transaction()`.
- `LoanFixtures`.
- `JdbcLoanRepositoryTests` (6):
  - migrations create the tables;
  - all five states round-trip;
  - whole rates come back unpadded;
  - a missing loan is null;
  - a stale save throws `ConcurrentModification`;
  - only changed installments are rewritten (`xmin`).
- `JdbcOutboxStoreTests` (6), `JdbcIdempotencyStoreTests` (5) and `OutboxWriterTests` (3): JSON Schema checks use JsonSchema.Net 2020-12 with format validation on.

**New `tests/LoanServicing.LoanAdapterMessaging.Tests`:**
- `EventEnvelopeSerializerTests` (4);
- `OutboxJanitorTests` (2);
- `OutboxRelayTests` (5): `RecordTooLargeException` becomes `KafkaException(MsgSizeTooLarge)`, and the outage becomes `AggregateException(KafkaException(Local_MsgTimedOut))`.

**Web tests:** new `ConcurrentModificationAdviceTests` (2), using the existing `WebTestSupport`.

**Application tests:** `LoanArchitectureTests.the_port_rules_cover_all_ten_ports` becomes `…_eleven_ports` and adds `IOutboxStore`.

**Bootstrap tests:**
- Support classes:
  - `TestPostgres`: shared container, and its `postgres://` URL fed in as `DATABASE_URL`;
  - `KafkaSupport`: `apache/kafka:3.8.0` container, `CreateTopic`, `PartitionCount`, and a `Consume(predicate, timeout)` consumer;
  - `TestDb`: raw Npgsql;
  - `LoanServiceFactory`: a `WebApplicationFactory` with `DATABASE_URL`, `loan.messaging.enabled=false`, optional overrides and `UseKestrel(0)`.
- New tests:
  - `AtomicityTests` (4), with trigger-forced failures;
  - `ConcurrentModificationHttpTests` (2): the racing `IExchangeRates` is set via `ConfigureTestServices`, and the hook makes a synchronous HTTP call to the Kestrel port;
  - `CrashRecoveryTests` (1): `LoanServiceApplication.Create([...--PORT=0, --loan.messaging.enabled=…])`, then `StartAsync` and `StopAsync`, run twice;
  - `DatabaseUrlTests` (6);
  - `OutboxRelayKafkaTests` (1), which disposes its factory afterwards;
  - `RelayCrashTests` (1).
- Updated tests:
  - `LoanServiceEndToEndTests` now uses `LoanServiceFactory`, so it hits a real database;
  - `LoanServiceArchitectureTests`: add the persistence and messaging assemblies, count 11 ports, "all six projects" sanity, and a "rules can fail" case for persistence→Npgsql;
  - `RuntimeContractTests`: assert `JdbcLoanRepository`, `JdbcIdempotencyStore` and the 24 h default TTL; delete `the_repository_stores_copies`, whose class is removed as in Java;
  - `Memory/InMemoryIdempotencyStoreTests` is unchanged and uses the moved store.

## Expected deviations (to report in the summary)
1. **Migration journal table.** It is DbUp's `schemaversions`, not `flyway_schema_history`. The table-list test asserts `schemaversions`.
2. **Database settings.** `DATABASE_URL` becomes an Npgsql connection string, not `spring.datasource.*` properties. The URL test asserts the connection-string parts.
3. **SQL text.** Named parameters are `@x`, not `:x`, and `IN (:ids)` becomes `ANY`/`ALL` over an array. Results are identical.
4. **Exhaustiveness.** Over sealed events it uses the `Match` idiom, not a compiler-checked `switch`.
5. **Kafka error classification.** It uses librdkafka error codes in place of Java's `RetriableException` hierarchy.

## Verification
1. `dotnet build --nologo -v q`: 0 warnings, and the NSwag regeneration picks up the new pattern.
2. `dotnet test --nologo -v q`, then `dotnet test --nologo --logger trx`. Docker must be running for the Testcontainers tests.
3. Filtered runs from `verify.yaml`: `--filter FullyQualifiedName~Architecture`, `~Vector`, `~Property` and `~Idempoten`.
4. Manual smoke check:
   - `docker compose -f infra/docker/compose.yaml up -d`;
   - `dotnet run --project loan-service/src/LoanServicing.LoanBootstrap`;
   - POST a loan, `GET /health/ready`;
   - `kafka-console-consumer` on `loan.events.v1` shows the envelope.
