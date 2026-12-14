# ADR 0021: Event envelope, topics and keys

## Status
Accepted (team decision, P5, benchmark subject)

## Context
Events cross service boundaries from P6 on, and need a stable shape, versioning and ordering.

## Options
1. Raw domain JSON.
2. A CloudEvents-style JSON envelope with JSON Schema per type.
3. Avro with Schema Registry.

## Decision
Use a **CloudEvents-attribute JSON envelope** (`id`, `type` like `loan.PaymentApplied.v1`, `source`, `subject` = aggregate id, `time`, `dataschema`, `data`). There's one JSON Schema per type in `contracts/events/`, validated in producer tests. Topics are `<context>.<kind>.v1` (`loan.events.v1`, `loan.commands.v1`, `loan.replies.v1`, `payment.events.v1`), 6 partitions each, keyed by `loanId`. Schema Registry is not used in v1. `infra/CONTRACT.md` mentions it; an envelope `dataschema` URL is enough for one language.

## Consequences
- Breaking changes create a new `.v2` type and topic.
- Ordering is per loan only.
