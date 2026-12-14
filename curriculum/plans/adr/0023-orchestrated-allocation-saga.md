# ADR 0023: Orchestrated saga for payment allocation

## Status
Accepted (team decision, P6, benchmark subject)

## Context
Applying a payment touches two services and can fail on either side: the loan is closed, the currency differs, the service is down.

## Options
1. Choreography: services react to each other's events.
2. Orchestration: payments-service runs an explicit, persisted saga.
3. 2PC/XA.

## Decision
Use **orchestration**. `PaymentAllocationSaga` lives in payments-service and is persisted in `payment_sagas` with a version. The states are a sealed `SagaState`: `Received`, `AwaitingLoan`, `Applied`, `RefundPending`, `Completed`, `Refunded` and `Failed`. Commands and replies carry `sagaId` and `commandId`. **Compensation:** a rejection refunds the full amount, and an overpayment refunds the excess. A sweeper resends timed-out commands (5 min, at most 3 times), then marks the saga `Failed` and raises an alert metric.

## Consequences
- The whole flow is readable in one class and testable state by state.
- Payments-service becomes the coordinator, but loan-service stays unaware of sagas: it only handles a command.
