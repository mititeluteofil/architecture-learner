# P5 implementation plan: `loan-persistence-events`

P5 moves loans and idempotency keys from memory into PostgreSQL 16, and publishes events through a transactional outbox relayed to Kafka. Killing the app between commit and publish must lose no event. I only read code for this plan; nothing has been built or run.

**Before implementation:** Docker has to be running, and Rancher Desktop is currently stopped. The new database and Kafka tests need it, and so will the existing `LoanServiceEndToEndTest`. Without Docker they fail rather than being skipped.

## Where the spec and the code need care

1. **`ConcurrentModification` is not a `DomainException`.** An existing test pins exactly four subtypes, and ADR-0024 treats the two differently. It goes in `loan.application.error` and maps to 409.
2. **The repository needs the version the loan was loaded with.** `Loan.version()` has already increased by the time `save` runs, so I add `Loan.loadedVersion()`.
   - A new loan is inserted. Otherwise ADR-0019's `version = version + 1 … WHERE version = ?` applies.
   - Zero rows affected means `ConcurrentModification`. An unchanged loan is not written.
3. **The relay sits in messaging but reads a database table.** Spring JDBC is banned there, adapters can't depend on each other, and a new port needs an ADR. The relay and janitor therefore use plain `java.sql`.
4. **One payment can record two events at the same instant.** `OutboxWriter` uses the database clock plus 1 µs per event, so `ORDER BY occurred_at` is strict per loan.
5. **`SKIP LOCKED` alone can reorder a loan's events across replicas.** The relay holds back any loan that has an earlier unpublished row outside its batch.
6. **`idempotency_keys` has no column for `Location`.** The table stays as specified, and `response_body` stores `{"location", "body"}`.
7. **`annual_rate` holds 4 decimals, but the API accepts 6.** Postgres would round silently, so I tighten the OpenAPI pattern to 4. Rates with more decimals then get a 400.

## Files to change

**Build**
- The root `pom.xml` gets the two new modules, the JSON schema validator (test only), and Testcontainers 1.21.4 ahead of the Boot BOM. Boot manages 1.19.8, which Docker Engine 29 reportedly rejects. I only found secondary sources for the 1.21.4 fix, so I check it first.
- Both adapters and Flyway are added to `loan-bootstrap/pom.xml`.

**Domain, application and web**
- `Loan.java`, the new `ConcurrentModification.java`, and a 409 handler in `ProblemDetailsAdvice.java`.
- `loan-api.yaml`: the rate pattern, and a 409 on `/v1/delinquency-runs`.

**Infrastructure and contracts**
- `infra/docker/db/migrations/loan/V001…V003`, exactly as in the plan's data model.
- `infra/docker/compose.yaml` with Postgres and Kafka under the `infra` profile.
- Seven JSON Schemas in `contracts/events/loan/`, one per event type, each describing the envelope's `data`.

**`loan-adapter-persistence`**
- `LoanRowMapper`.
- `JdbcLoanRepository`: reads the loan before its schedule, and rewrites only changed installments.
- `OutboxWriter`.
- `JdbcIdempotencyStore`: claims the key, runs the use case and stores the response in one transaction, with a 24 h expiry.
- A configuration class.

**`loan-adapter-messaging`**
- `KafkaTopics`: `loan.events.v1`, 6 partitions.
- `EventEnvelopeSerializer`.
- `OutboxRelay`: runs every 500 ms, up to 100 rows, waiting for each ack. A failed send raises `attempts` and holds back that loan's later events; if the broker is down, the batch ends.
- `OutboxJanitor`: deletes rows published more than 7 days ago.
- A configuration class.

**`loan-bootstrap`**
- `UseCaseConfiguration`: wires the new adapters and adds `@Transactional` around each use case (ADR-0011).
- `DatabaseUrlEnvironmentPostProcessor`: turns `DATABASE_URL` into the datasource settings.
- `application.yml` keeps Flyway off, as ADR-0018 requires for deployments. A new `application-local.yml` turns it on.
- Test config points at a Testcontainers Postgres, so `LoanServiceEndToEndTest` runs unmodified.
- `InMemoryLoanRepository` and `LoggingEventPublisher` are deleted. `InMemoryIdempotencyStore` is no longer used by the app but stays, because its existing test must not change.

## Tests to add

| Module | Test | Covers |
|---|---|---|
| persistence | `JdbcLoanRepositoryTest` | Migrations, round trip for all five states, stale and racing saves |
| persistence | `JdbcIdempotencyStoreTest` | Replay with `Location`, expiry, failure not stored, concurrent calls run once |
| persistence | `OutboxWriterTest` | Every event type validates against its schema; strict order |
| messaging | `EventEnvelopeSerializerTest` | Envelope attributes |
| messaging | `OutboxRelayTest` | Order per loan, duplicate after a crash, failed sends, two relays at once |
| messaging | `OutboxJanitorTest` | Only old published rows are deleted |
| web | `ConcurrentModificationProblemTest` | 409 mapping |
| bootstrap | `TransactionBoundaryTest` | Failed save leaves no outbox row; failed outbox insert leaves no loan or key; a real conflict returns 409 |
| bootstrap | `OutboxRecoveryTest` | App stopped after commit; a second instance publishes everything |
| bootstrap | `DatabaseUrlEnvironmentPostProcessorTest` | URL forms, encoded passwords, missing variable |

The ArchUnit rule on Spring JDBC already exists. It starts covering the new modules once bootstrap depends on them.

## Steps

1. Start Docker and run `mvn -q -B verify` for a green baseline.
2. Do the build config, domain, application and web changes, then run `mvn -q -B -pl loan-service/loan-adapter-web -am test`.
3. Add migrations, schemas and persistence, then run the same command for `loan-adapter-persistence`.
4. Add messaging, then run it for `loan-adapter-messaging`.
5. Wire bootstrap, then run the full `mvn -q -B verify` from the root.
6. Check by hand: start compose, run the jar with the `local` profile, then originate, activate and pay. Kill the app before a relay tick, restart it, and read the topic.
7. Run `graphify update .`, and confirm `spec/` and existing tests are unchanged.

**Left to you:** the plan asks for a pushed `subject-p5` tag, but this repo has no remote. I won't commit or tag unless you ask.

The plan is also saved at `C:\Users\mtoma\.claude\plans\implement-project-p5-p5-loan-persistence-mellow-wren.md`.

Sources:
- [TestMu AI: Testcontainers in CI](https://www.testmuai.com/blog/testcontainers-ci/)
- [Spring Boot issue 48104](https://github.com/spring-projects/spring-boot/issues/48104)
- [Docker forum: Testcontainers and Docker Desktop 4.56](https://forums.docker.com/t/testcontainer-stopped-working-after-updating-docker-desktop-to-v4-56-0/150823/2)
- [Testcontainers `junit-jupiter` on Maven Central](https://central.sonatype.com/artifact/org.testcontainers/junit-jupiter)
- [`apache/kafka` on Docker Hub](https://hub.docker.com/r/apache/kafka)