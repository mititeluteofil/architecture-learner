# ADR 0010: Ports catalogue

## Status
Accepted (team decision, P3, benchmark subject)

## Context
The hexagon needs an explicit list of what goes in and out, so that adapters in P4–P6 add no new coupling.

## Options
1. Generic CRUD repositories.
2. Use-case interfaces in, small task-specific ports out.

## Decision
**Driving ports** (one interface per use case, each taking a command record): `OriginateLoan`, `ActivateLoan`, `ApplyPayment`, `EvaluateDelinquency`, `CloseLoan`, `GetLoan`. **Driven ports:** `LoanRepository` (`findById`, `save`), `LoanEventPublisher` (`publish(List<LoanEvent>)`), `ExchangeRates` (ADR-0001), and `java.time.Clock`, injected rather than a custom port. Ports have no default methods.

## Consequences
- A new adapter implements an existing port; adding a port needs an ADR.
- `ApplyPayment` is called by HTTP in P4 and by the Kafka command consumer in P6, through the same port.
