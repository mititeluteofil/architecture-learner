# ADR 0011: Domain events recorded in the aggregate, pulled by the application

## Status
Accepted (team decision, P3, benchmark subject)

## Context
Events must leave the domain without the domain knowing about publishing, and in P5 they must be written in the same transaction as the aggregate.

## Options
1. The aggregate calls a publisher.
2. The aggregate records events; the application service pulls and publishes them.
3. Spring `@DomainEvents`.

## Decision
`Loan` appends `LoanEvent` records to an internal list. The application service calls `repository.save(loan)`, then `publisher.publish(loan.pullEvents())`, inside one transaction boundary owned by the application service (the `@Transactional` annotation is added in bootstrap configuration, not in the domain).

## Consequences
- The domain stays framework-free.
- In P5 the publisher writes to the outbox in the same transaction (ADR-0020).
- Tests assert on `pullEvents()` directly.
