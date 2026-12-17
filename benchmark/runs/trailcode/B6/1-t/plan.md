I haven't changed any files yet. The full plan is in `C:\Users\tmititelu\.claude\plans\implement-project-p6-p6-payments-service-velvety-boot.md`; here is the short version.

## Plan: P6 payments-service

**Build**
- Add six `payments-service/payments-*` modules (domain, application, adapter-web, adapter-persistence, adapter-messaging, bootstrap), shaped like loan-service, plus a `system-tests` module.
- Import the Spring Cloud release-train BOM for Boot 3.3 and add the Spring Cloud Contract Maven plugin.
- The root pom already pins Testcontainers 1.21.4 ahead of Boot's BOM; that stays.
- Both bootstrap modules get `<classifier>exec</classifier>` on the Boot repackage step, so `system-tests` can use their plain jars as test dependencies.

**loan-service**
- **Inbox:** new migration `V004__inbox.sql`, plus `JdbcInbox` and `JdbcOutboxStore.append`.
- **Command consumer:** a listener on `loan.commands.v1` calls the existing `ApplyPayment` port (ADR-0010 forbids a new loan port). Inbox insert, payment and reply happen in one transaction.
  - On a domain error, that transaction rolls back and a second one records the inbox row and a rejection reply.
  - Reasons: not found → NOT_FOUND; illegal transition → LOAN_CLOSED; currency mismatch or invalid amount → CURRENCY_MISMATCH.
  - `ConcurrentModification` is rethrown so Kafka retries it.
- **Replies:** they go through loan's existing outbox. The relay routes the two reply types to `loan.replies.v1` and everything else to `loan.events.v1`.
- **Errors:** `DefaultErrorHandler` with exponential backoff (1 s → 30 s, 5 tries), then `<topic>.dlt`.
- **Old endpoint:** `POST /v1/loans/{id}/payments` becomes a deprecated operation in `loan-api.yaml` that answers 410 with a Problem Details body pointing to `/v1/payments`.
- **Schema:** loan tables move into a `loan` schema; payments gets its own `payments` schema and DB user on the same server.

**Existing tests that must change** (the 410 change forces it):
- `LoansControllerTest.paymentReturnsAllocation`
- the two 422 cases in `ProblemDetailsAdviceTest`, re-pointed at `POST /v1/loans` with a mocked originate
- the payment steps in `LoanServiceEndToEndTest`

**payments-service**
- **Domain:** a sealed `SagaState` (Received, AwaitingLoan, Applied, RefundPending, Completed, Refunded, Failed). `PaymentAllocationSaga.handle` is one exhaustive switch over it.
  - A full application completes the saga; an overpayment refunds the excess and then completes; a rejection refunds the whole amount and ends Refunded.
  - A 5-minute timeout resends the command with the same commandId, at most 3 times, then Failed plus an alert metric.
  - Duplicate and late replies are ignored, except that a late reply after Failed is honoured (see decisions below).
- **HTTP:** contract-first `payments-api.yaml` with `POST /v1/payments` (202, Idempotency-Key) and `GET /v1/payments/{id}`.
- **Persistence:** tables `payments`, `payment_sagas` (the spec's columns plus `command_id`, the amounts and the reasons), `refunds`, `outbox`, `inbox` and `loan_view`.
- **Messaging:**
  - The outbox stores full envelopes. The command's envelope id is the commandId, so a resend is deduplicated by loan's inbox.
  - Listeners on `loan.replies.v1` and `loan.events.v1` (the latter only fills `loan_view`) use the inbox and the same error handler.
- **Scheduled jobs:** the saga sweeper and a refund worker (`LoggingRefundGateway`, the fake). Each refund has a fixed id derived from the saga id, so retries don't issue it twice.
- **Config:** payments uses `spring.config.name=payments`, so its file doesn't clash with loan's `application.yml` when both run in one JVM.

**Message schemas**
- Reply and command schemas go under `contracts/messages/`, not `contracts/events/loan`. The existing `EventEnvelopeSchemaTest` checks that folder holds exactly one schema per loan event, so adding files there would break it.
- Payment events go under `contracts/events/payment/`.

**Contracts (`contracts/scc/`)**
- **Producer tests:** `payments-http` (MockMvc), `payments-messaging` (`ApplyPaymentToLoan`) and `loan-messaging` (`PaymentAppliedToLoan`, `PaymentRejectedByLoan`). The messaging tests capture what the real relay sends through a mock Kafka producer.
- **Consumer tests** live in `system-tests`: Stub Runner over the producers' generated stubs, with the Kafka stub trigger, plus an HTTP stub client test.

**Tests**
- Saga unit tests: every state × every input, plus duplicate, late and wrong-commandId replies.
- Architecture tests: `PaymentsArchitectureTest` and a bootstrap-level equivalent.
- Persistence and messaging tests on Testcontainers.
- `PaymentSagaIntegrationTest`, with both services as separate Spring contexts in one JVM:
  - happy path
  - overpayment
  - rejection → refund
  - loan-service stopped and restarted: the sweeper resends, and the payment is applied exactly once (checked by loan balance, a single inbox row and a single PaymentApplied row)

**Verification:** run `mvn -q -B test`, then `mvn -q -B verify` for the generated contract tests.

**Before committing**
- Save the non-obvious choices as trail learnings and run `trail check`.
- I'll create the `subject-p6` tag but push it only after you confirm.

**Decisions for you to check**
- **Late reply after Failed:** the ADRs don't say what happens when the loan applies a payment after the saga has given up. I chose to honour the reply rather than leave the money stuck.
- **Invalid amount → CURRENCY_MISMATCH:** loan-service turns a currency mismatch into "invalid amount" when no exchange rate exists. Since payments-service already rejects non-positive amounts, I map it to CURRENCY_MISMATCH.
- **Unverified Spring Cloud Contract details:** some details of the consumer-side setup are from memory, since the jars aren't in the local Maven repository yet. I'll confirm them once the dependencies download:
  - the `stubs://` repository layout
  - backing off Spring Cloud Contract's own Kafka configuration

📝 Used Bench's learning on connecting adapters in bootstrap: payments copies that bridge pattern, and I skipped direct calls between adapters, which that learning had already ruled out.

🌱 trail saved ~2,870 tokens this turn (2 calls)