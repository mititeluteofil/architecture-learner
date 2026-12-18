I haven't changed anything yet; this is the plan. The full plan is in `C:\Users\tmititelu\.claude\plans\implement-project-p5-p5-loan-persistence-memoized-octopus.md`.

## Five things in the current code that shape the design
1. **`Loan` can't be loaded back from the database.** Its constructor is private and `version` is fixed at `0L`. I'll add `Loan.rehydrate(..., long version)` and `markPersisted(long)`. A new loan keeps version 0 because `LoanPaymentAllocationTest:187` checks that, so stored rows start at 1.
2. **`ConcurrentModification` doesn't exist yet.** ADR-0014 maps it to 409 in the exhaustive switch over `DomainException`, so it becomes a new domain error type, mapped in `ProblemDetailsAdvice`.
3. **The architecture rules prevent the obvious wiring.**
   - **The rules:** adapters may not depend on each other, and only `adapter.persistence` may use Spring JDBC.
   - **What they rule out:** `OutboxWriter` (persistence) can't call `EventEnvelopeSerializer` (messaging), and `OutboxRelay` (messaging) can't read the outbox table directly. `IdempotencyStore` lives in the web adapter.
   - **What I'll do:** each adapter declares the small interface it needs (`OutboxEventSerializer`, `OutboxSource`, a plain `JdbcIdempotencyStore` API). `loan-bootstrap` connects them.
   - **Separately:** the existing architecture test can't see the adapters from where it runs, so it passes without checking anything. I'll add a real one in bootstrap.
4. **Overriding the Testcontainers version needs a BOM import.** The root pom imports Spring Boot's BOM rather than inheriting from it, so setting a version property does nothing. I'll import `testcontainers-bom:1.21.4` ahead of the Spring Boot BOM.
5. **Transactions go in bootstrap (ADR-0011).** Each use-case interface has one method, so bootstrap wraps each service in a lambda that runs it inside a transaction. `IdempotentExecutor` gets an optional transaction wrapper so the idempotency row is written in the same transaction as the use case (ADR-0015).

## What gets built
- **Build:** root `pom.xml` gets the two new modules and the Testcontainers/JSON-schema dependencies. New poms for `loan-adapter-persistence` and `loan-adapter-messaging`; small additions to the web and bootstrap poms.
- **Migrations:** `infra/docker/db/migrations/loan/V001__loans.sql`, `V002__outbox.sql` and `V003__idempotency.sql`, exactly as the plan lists them.
- **Persistence** (`loan.adapter.persistence`):
  - `JdbcLoanRepository`: saving is one SQL upsert with the version check; zero rows changed means `ConcurrentModification`. Installments that changed are deleted and re-inserted.
  - `LoanRowMapper`, `OutboxWriter`, `JdbcOutboxStore` (the `FOR UPDATE SKIP LOCKED` query), `JdbcIdempotencyStore` (24 h expiry) and `PersistenceConfiguration`.
- **Messaging** (`loan.adapter.messaging`):
  - `KafkaTopics`: `loan.events.v1`, 6 partitions.
  - `EventEnvelopeSerializer`: the CloudEvents-style envelope.
  - `OutboxRelay`: runs every 500 ms, waits for Kafka's acknowledgement, marks the row published, and stops the batch on a failed send.
  - `OutboxJanitor`: deletes published rows older than 7 days.
  - `MessagingConfiguration`.
- **Bootstrap:**
  - Remove the in-memory adapters.
  - Add the transaction wrapping, the bridges, a switch to turn the relay off (`loan.outbox.relay.enabled`), and a `DATABASE_URL` translator (ADR-0016).
  - `application.yml` gets the Flyway and Kafka settings.
  - A test config file points the existing app tests at a throwaway Postgres container, so those tests don't need editing.
- **Contracts and infra:** seven JSON Schemas under `contracts/events/loan/`, and `infra/docker/compose.yaml` with Postgres 16 and Kafka 3.8.

Two details worth knowing:
- **Event order:** two events from one command get the same clock reading, so the outbox writer spaces them 1 µs apart. This keeps per-loan order.
- **Replayed requests:** a replayed 201 won't carry the `Location` header, because the specified `idempotency_keys` table has no column for headers.

## Tests to add
- **Persistence (Postgres 16 container):**
  - The migrations run, then a save/load round trip works.
  - A save from a stale copy throws `ConcurrentModification`.
  - Atomicity both ways: a failed save leaves no outbox row, and a failed outbox insert means the loan isn't saved.
  - The idempotency store saves, expires and reuses keys.
- **Messaging (Kafka container):**
  - Each event's envelope validates against its schema.
  - The relay keeps order per loan.
  - A crash after sending but before marking the row produces a duplicate; the test documents this as at-least-once.
  - A failed send increments `attempts`.
  - The janitor deletes only old published rows.
- **Web:** `ConcurrentModification` returns HTTP 409.
- **Bootstrap:**
  - An ArchUnit test confirms only persistence uses Spring JDBC.
  - A unit test for the `DATABASE_URL` translation.
  - `OutboxDurabilityTest`: an event committed while the relay is off still reaches Kafka once the relay runs.

## Verification
`mvn -q -B test` from the repo root (Docker is available, API 1.56), with per-module runs while iterating. Then a manual check: start compose, run the app, and watch the event arrive on `loan.events.v1`.

Before committing I'll run `trail check` and save a learning on why the adapters are connected in bootstrap. I'll ask you before pushing the `subject-p5` tag.

🌱 trail saved ~3,700 tokens this turn (1 call)