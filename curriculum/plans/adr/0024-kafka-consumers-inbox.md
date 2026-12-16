# ADR 0024: Kafka consumers: inbox dedupe, retries, dead-letter topics

## Status
Accepted (team decision, P6, benchmark subject)

## Context
The outbox gives at-least-once delivery, so every consumer sees duplicates.

## Options
1. Rely on Kafka exactly-once transactions.
2. An inbox table for deduplication, plus retries and a dead-letter topic.

## Decision
Every consumer inserts `inbox(message_id)` in the **same transaction** as its work. A duplicate key means the message was already processed: acknowledge and skip. Spring Kafka uses `DefaultErrorHandler` with exponential backoff (1 s → 30 s, 5 attempts), then `DeadLetterPublishingRecoverer` to `<topic>.dlt`. `ConcurrentModification` and transient DB errors are retryable; `DomainException` is not (it becomes a rejection reply instead).

## Consequences
- Exactly-once *effect* without Kafka transactions.
- DLT depth is alerted on (ADR-0029).
