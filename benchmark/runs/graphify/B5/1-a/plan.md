# P5 `loan-persistence-events`: implementation plan

No project files have been changed. The main risk is Testcontainers: I haven't run it against your Docker 29.5.3. The build also needs to download the Kafka image and some Maven artifacts, and the registries are reachable.

## Gaps in the spec and how I resolve them

1. **Relay without JDBC:** `OutboxRelay` belongs in messaging, but only persistence may use Spring JDBC, and adapters can't depend on each other. I add a port, `OutboxStore`, in `application.port.out`. ADR-0010 wants an ADR for each new port, but `spec/` is off limits, so you may want to add one.
2. **Outbox payload:** the row stores the event's `data` and its type, `loan.<Event>.v1`. `EventEnvelopeSerializer` builds the envelope when the event is sent.
3. **Version check:** existing tests fix `Loan.version()` as a count of state changes, so after a command it is no longer the loaded version. I add `Loan.storedVersion()` for the lock check.
4. **`ConcurrentModification`:** it goes in `application.error`, not under `DomainException`. ADR-0007 and an existing test fix that hierarchy at four subtypes, and ADR-0024 treats the two differently.
5. **Idempotency `Location`:** the specified table has no column for it, so `response_body` holds `{"location", "body"}`.
6. **Rate precision:** the API accepts 6 decimals but the column holds 4. I tighten the OpenAPI pattern to 4, so **longer rates now return 400** instead of being silently rounded.
7. **Ordering with several replicas:** `SKIP LOCKED` alone lets a second relay send a loan's later events first. I keep the specified query, then drop rows whose loan has an earlier unpublished row outside the batch. Events from one save get timestamps 1 µs apart.

## Files to change

**Parent `pom.xml`**
- Add the two new modules.
- Import the Testcontainers 1.21.4 BOM before Spring Boot's, because Boot's 1.19.8 predates the Docker 29 fix.
- Add a JSON Schema validator for tests.

**`loan-domain` and `loan-application`**
- Add `storedVersion()`, `ConcurrentModification` and `OutboxStore`.

**`infra/docker/`**
- Add migrations `V001` to `V003` as specified.
- Add `compose.yaml` with Postgres 16 and Kafka 3.8.

**`contracts/`**
- Add seven event schemas in `events/loan/`.
- In the OpenAPI file, change the rate pattern and add a 409 response on `/v1/delinquency-runs`.

**`loan-adapter-persistence` (new)**
- `JdbcLoanRepository`: a version-checked upsert that rewrites only changed installments.
- `LoanRowMapper`, `OutboxWriter` and `JdbcOutboxStore`.
- `JdbcIdempotencyStore`: an advisory lock per key, in the same transaction as the use case, with a 24-hour expiry.

**`loan-adapter-messaging` (new)**
- `KafkaTopics`: 6 partitions.
- `EventEnvelopeSerializer`.
- `OutboxRelay`: runs every 500 ms in batches of 100. A failed send raises `attempts` and holds back that loan's later events; if the broker is down, the batch stops.
- `OutboxJanitor`: deletes rows published more than 7 days ago.

**`loan-adapter-web`**
- Add one handler that returns 409 with `/problems/concurrent-modification`.

**`loan-bootstrap`**
- `TransactionBoundary`: a small `@Transactional` bean that wraps each use case, so the services stay framework-free.
- `DatabaseUrlEnvironmentPostProcessor`, plus Flyway and Kafka settings.
- Remove the in-memory loan repository and the logging publisher.
- Move `InMemoryIdempotencyStore` to the test tree, because its existing test must stay.
- Add test config that uses a Testcontainers JDBC URL, so `LoanServiceEndToEndTest` should run unchanged.

## Steps

1. POMs, migrations, domain and application additions.
2. Persistence module and its tests.
3. Messaging module, schemas and unit tests.
4. Web handler and OpenAPI edits.
5. Bootstrap wiring and integration tests.
6. Compose, the full `verify`, then `graphify update .`.

## Tests to add

No existing test is edited.

| Area | What the tests prove |
|---|---|
| Repository | Migrations run, all five states round-trip, and a stale save throws `ConcurrentModification` |
| Idempotency | Replay, expiry, failures not stored, and concurrent calls run once |
| Outbox | Every event type matches its schema, and a second relay can't overtake a loan |
| Relay and janitor units | Envelope shape, failure handling and the 7-day cutoff |
| HTTP conflict | 409 Problem Details, and parallel payments leave a correct balance |
| Atomicity | A forced database failure on installments, then on the outbox, leaves no partial rows |
| Relay with Kafka | Events arrive in order per loan, and a crash after send gives a duplicate with the same `id` |
| Crash recovery | Commit, stop the app, restart, and the event still arrives |
| `DATABASE_URL` | Parsing, encoded passwords and a missing variable |

The ArchUnit JDBC rule already exists in `LoanServiceArchitectureTest`. It will cover the new modules once they are on bootstrap's classpath.

## Verification

- **Per module:** `mvn -q -B -pl <module> -am test`
- **Final:** `mvn -q -B verify` from the workspace root, with Docker running.
- **By hand:** start compose and the app, originate a loan with `curl`, and read `loan.events.v1` with a console consumer.
- **Untouched files:** `git status` shows no changes to `spec/` or existing tests.

## Not included

- **Release:** committing, tagging `subject-p5` and pushing. No git remote is configured, and I'd only do these if you ask.
- **Old idempotency rows:** expired keys are ignored and overwritten on reuse, but not deleted.
- **Tracing:** outbox `headers` stays `{}` until P7.

The plan is also saved at `C:\Users\mtoma\.claude\plans\implement-project-p5-p5-loan-persistence-merry-scott.md`.