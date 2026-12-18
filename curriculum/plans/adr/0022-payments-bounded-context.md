# ADR 0022: Payments is a separate bounded context owning its schema

## Status
Accepted (team decision, P6, benchmark subject)

## Context
Payment intake (receiving money, refunds, retries) changes for different reasons than loan accounting. The spine's P6 slot is a bounded-context split.

## Options
1. Payments as a module inside loan-service.
2. A separate service sharing the loan tables.
3. A separate service with its own schema, talking over messages.

## Decision
`payments-service` is a **separate deployable** with its own `payments` schema and DB user, on the same Postgres server (one server keeps the infra simple; separate users enforce ownership). It never reads loan tables. It learns loan currency and state from `loan.events.v1` into a local `loan_view` table.

## Consequences
- The cross-context consistency is eventual, and the saga handles it (ADR-0023).
- The same Postgres server is a shared failure domain; that's accepted for cost.
