# PLAN — P5 `loan-persistence-events` (days 14–16)

**Goal:**
- Persist the loan aggregate in PostgreSQL 16, with migrations managed by Flyway.
- Publish domain events reliably through a transactional outbox, relayed to Kafka.

## Scope

- **In:**
  - `loan-adapter-persistence` (JdbcClient);
  - Flyway migrations;
  - optimistic locking;
  - the outbox table and polling relay;
  - `loan-adapter-messaging` (Kafka producer);
  - the event JSON schemas;
  - compose for Postgres and Kafka.
- **Out:** consumers (P6), images (P7).

## Data model (`infra/docker/db/migrations/loan/`)

```sql
-- V001__loans.sql
loans(id uuid pk, borrower_id uuid, principal_amount numeric(19,4), currency char(3),
      annual_rate numeric(7,4), term_months int, state text, state_since date,
      days_past_due int, version bigint not null, created_at timestamptz, updated_at timestamptz)
installments(loan_id uuid fk, number int, due_date date, principal_due numeric(19,4), interest_due numeric(19,4),
             principal_paid numeric(19,4), interest_paid numeric(19,4), pk(loan_id, number))
-- V002__outbox.sql
outbox(id uuid pk, aggregate_type text, aggregate_id uuid, event_type text, payload jsonb,
       headers jsonb, occurred_at timestamptz, published_at timestamptz null, attempts int default 0)
create index outbox_unpublished on outbox(occurred_at) where published_at is null;
-- V003__idempotency.sql
idempotency_keys(key text pk, request_hash text, response_status int, response_body jsonb, created_at timestamptz)
```

## Flow (ADR-0020)

```
use case ──► LoanRepository.save(loan)            ┐ one DB transaction
         └─► LoanEventPublisher.publish(events)   ┘ (writes rows into outbox, not Kafka)

OutboxRelay (@Scheduled, every 500 ms)
  SELECT … FROM outbox WHERE published_at IS NULL ORDER BY occurred_at LIMIT 100 FOR UPDATE SKIP LOCKED
  → KafkaTemplate.send(topic, key=aggregate_id, value=envelope).get()
  → UPDATE outbox SET published_at = now()       (attempts++ on failure; never deleted in-line)
OutboxJanitor: deletes published rows older than 7 days
```

## Events (ADR-0021)

- **Topic:** `loan.events.v1`, 6 partitions, keyed by `loanId`.
- **Envelope:** `{ id, type, source, subject, time, dataschema, data }` (CloudEvents attributes, JSON).
- **Schemas:** one JSON Schema per event type in `contracts/events/loan/*.json`.

## Modules and packages

```text
loan.adapter.persistence   JdbcLoanRepository, LoanRowMapper, JdbcIdempotencyStore, OutboxWriter (implements LoanEventPublisher)
loan.adapter.messaging     OutboxRelay, OutboxJanitor, EventEnvelopeSerializer, KafkaTopics
```

## Tests

- **Repository:** Testcontainers Postgres 16 runs the Flyway migrations, then a save/load round-trip.
- **Concurrency:** a concurrent update fails with `ConcurrentModification`, which maps to HTTP 409.
- **Atomicity:** if `save` throws, no outbox row exists. If the outbox insert fails, the loan is not saved.
- **Relay:** with Testcontainers Kafka, events arrive in order per loan, and a relay crash after send but before marking published gives a duplicate. That is at-least-once, and the test documents it.
- **ArchUnit:** only the `adapter.persistence` package may import `org.springframework.jdbc`.

## Done when

- **Behaviour:** killing the app between commit and publish loses no event.
- **Release:** the `subject-p5` tag is pushed.

## ADRs

- 0017 Spring `JdbcClient` with hand-written mapping, no ORM
- 0018 Flyway, migrations under `infra/docker/db/migrations/<service>/`
- 0019 Optimistic locking with a version column
- 0020 Transactional outbox with an in-process polling relay
- 0021 Event envelope, topics and keys
