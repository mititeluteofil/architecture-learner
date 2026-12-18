# ADR 0020: Transactional outbox with an in-process polling relay

## Status
Accepted (team decision, P5, benchmark subject)

## Context
Writing to the database and publishing to Kafka cannot be one atomic operation. Losing an event, or publishing one for a rolled-back change, breaks downstream services.

## Options
1. Publish to Kafka after commit (dual write).
2. Transactional outbox plus a polling relay in the app.
3. Transactional outbox plus Debezium CDC.

## Decision
Use a **transactional outbox with a polling relay** inside each service. Events are inserted into `outbox` in the same transaction as the aggregate. `OutboxRelay` runs every 500 ms: it selects unpublished rows with `FOR UPDATE SKIP LOCKED LIMIT 100`, sends each with `acks=all` and waits for the ack, then sets `published_at`. Delivery is **at-least-once**, ordered per aggregate by the partition key. Debezium is rejected for now because it adds Kafka Connect to every environment.

## Consequences
- Consumers must be idempotent (ADR-0024).
- Many replicas can relay safely without a leader.
- Polling adds up to about 500 ms of latency; that's acceptable.
- Outbox lag is a first-class metric (ADR-0029).
