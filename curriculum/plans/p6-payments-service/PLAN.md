# PLAN — P6 `payments-service` (days 17–19)

**Goal:** Split payment intake and allocation into a second bounded context, `payments-service`, which owns its data. It coordinates applying a payment to a loan through an orchestrated saga over Kafka, with a compensating step. Contracts between the two services are checked by tests.

## Scope

- **In:**
  - the `payments-service` modules (same shape as `loan-service`);
  - the saga;
  - commands and replies over Kafka;
  - inbox-based idempotent consumers;
  - Spring Cloud Contract for HTTP and messages.
- **Out:** a real payment provider. Incoming money is simulated with `POST /v1/payments`.
- **Removed from loan-service:** `POST /v1/loans/{id}/payments`. It returns 410 with a Problem Details body pointing to payments-service.

## Bounded contexts (ADR-0022)

| | loan-service | payments-service |
|---|---|---|
| **Owns** | loan, schedule, balances, state | payment, refund, allocation saga |
| **Schema** | `loan` | `payments` (same Postgres server, separate schema and DB user) |
| **Publishes** | `loan.events.v1`, `loan.replies.v1` | `payment.events.v1`, `loan.commands.v1` |
| **Consumes** | `loan.commands.v1` | `loan.replies.v1`, `loan.events.v1` (only to cache loan state and currency) |

## Saga: `PaymentAllocationSaga` (ADR-0023, orchestrated by payments-service)

```
POST /v1/payments {loanId, amount, receivedOn, Idempotency-Key}
  1. RECEIVED        payment stored; saga row created; outbox → command ApplyPaymentToLoan
  2. loan-service    consumes command (inbox dedupe) → Loan.applyPayment → reply PaymentAppliedToLoan{applied, excess}
                     or reply PaymentRejectedByLoan{reason: LOAN_CLOSED | CURRENCY_MISMATCH | NOT_FOUND}
  3a. APPLIED        applied == amount              → COMPLETED, event PaymentCompleted
  3b. PARTIALLY_APPLIED excess > 0 (overpayment)    → command IssueRefund(excess) → REFUND_PENDING → COMPLETED
  3c. REJECTED       → compensation: refund whole amount → REFUNDED, event PaymentRefunded
  timeout: no reply within 5 min (saga sweeper)     → resend command (same commandId); after 3 → FAILED, alert
```

- **Persistence:** saga state lives in the `payment_sagas` table: `id`, `payment_id`, `state`, `step`, `attempts`, `deadline`, `version`.
- **Transitions:** one exhaustive `switch` over a sealed `SagaState`.
- **Refunds:** a refund is internal to payments-service (`RefundGateway` port, with a fake adapter that logs). It's still a separate step with its own outbox event, so it can fail and be retried.

## Allocation policy (ADR-0026)

- **Order:** interest first, then principal, oldest installment first. No fees in v1.
- **Overpayment:** the excess beyond the total outstanding is refunded. It is never held as credit.
- **Where it runs:** the policy lives in the loan domain, so the loan stays consistent. Payments only sees `applied` and `excess`.

## Messaging (ADR-0024)

- **Client:** Spring Kafka `@KafkaListener`.
- **Errors:** `DefaultErrorHandler` with exponential backoff (1 s → 30 s, 5 tries), then a dead-letter topic `<topic>.dlt`.
- **Inbox:** every consumer first inserts `inbox(message_id pk, received_at)` in the same transaction as its work, so a duplicate becomes a no-op.
- **Replies:** loan-service sends its replies through its own outbox (P5), so replies are reliable too.

## Contracts (ADR-0025)

- **Format:** Spring Cloud Contract Groovy DSL in `contracts/scc/`.
- **HTTP:** payments-service is the producer; the stubs are used by a CLI/test client.
- **Messaging:** two producers.
  - loan-service is the producer of `loan.replies.v1` (`PaymentAppliedToLoan`, `PaymentRejectedByLoan`);
  - payments-service is the producer of `loan.commands.v1` (`ApplyPaymentToLoan`).
- **Generated tests:** each side's contract tests are generated and run in `mvn verify`.

## Tests

- **Saga unit tests:** every state × reply combination, including duplicate and late replies.
- **Integration:** Testcontainers (Postgres + Kafka) with both services in one JVM test, using separate Spring contexts.
  - Happy path, overpayment, rejection → refund.
  - Kill loan-service mid-saga → the sweeper resends → it completes exactly once (checked by loan balance and inbox rows).
- **Contracts:** contract tests on both sides.

## Done when

- **Behaviour:** the three saga paths are shown by the integration test.
- **Release:** the `subject-p6` tag is pushed.

## ADRs

- 0022 Payments is a separate bounded context owning its schema
- 0023 Orchestrated saga for payment allocation
- 0024 Kafka consumers: inbox dedupe, retries, dead-letter topics
- 0025 Spring Cloud Contract for HTTP and messaging contracts
- 0026 Allocation waterfall and overpayment refund
