# Implementation plan: P6 `payments-service`

Nothing has been edited yet. `loan-service` already has the ADR-0026 allocation waterfall, the `ApplyPayment` port and the outbox relay. P6 therefore adds Kafka consumers to `loan-service`, builds the new service, and adds the contracts and tests.

## Steps

### 1. `loan-service`
- **410 endpoint:**
  - Edit `contracts/openapi/loan-api.yaml` first, then `PaymentsController`, `ProblemDetailsAdvice` and `LoanMapper`.
  - `POST /v1/loans/{id}/payments` returns 410 with `/problems/payments-moved`, pointing to `POST /v1/payments`.
- **Application:**
  - Add the in-port `HandleApplyPaymentCommand` and its service: inbox, then apply, then reply.
  - Add the out-ports `Inbox` and `LoanReplyPublisher`.
- **Persistence:** add `JdbcInbox`, `ReplyOutboxWriter` and migration `loan/V004__inbox.sql`.
- **Messaging:**
  - Add `LoanCommandsListener`, the retry and dead-letter handler, and the new topics.
  - `OutboxRelay` gets a second constructor for topic routing. The existing one stays because tests use it.

### 2. Contracts and infrastructure
- **API:** `contracts/openapi/payments-api.yaml` defines `POST /v1/payments` (202 with `Location`) and `GET /v1/payments/{paymentId}`.
- **Message schemas:** JSON Schemas for `ApplyPaymentToLoan`, `PaymentAppliedToLoan`, `PaymentRejectedByLoan`, `RefundRequested`, `PaymentCompleted` and `PaymentRefunded`.
- **Service contracts:** Groovy contracts in `contracts/scc/`.
- **Database:**
  - Migrations in `infra/docker/db/migrations/payments/` cover payments and refunds, sagas, outbox, inbox, idempotency and `loan_view`.
  - An init script creates the `loan` and `payments` schemas, each owned by its own user. `compose.yaml` mounts it.

### 3. `payments-service/`
Six modules with the same shape as `loan-service`, and no dependency on loan modules. `PaymentAllocationSaga` is one exhaustive switch over the sealed `SagaState`:

| State | Input | Result |
|---|---|---|
| Received | start | AwaitingLoan; send command |
| AwaitingLoan | applied, no excess | Applied → Completed; `PaymentCompleted` |
| AwaitingLoan | applied, with excess | Applied → RefundPending; `RefundRequested` |
| AwaitingLoan | rejected | RefundPending for the full amount; `RefundRequested` |
| AwaitingLoan | 5 min timeout | Resend with the same `commandId`; after 3 resends → Failed and alert |
| RefundPending | refund succeeds | Completed (excess) or Refunded (full amount); `PaymentCompleted` or `PaymentRefunded` |
| RefundPending | refund fails | Retry up to 3 times, then Failed and alert |
| Anything else | duplicate or late reply | No change; logged |

### 4. Build
- Register the new modules in the root `pom.xml`, and add Spring Cloud Contract 4.1.6, the line for Boot 3.3.
- Both bootstrap modules build their executable jar with an `exec` classifier, so tests can depend on the plain jar.
- Add a root module, `system-tests`, for the two-service test, so neither service depends on the other.

### 5. Tests
**Existing tests that must change**, only because the old endpoint now returns 410:
- `PaymentsControllerTest`
- `ProblemDetailsAdviceTest`
- `ConcurrentModificationAdviceTest`
- `ConcurrentModificationHttpTest`
- `LoanServiceEndToEndTest`
- `OutboxRelayKafkaTest`

**New tests:**
- Saga unit tests for every state × input, including duplicate and late replies.
- Use-case, persistence, web and architecture tests for payments.
- Listener tests on real Kafka, including the dead-letter topic.
- Contract tests on both sides.
- `system-tests`, with one Postgres, one Kafka and two Spring contexts:
  - happy path, overpayment, and rejection → refund;
  - stop `loan-service` mid-saga, wait for the resend, restart it, and check the payment applied exactly once (loan balance and inbox rows);
  - the `payments` user cannot read loan tables.

## Main risks
- **Lost rejection replies:** calling the existing transactional `ApplyPayment` bean from the consumer would roll back the reply when the loan rejects. The handler therefore runs the plain service inside a single transaction.
- **Resends:** a resend gets a new envelope id, so the loan inbox dedupes on `commandId`. That id is derived from the saga id and step, so `payment_sagas` keeps exactly the spec's columns.
- **Contracts over Kafka:** Spring Cloud Contract 4.1 has no Kafka support, so the tests supply their own sender and receiver. Stubs are read from `contracts/scc`, because stub jars would create a module cycle and break `mvn test`.

## Where the spec is silent
- **Late replies:** a reply that arrives after `Failed` is logged and does not reopen the saga. The loan may have been credited by then, so someone has to follow up on the alert.
- **Draft or paid-in-full loans:** they are rejected as `LOAN_CLOSED`, the closest of the three allowed reasons.
- **`loan_view`:** it is only a cache and never decides a payment.
- **`GET /v1/payments/{paymentId}`:** I added it because the POST is asynchronous and callers need to see the result.

## Verification
1. After step 1: `mvn -q -B -pl loan-service/loan-bootstrap -am verify`
2. After step 3: `mvn -q -B test`
3. At the end: `mvn -q -B verify` from the root. Docker is running, and Maven Central is reachable for the new dependencies.
4. Manual check: start compose and both apps, then originate, activate and pay. `GET` should show `COMPLETED`, and the old endpoint should return 410.
5. Run `graphify update .` and confirm `spec/` is untouched.

I won't commit or push the `subject-p6` tag unless you ask. The plan is also saved at `C:\Users\mtoma\.claude\plans\implement-project-p6-p6-payments-service-clever-crystal.md`.