# ADR 0019: Optimistic locking with a version column

## Status
Accepted (team decision, P5, benchmark subject)

## Context
Two requests (or an HTTP call and a saga command) can update the same loan at the same time.

## Options
1. Pessimistic `SELECT … FOR UPDATE`.
2. Optimistic: a `version` column checked on update.

## Decision
Use **optimistic locking**: `UPDATE loans … SET version = version + 1 WHERE id = ? AND version = ?`. Zero rows updated throws `ConcurrentModification`, which maps to HTTP 409. Kafka command consumers (P6) retry it through the error handler's backoff.

## Consequences
- No locks are held across user think-time.
- Conflicts surface as retries, which the saga's idempotency already tolerates.
