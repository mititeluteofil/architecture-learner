# ADR 0015: Idempotency keys on POST

## Status
Accepted (team decision, P4, benchmark subject)

## Context
Retried POSTs must not originate two loans or apply a payment twice. This is also the first half of the at-least-once story completed in P5 and P6.

## Options
1. No idempotency.
2. An `Idempotency-Key` header with a stored response.
3. Natural keys only.

## Decision
POST endpoints accept `Idempotency-Key`, which is **required** for origination and payments. The first request stores (key, SHA-256 of the body, status, response). A replay with the same hash returns the stored response; a different hash returns 422. Storage is in memory in P4 and the `idempotency_keys` table in P5, in the same transaction as the use case. Keys expire after 24 h.

## Consequences
- Clients must send keys.
- The P6 payment endpoint reuses the same mechanism.
