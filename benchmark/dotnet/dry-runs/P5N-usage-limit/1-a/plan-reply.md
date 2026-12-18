# Plan: port P5 (loan persistence and events) to .NET 10

I read all the Java P5 code and tests, the ADRs and the current .NET code, and edited nothing except the plan file. No builds or tests have been run yet. There are no open questions.

## What P5 changes

| Area | Change |
|---|---|
| OpenAPI | `409` added to `/v1/delinquency-runs`; the interest rate allows at most 4 decimals (was 6) |
| Domain | `Loan.StoredVersion`: -1 if never stored, otherwise the loaded version |
| Application | `ConcurrentModification` exception and an `IOutboxStore` port (11 ports in total) |
| Web | `ConcurrentModification` becomes 409 `concurrent-modification` |
| New projects | `LoanServicing.LoanAdapterPersistence` and `LoanServicing.LoanAdapterMessaging`, each with a test project |
| Bootstrap | One transaction per use case, migrations, `DATABASE_URL`, `KAFKA_BOOTSTRAP_SERVERS`, scheduled relay and janitor |
| Removed | `InMemoryLoanRepository` and `LoggingEventPublisher`; `InMemoryIdempotencyStore` moves to the bootstrap tests, as in Java |

## Steps

1. **Shared files and packages**
   - Copy the OpenAPI file, 7 event schemas, 3 SQL migrations and `compose.yaml` unchanged. The vectors are already identical.
   - Add Npgsql 10.0.4, dbup-postgresql 7.0.1, Confluent.Kafka 2.16.0, Testcontainers 4.17.0 (PostgreSql and Kafka) and two `Microsoft.Extensions.*.Abstractions` packages.
   - Add JsonSchema.Net 7.4.0, which is MIT; the current 9.x has a EULA.
   - Add the four new projects to `LoanServicing.slnx`.

2. **Domain and application**
   - Change `Model/Loan.cs`.
   - Add `Error/ConcurrentModification.cs` and `Port/Out/IOutboxStore.cs`.

3. **Web adapter**
   - Add the 409 case in `ProblemDetailsAdvice.cs`.
   - Make `IdempotentExecution.Run` rebuild replays through the response DTO, as Java does. `jsonb` reorders members, so returning the stored text would change a replay's JSON.

4. **Persistence** (the only project that uses Npgsql)
   - `LoanDatabase` stands in for `JdbcClient` and `TransactionTemplate`: it joins the thread's open transaction or starts one.
   - Port the two JDBC stores, the repository, the row mapper and `OutboxWriter` with the same SQL.
   - `SchemaMigrator` runs DbUp under a Postgres advisory lock, because Flyway locks and DbUp does not.

5. **Messaging**
   - Port the envelope serializer, sender, topic setup, `OutboxRelay` and `OutboxJanitor`, with two fixed-delay hosted services.
   - The producer uses `acks=all`, idempotence and the **`Murmur2Random` partitioner**. The .NET client's default would put a loan's events on a different partition than Java.

6. **Bootstrap**
   - Add the `DATABASE_URL` translation, `TransactionBoundary` and six small transactional decorators.
   - Run migrations as the first hosted service, before the relay and the web server start.
   - Put the defaults in code, because `appsettings.json` is not found when the app starts from the workspace root.
   - Still honour `LOAN_MESSAGING_ENABLED`, `LOAN_OUTBOX_RELAY_INTERVAL`, `LOAN_OUTBOX_JANITOR_INTERVAL`, `LOAN_IDEMPOTENCY_TTL`, `SPRING_FLYWAY_ENABLED` and `SPRING_FLYWAY_LOCATIONS`.
   - Add a database check to `/health` only; live and ready stay independent of the database.

7. **Refresh the code map** with `graphify update .`.

## Tests

| Project | Java tests to port |
|---|---|
| Persistence (new) | 20: idempotency store 5, repository 6, outbox store 6, outbox writer 3 |
| Messaging (new) | 11: envelope 4, janitor 2, relay 5 |
| Web | 2: lost race on a payment and on a delinquency run |
| Bootstrap | 15: atomicity 4, concurrent modification 2, crash recovery 1, `DATABASE_URL` 6, relay with Kafka 1, relay crash 1 |

- **Containers:** each database test project uses one Postgres 16 container, and bootstrap also uses one Kafka 3.8 container. Test classes in those projects run one after another because they share a database.
- **Existing tests that must change:** both architecture test classes, `RuntimeContractTests` and `LoanServiceEndToEndTests`.
- **.NET-only checks:** I'll add a few where the port could drift, such as replay bytes, the partitioner, timestamp format and `/health` with the database down.

## Verification

1. Run `dotnet build --nologo -v q`, then `dotnet test --nologo -v q`, then once more with `--logger trx`. Everything must be green with nothing skipped.
2. Diff the copied files against `spec/java/` and confirm `spec/` is untouched.
3. Compare Java and .NET test names per module again to show none is missing.
4. Run the real service with only `PORT`, `DATABASE_URL` and `KAFKA_BOOTSTRAP_SERVERS`, then originate, activate, pay and replay, and check the topic. This uses throwaway containers on free ports, since 5432 is taken on this machine.
5. Search the new code for `TODO`, `LEARNER` and `NotImplementedException`.

## Differences I expect to report

- **Migration history:** DbUp records it in `schemaversions`, not `flyway_schema_history`, and without checksums. A database already migrated by Flyway needs `SPRING_FLYWAY_ENABLED=false`.
- **Spring-only variables:** `SPRING_DATASOURCE_*` and `SPRING_KAFKA_*` are not read. All variables P5 uses from the runtime contract are.
- **JDBC URL parameters** with no Npgsql equivalent are ignored.
- **Event mapping:** a test over all seven event types checks that each is mapped; in Java the compiler does.
- **Broker outage:** a send gives up after 15 s, while Java can block for up to 60 s first. The result is the same: the batch stops and is retried.

The plan is also saved in `.bench/plans/port-project-p5-p5-loan-persistence-even-memoized-wilkes.md`.