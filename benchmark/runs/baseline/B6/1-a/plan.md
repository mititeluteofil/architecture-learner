# Plan: P6 `payments-service`

I've built the plan from the P6 plan, ADRs 0022–0026 and the current loan-service code; nothing is edited yet. The full version is in `C:\Users\emarcu\.claude\plans\implement-project-p6-p6-payments-service-polished-matsumoto.md`.

## Things you should know before approving

- **Existing tests have to change.** Removing `POST /v1/loans/{id}/payments` breaks about a dozen loan-service tests. That includes `PaymentsControllerTest`, `IdempotencyTest`, `ProblemDetailsTest`, `LoanServiceEndToEndTest`, `ConcurrentModificationHttpTest`, `AtomicityTest` and `OutboxRelayKafkaTest`. The plan keeps what each case checks but points it at another endpoint, or applies payments in-process through the `ApplyPayment` bean. This goes beyond "don't modify tests", but the spec forces it.
- **The 410 stays in the OpenAPI contract.** The old endpoint stays in `loan-api.yaml`, marked deprecated, with a single `410` response (`code` = `payments-moved`).
- **Saga states.** `Received` and `Applied` are entered and left in the same transaction, so they are never stored. `Received` moves to `AwaitingLoan` as soon as the command is written. `Applied` moves to `Completed`, or to `RefundPending` when there is excess.
- **Resends reuse the command id.** The sweeper resends with the same `commandId`, and loan-service dedupes on that id (a resend has a new envelope id).
- **Errors the reply can't express.** The reply's 3-value reason enum has no slot for `InvalidAmount` or a date-before-activation error. Those go to the dead-letter topic, and the saga ends `Failed` with an alert.
- **Refunds.** A refund is a `refunds` table row plus a scheduled worker that calls the logging `RefundGateway`. It publishes its own `payment.RefundIssued.v1` event. Payments-service never consumes its own topic.
- **Outbox topics.** Loan's outbox gets a `topic` column, because replies must go to `loan.replies.v1`. `Outbox.Message` keeps its old 6-argument constructor, so the existing tests still compile.
- **Payments config is `payments.yml`.** Both services run in one test JVM, and two `application.yml` files would collide on the classpath.
- **Jar classifier.** Both bootstraps repackage with the `exec` classifier, so `loan-bootstrap` can be a test dependency of `payments-bootstrap`.
- **Schemas and users.** Loan tables stay in `public`; moving them is P7's init-script work. Payments uses the `payments` schema. In tests it runs as a separate `payments_user`, and one test shows that user cannot read `loans`.

## Steps

1. **Build:** add the 6 payments modules, the Spring Cloud BOM 2023.0.3 and `spring-cloud-contract-maven-plugin` 4.1.4. Testcontainers stays at 1.21.4.
2. **Contracts:**
   - new `payments-api.yaml`, and the 410 change in `loan-api.yaml`;
   - JSON Schemas under `contracts/{commands,replies}/loan/` and `contracts/events/payment/`;
   - Spring Cloud Contract Groovy files under `contracts/scc/dev.architecturelearner.loanservicing/{payments-service,loan-service}/`.
3. **Migrations:** loan `V004__inbox` and `V005__outbox_topic`; payments `V001`–`V007` (payments, payment_sagas, refunds, outbox, inbox, idempotency, loan_view).
4. **loan-service:**
   - `ApplyPaymentCommandListener`: inbox row, `ApplyPayment` and the reply in one transaction; a domain rejection writes the rejection reply in a second transaction;
   - `JdbcInbox`, an outbox reply writer, routing by topic, the error handler with backoff and dead-letter topic, the 410 controller and Problem Details mapping, and the Kafka consumer config.
5. **payments-service:**
   - domain: `PaymentAllocationSaga`, one exhaustive switch over the sealed `SagaState`;
   - application ports and services;
   - adapters for web (contract-first, idempotency), persistence (JdbcClient) and messaging (outbox relay, reply and loan-event listeners, sweeper, refund worker);
   - bootstrap wiring.
6. **Tests:**
   - a saga state × input matrix, including duplicate and late replies;
   - persistence tests, schema validation and ArchUnit rules;
   - generated contract tests on both sides, plus consumer tests using the stubs;
   - `PaymentAllocationSystemTest`, with both services in one JVM against Postgres and Kafka containers. It covers the happy path, an overpayment refund, a rejection refund, and a loan-service kill followed by a resend that completes exactly once.

## Verification

- `mvn -q -B test`, then `mvn -q -B verify` so the generated contract tests run and the `exec` classifier is checked. Docker must be running.
- The `subject-p6` tag gets pushed only after you confirm.

The riskiest part is how Stub Runner reads stubs straight from the `contracts/scc` folder (`stubs://file://` with `generateStubs=true`). If that layout doesn't resolve, the folder structure under `contracts/scc` will need adjusting.