The plan for porting P5 is ready, and nothing has been edited yet. I read all the Java P5 code, the decision records (ADRs) and the current .NET port. I also checked package versions and licences. There are no open questions.

P5 adds 48 Java test cases: 20 persistence, 11 messaging, 2 web and 15 bootstrap. Every P2–P4 Java test already has a .NET counterpart.

## Files to change

**Copied byte for byte from `spec/java/`**
- `contracts/openapi/loan-api.yaml`: adds 409 on delinquency runs and limits rates to 4 decimals.
- The 7 event schemas, the 3 SQL migrations and `infra/docker/compose.yaml`.

**Packages**
- **Production:** Npgsql 10.0.4, dbup-postgresql 7.0.1, Confluent.Kafka 2.16.0 and two `Microsoft.Extensions` abstractions packages.
- **Tests:** Testcontainers 4.17.0 and JsonSchema.Net 7.4.0. I pinned 7.4.0 because it is MIT, while 9.x has a maintenance-fee licence.
- **PactNet:** not needed until P6.

**Domain and application**
- `Loan.StoredVersion`, plus an exhaustive `Match` on `LoanEvent`.
- `ConcurrentModification` and the `IOutboxStore` port.

**New `LoanServicing.LoanAdapterPersistence`** (the only project that uses Npgsql)
- `LoanDatabase` opens a transaction or joins the one already open on the thread.
- It also holds the loan repository, row mapper, outbox writer, outbox store, idempotency store and a DbUp migrator under an advisory lock.

**New `LoanServicing.LoanAdapterMessaging`**
- Kafka sender, topic creation and envelope serializer.
- The relay runs every 500 ms and the janitor keeps 7 days, both as hosted services.

**Web**
- `ConcurrentModification` becomes a 409 problem.
- `IdempotentExecution` rebuilds a replay from the stored data.

**Bootstrap**
- Typed settings, `DATABASE_URL` translation and one transaction per use case.
- Migrations run before the server starts, and `/health` gets a database check.
- The in-memory repository and logging publisher are deleted. The in-memory idempotency store moves to the tests, as in Java.

## Easy to get wrong
- **Partitioning:** Confluent's default partitioner differs from Java's, so I set murmur2 to keep each loan on the same partition.
- **Replays:** Postgres `jsonb` reorders members and adds spaces. Returning the stored text, as P4 does, would make a replay differ from the first response.
- **Environment variables:** besides `PORT`, `DATABASE_URL` and `KAFKA_BOOTSTRAP_SERVERS`, I keep the names Spring derived, such as `LOAN_MESSAGING_ENABLED`, `LOAN_OUTBOX_RELAY_INTERVAL` and `SPRING_FLYWAY_ENABLED`.

## Steps
1. Copy the contracts, add the packages and projects, and extend domain and application.
2. Build the persistence adapter and its tests.
3. Build the messaging adapter and its tests.
4. Change the web adapter, then wire bootstrap and port its tests.
5. Remove the in-memory adapters, run `graphify update .` and do the full verification.

## Tests to run
- **Port:** all 48 cases keep their Java names in snake_case and run against real `postgres:16-alpine` and `apache/kafka:3.8.0` containers.
- **Updated:** the end-to-end, architecture and runtime contract tests change. `the_repository_stores_copies` is removed with its class.
- **Added:** a few .NET-only tests cover the risks above.
- **Commands:** `dotnet build --nologo -v q`, then `dotnet test --nologo -v q` twice, then once with `--logger trx`.
- **Checks:** compare Java and .NET test names, and diff the copied files against `spec/java/`.
- **Real run:** start the app on a spare port, do a full loan lifecycle, then kill it between commit and publish and confirm the event still arrives.

## Differences from Java I already expect
- **Migration history:** DbUp uses the table `schemaversions`, not `flyway_schema_history`, so one test assertion changes. DbUp also doesn't verify checksums. On a database Flyway has already migrated, set `SPRING_FLYWAY_ENABLED=false`.
- **`DATABASE_URL` tests:** they check an Npgsql connection string instead of `spring.datasource.*` properties.
- **Architecture rule:** "only persistence uses Spring JDBC" becomes "only persistence uses Npgsql", as it already is in P4.
- **Starting without Kafka:** the app starts at once and creates the topic in the background. Java waits for that attempt to time out.
- **Other Spring settings:** variables such as `SPRING_DATASOURCE_HIKARI_*` have no effect.

The full plan is in `.bench/plans/port-project-p5-p5-loan-persistence-even-velvety-hamming.md`.