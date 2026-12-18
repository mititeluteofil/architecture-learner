I've written the plan to `.bench/plans/port-project-p5-p5-loan-persistence-even-iterative-fog.md`. Nothing has been edited yet. I couldn't call ExitPlanMode because this session doesn't have it, so I'm ending the plan phase here.

## Plan: port P5 `loan-persistence-events` to .NET 10

**Shared files (copied unchanged from `spec/java`):** `infra/docker/compose.yaml`, the three migrations under `infra/docker/db/migrations/loan/`, and the 7 event schemas under `contracts/events/loan/`.

**.NET tools in place of the Java ones:**

| Java | .NET |
|---|---|
| `JdbcClient` | Plain Npgsql with a small helper class (no ORM) |
| `TransactionTemplate` | Our own version: joins an open transaction if there is one, otherwise opens one |
| Flyway | DbUp, running the same SQL files |
| `KafkaTemplate` | Confluent.Kafka |
| networknt schema validator | JsonSchema.Net |
| Testcontainers | Testcontainers for .NET 4.17 (Postgres and Kafka) |

Npgsql is pinned to 10.0.x because `dbup-postgresql` 7.0.1 requires it on net10.

**Changes by project:**
1. **Domain:**
   - New `ConcurrentModification(string loanId, long expectedVersion)` error.
   - `Loan` gets a settable `Version`, `Rehydrate(...)` and `MarkPersisted(...)`.
2. **Web adapter:**
   - `ConcurrentModification` maps to 409.
   - `IdempotentExecutor` gets a transaction wrapper (default: none). The per-key lock stays outside the transaction, as in Java.
3. **New `Adapter.Persistence` project:**
   - Loan repository: same upsert with the version check, rewrites only the installments that changed.
   - Row mapper, outbox writer (events from one command spaced 1 µs apart to keep their order), outbox store (`FOR UPDATE SKIP LOCKED`, failed rows get `attempts+1`), table-backed idempotency store (24 h expiry), and the migration runner.
4. **New `Adapter.Messaging` project:**
   - Envelope serializer: same fields, field order and `dataschema`; `time` formatted like Java's `Instant.toString()`.
   - Topic `loan.events.v1` with 6 partitions; the relay waits for the broker's ack before marking a row published.
   - Janitor deletes published rows older than 7 days.
5. **Host:**
   - Remove the P4 in-memory repository and logging publisher.
   - Add bridges between the adapters, a transaction around each command use case, and `DATABASE_URL` → Npgsql connection string.
   - Add a background service that runs the relay every 500 ms and the janitor hourly, switched by `Loan:Outbox:Relay:Enabled`.
   - Run migrations at startup.

**Tests:** every Java test gets a .NET twin.
- **Persistence:** 20 tests, against Postgres 16 in Testcontainers.
- **Messaging:** 9 tests, against Kafka 3.8 in Testcontainers.
- **Web:** the 409 mapping test.
- **Host:** `DATABASE_URL` translation tests, the outbox durability test, and `BootstrapArchitectureTest` (only Persistence may use Npgsql; adapters don't depend on each other).
- The existing host tests now run against a shared Postgres container with the relay switched off.

**Two existing tests have to change:**
- **`ProblemDetailsAdviceTest`:** its helper passes `"x"` for every constructor parameter, which can't build the new `ConcurrentModification(string, long)`.
- **The end-to-end replay check:** it must compare JSON by content, not as strings. The replayed body now comes from a `jsonb` column, and Postgres reorders the keys. Java compares maps, so key order never mattered there.

**Differences from the Java version (to report at the end):**
- The migration history table is DbUp's `schemaversions`, not `flyway_schema_history`.
- `DATABASE_URL` becomes an Npgsql connection string, and only `sslmode` is carried over from the URL's query string.
- The open transaction is tracked per async flow rather than per thread. So the "two relays" test starts its second relay with that flow suppressed, so it doesn't join the first relay's transaction.
- Confluent.Kafka has no `max.block.ms`, so the send timeout caps the wait instead.

**Checks:** `dotnet build` and `dotnet test` from the root, with Rancher Desktop running. Then a manual run with the compose file, confirming a published outbox row and the event on `loan.events.v1`. Afterwards I'll save these decisions with `trail note` and run `trail check`.

📝 Used the P3/P4 learnings: Bench's `TimeProvider` clock pattern, and their rule that the host reads settings from configuration so the test factory can override them (applied here to the connection string and the relay switch).

🌱 trail saved ~2,035 tokens this turn (1 call)