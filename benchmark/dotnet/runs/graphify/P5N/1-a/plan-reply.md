The plan is ready; nothing has been edited or run yet. P5 adds two new projects (persistence and messaging) plus their test projects, and it changes a few P4 things. The full plan is in `.bench/plans/port-project-p5-p5-loan-persistence-even-synchronous-island.md`.

## Context
- **What P5 adds:** PostgreSQL storage with optimistic locking, an outbox table written in the same transaction as the loan, a relay that polls the outbox and sends to Kafka, and the event JSON Schemas.
- **What P5 changes from P4:**
  - `Loan` gets a `StoredVersion` property.
  - A new `ConcurrentModification` error maps to HTTP 409.
  - The OpenAPI file changed: the interest rate now allows at most 4 decimals, and `/v1/delinquency-runs` can return 409.
  - The in-memory repository and logging publisher are removed from production code; the in-memory idempotency store becomes a test double.
  - The architecture rules now count 11 ports instead of 10.

## Steps
1. **Copy the contract files unchanged** from `spec/java`:
   - `contracts/openapi/loan-api.yaml` (overwrite it; the build regenerates the request validation from it)
   - `contracts/events/loan/*.v1.json`
   - `infra/docker/db/migrations/loan/V00{1,2,3}__*.sql`
   - `infra/docker/compose.yaml`
2. **Packages** (all already in the local NuGet cache): Npgsql 10.0.4, dbup-postgresql 7.0.1, Confluent.Kafka 2.16.0, Testcontainers.PostgreSql and Testcontainers.Kafka 4.17.0, JsonSchema.Net 7.4.0.
3. **Domain:**
   - `Loan.StoredVersion`: -1 for a new loan; `Restore` sets it equal to `Version`.
   - `LoanEvent.Match<T>` over the 7 events, the same way `LoanState.Match` is already done, so the outbox code handles every event type.
4. **Application:**
   - `Error/ConcurrentModification`.
   - `Port/Out/IOutboxStore`, with a nested handler delegate, an `IOutcomes` interface and an `OutboxMessage` record.
5. **`LoanServicing.LoanAdapterPersistence`** (the only project that uses Npgsql):
   - **`JdbcClient` and `TransactionTemplate`:**
     - `JdbcClient` is a small wrapper over Npgsql that stands in for Spring's `JdbcClient`.
     - `TransactionTemplate` keeps the open transaction in an `AsyncLocal`. An inner call joins it, as Spring's default does.
     - I avoid `TransactionScope`: with several connections in one scope it escalates to a distributed transaction.
   - **Classes ported one to one, with the same SQL:** `JdbcLoanRepository`, `LoanRowMapper`, `OutboxWriter`, `JdbcOutboxStore` (`FOR UPDATE SKIP LOCKED` plus the rule that a loan's later event can't overtake an earlier one) and `JdbcIdempotencyStore` (advisory lock and upsert).
   - **Registration:** `AddLoanPersistenceAdapter(...)`.
6. **`LoanServicing.LoanAdapterMessaging`:**
   - **Ported classes:**
     - `KafkaTopics`: `loan.events.v1`, 6 partitions.
     - `EventEnvelopeSerializer`: its `time` field must match Java's `Instant.toString()` format.
     - `IEventSender` and `KafkaEventSender`: waits for the broker ack, 15-second timeout.
     - `OutboxRelay`: classifies which Kafka error codes mean the broker is down.
     - `OutboxJanitor`.
   - **Background services in place of `@Scheduled`:**
     - The relay creates the topic before its first send. Otherwise the broker auto-creates it with 1 partition.
     - The janitor waits 1 minute, then runs every hour.
   - **Producer settings:** `Acks.All`, idempotence on, and `Partitioner.Murmur2Random` so the same loan ID lands on the same partition as with the Java client.
7. **Web adapter:** `ProblemDetailsAdvice` maps `ConcurrentModification` to 409 with `/problems/concurrent-modification`.
8. **Bootstrap:**
   - **Remove from production:** `InMemoryLoanRepository` and `LoggingEventPublisher`.
   - **Move:** `InMemoryIdempotencyStore` goes to the bootstrap test project.
   - **`DatabaseUrl`:** translates `DATABASE_URL` into a connection string and never puts the password in an error message.
   - **`LoanSettings`:**
     - Reads `loan.messaging.enabled`, `loan.outbox.relay.interval`, `loan.outbox.janitor.interval` and `loan.idempotency.ttl`.
     - Each also works as an environment variable (`LOAN_MESSAGING_ENABLED` and so on).
     - Durations use the ISO format (`PT0.5S`); `KAFKA_BOOTSTRAP_SERVERS` defaults to `localhost:9092`.
     - Values are read lazily so test settings apply.
   - **`DatabaseMigrations`:** runs DbUp before the web server starts. The shared SQL files are linked into the build output.
   - **`TransactionBoundary`:** wraps each of the 6 use cases.
9. **Solution:** add the 4 new projects to `LoanServicing.slnx`, then run `graphify update .`.

## Tests
Every Java test case gets a counterpart. Assemblies that use the database or Kafka run their tests one at a time.

- **Persistence:** `JdbcLoanRepositoryTests` (6), `JdbcOutboxStoreTests` (6), `JdbcIdempotencyStoreTests` (5) and `OutboxWriterTests` (3, schemas checked with JsonSchema.Net). They run against a Postgres 16 container migrated by DbUp.
- **Messaging:** `EventEnvelopeSerializerTests` (4), `OutboxJanitorTests` (2), `OutboxRelayTests` (5).
- **Web:** `ConcurrentModificationAdviceTests` (2).
- **Bootstrap, new:** `AtomicityTests` (4), `ConcurrentModificationHttpTests` (2), `CrashRecoveryTests` (1), `DatabaseUrlTests` (6), `OutboxRelayKafkaTests` (1), `RelayCrashTests` (1). They use Postgres and `apache/kafka:3.8.0` containers.
- **Updated:**
  - Both architecture test classes: 11 ports, and the new projects added.
  - `LoanServiceEndToEndTests` now runs against the database.
  - `RuntimeContractTests` now checks the database-backed classes; `the_repository_stores_copies` is removed along with the class it tested.

## Expected differences from Java (for the final summary)
1. The migration history table is DbUp's `schemaversions`, not `flyway_schema_history`, and the table-list test checks for that name.
2. `DATABASE_URL` becomes an Npgsql connection string instead of `spring.datasource.*` properties, so the URL test checks the connection-string parts.
3. The SQL uses `@x` parameters instead of `:x`, and `= ANY`/`<> ALL` over an array instead of `IN (:ids)`. Results are the same.
4. Every event type must be handled through `Match` rather than a compiler-checked switch over a sealed type.
5. "Broker unavailable" is decided from librdkafka error codes, since there is no `RetriableException` hierarchy in .NET.

## Verification
1. `dotnet build --nologo -v q` with no warnings.
2. `dotnet test --nologo -v q`, then again with `--logger trx`. Docker must be running.
3. Filtered runs from `verify.yaml`: `FullyQualifiedName~Architecture`, `~Vector`, `~Property` and `~Idempoten`.
4. Manual smoke check: start compose, run the bootstrap, POST a loan, call `/health/ready`, and check the event envelope arrives on `loan.events.v1`.