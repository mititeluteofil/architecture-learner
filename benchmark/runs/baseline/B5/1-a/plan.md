# P5 `loan-persistence-events`: implementation plan

I only read code and checked that the main new dependencies are on Maven Central. I haven't run a build or any tests. Existing tests stay unedited.

## Design points the spec leaves open

1. **Relay and the ArchUnit rules.** `OutboxRelay` belongs in `adapter.messaging`, but three rules limit how it reads the table:
   - Only `adapter.persistence` may use `spring.jdbc`.
   - Adapters may not depend on each other.
   - A new application port needs an ADR.

   So messaging declares a small `Outbox` interface, persistence holds the SQL in `JdbcOutbox`, and bootstrap joins them with a delegating bean.
2. **`ConcurrentModification` goes in `loan.application.error`.** It can't join the sealed `DomainException`: ADR-0024 treats the two differently, and `DomainExceptionTest` pins the four subtypes.
3. **Version column.** 0 means never saved, and the first insert stores 1. One upsert updates only `WHERE loans.version = :version`; zero rows throws `ConcurrentModification`.
4. **Event order per loan.**
   - **Same transaction:** `PaymentApplied` and `LoanPaidInFull` are written together, so `now()` would tie. I use the database's `clock_timestamp()`, with one insert per event.
   - **Several replicas:** with `SKIP LOCKED`, a second replica could send a loan's event 2 while the first still holds event 1. I keep the spec's SELECT and add a filter that holds such rows back.
   - **Failed send:** later events of that loan in the batch are skipped. A retriable Kafka error ends the batch, so an outage doesn't hold the transaction open.
5. **Consistent reads.** Loading takes two queries, so `GetLoan` runs read-only at `REPEATABLE_READ`. The version check protects writes.
6. **Interest rate scale.** Trailing zeros are stripped on load. A rate with more than 4 decimals is rejected with 400, because Postgres would silently round it.
7. **Testcontainers 1.21.4.** The Boot BOM is imported, not inherited, so setting `testcontainers.version` has no effect. `testcontainers-bom` must be imported before it.
8. **Transaction boundary.** ADR-0011 mentions `@Transactional` in bootstrap. I plan a `TransactionTemplate` there instead, because it directly replaces the existing `locked(...)` wrapper. The boundary is the same.

## Steps

**1. Build, contracts and infra**
- Root `pom.xml`: the two new modules, the Testcontainers BOM, and a test-only JSON Schema validator.
- `infra/docker/db/migrations/loan/`: `V001__loans.sql`, `V002__outbox.sql` and `V003__idempotency.sql`, exactly as in the spec's data model.
- `infra/docker/compose.yaml`: Postgres 16 and Kafka 3.8.0 only.
- `contracts/events/loan/<Event>.v1.json`: seven schemas describing `data`, with amounts as strings.
- `contracts/openapi/loan-api.yaml`: document the new 409 code, and add a 409 to `/v1/delinquency-runs`.

**2. Domain, application and web**
- `Loan.reconstitute(...)`, which records no events.
- `ConcurrentModification`.
- A handler in `ProblemDetailsAdvice` returning 409 with `/problems/concurrent-modification`.

**3. `loan-adapter-persistence`**
- `JdbcLoanRepository` and `LoanRowMapper`: the upsert, then delete and insert only the changed installments.
- `OutboxWriter`: requires an existing transaction, so it can't write outside the loan's. A helper maps each event to its type and JSON.
- `JdbcOutbox`: lock a batch, mark published, count attempts, delete old rows.
- `JdbcIdempotencyStore`: the key claim, use case and stored response share one transaction. Concurrent calls with the same key wait, then replay.

**4. `loan-adapter-messaging`**
- `KafkaTopics`: `loan.events.v1` with 6 partitions.
- `EventEnvelopeSerializer`: the envelope `id` is the outbox row id, so consumers can recognise duplicates.
- `OutboxRelay`: every 500 ms, batches of 100, waiting for each ack.
- `OutboxJanitor`: hourly, deletes published rows older than 7 days.

**5. `loan-bootstrap`**
- `LoanServiceConfiguration`: replace the in-memory beans and global lock with transactions, add the `Outbox` bridge bean, and enable scheduling.
- `LoanServiceApplication` and `pom.xml`: scan and depend on both adapters, and drop the compile-scope test-jar.
- `DatabaseUrlEnvironmentPostProcessor`: turns `DATABASE_URL` into datasource settings (ADR-0016).
- `application.yml`: Flyway off by default (ADR-0018), plus the Kafka settings. A new `application-local.yml` turns Flyway on for local runs.

## Tests

`LoanServiceEndToEndTest` and `RuntimeContractTest` start the whole app with no database settings. To leave them untouched, a test-only environment post-processor starts shared Postgres and Kafka containers and sets `DATABASE_URL` and `KAFKA_BOOTSTRAP_SERVERS`. The relay is effectively off in tests unless a test drives it. **From here on, `mvn test` needs Docker.**

| Module | New tests |
|---|---|
| domain | Reconstituting a loan |
| web | `ConcurrentModification` returns 409 |
| persistence | Round-trip in every state; stale and two-thread saves; outbox writing and locking with two sessions; idempotency replay, failure, expiry and concurrency; all seven events against their schemas |
| messaging | Envelope; relay failure handling; janitor cutoff |
| bootstrap | `DATABASE_URL` parsing; HTTP 409 under a real conflict; atomicity both ways; order per loan on Kafka; crash after send gives a duplicate with the same `id`; restart between commit and publish loses nothing |

The ArchUnit rule the plan asks for already exists in `BootstrapArchitectureTest`. It covers the new adapters once bootstrap depends on them.

## Verification

1. After each step, run `mvn -q -B test -pl <module> -am`. At the end, run `mvn -q -B test` and `mvn -B verify`.
2. Start compose and run the jar from the repo root with the `local` profile. Originate, activate and pay with curl, then check the topic and `published_at` in `outbox`.
3. Confirm with `git diff --stat` that no existing test file changed.

## Not included

- **Commit and `subject-p5` tag:** the spec's "done when" includes pushing the tag, but I'll only commit, tag or push if you ask.
- **Later projects:** outbox metrics, trace headers and kafka-init (P7), and consumers (P6).
- **Purging expired idempotency keys:** an expired key can be reused, but its row stays until then.

The plan is also saved at `C:\Users\emarcu\.claude\plans\implement-project-p5-p5-loan-persistence-zippy-kahn.md`.