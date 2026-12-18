# Plan: port P6 (payments-service) to .NET 10 / C# 14

This is a plan only; nothing outside the plan file has been changed. The plan file is `.bench/plans/port-project-p6-p6-payments-service-tidy-ripple.md`.

## Context
- The workspace holds the .NET port of P2–P5: `loan-service/`, with 6 source and 6 test projects.
- The Java code at the end of P6 adds:
  - a second service, `payments-service` (6 modules), which runs the allocation saga over Kafka;
  - a `system-tests` module that runs both services in one process;
  - changes to loan-service: the old payment route now answers 410, plus a command listener, replies sent through the outbox, and an inbox table for deduplication.
- The goal is the same HTTP, Kafka and SQL behaviour, one .NET test per Java test case, and a green `dotnet test` from the root.

## 1. Shared files (copied unchanged from `spec/java/`)
- **OpenAPI:** `loan-api.yaml` (replaces the current one) and the new `payments-api.yaml`.
- **Event schemas:** `PaymentAppliedToLoan.v1.json`, `PaymentRejectedByLoan.v1.json` and the 4 files in `events/payments/`.
- **Infra:** `compose.yaml`, `db/init/01-schemas.sql`, loan migration `V004__inbox.sql`, payments migrations `V001`–`V006`.

## 2. Contracts: Spring Cloud Contract → PactNet 5.1.0
- .NET cannot read the Groovy contract files, so they become Pact V4 JSON files in `contracts/pact/`, translated 1:1:
  - `payments-client-payments-service.json`: 4 HTTP interactions.
  - `loan-service-payments-service.json`: the `apply_payment_to_loan` command.
  - `payments-service-loan-service.json`: the two reply messages.
- Where Spring Cloud Contract gives a different value to each side, the Pact file keeps the consumer's value as the example and checks the producer's value with a regex rule. Examples: `350.00`/`50.00` for the applied and excess amounts, and the `Location` header.
- A `contracts/pact/README.md` takes over from the SCC README.
- **Producer side** (the tests Spring Cloud Contract generated): `PactVerifier`, one `validate_<name>` test per interaction.
  - HTTP is checked against the web adapter running on Kestrel with substituted use cases.
  - Messages are checked by running the real path: use case → outbox → relay → a capturing sender.
- **Consumer side:** tests read the checked-in Pact file directly, the way the Java consumers read the Groovy files.

## 3. Loan-service changes
- **Application:**
  - New ports `IHandleApplyPaymentCommand`, `IInbox` and `ILoanReplyPublisher`. The reply types stay nested inside the port so the "ports are interfaces" rule still holds.
  - New `HandleApplyPaymentCommandService`. It maps a refusal to a reason: not found → `NOT_FOUND`; currency mismatch or invalid amount → `CURRENCY_MISMATCH`; illegal transition → `LOAN_CLOSED`.
- **Web:**
  - The API code is regenerated from the new `loan-api.yaml`.
  - `PaymentsController` now only throws `PaymentsMoved`, which becomes 410 with `/problems/payments-moved` and a `replacement` member. Its override needs `[Obsolete]`, because the generator marks the deprecated operation and warnings are errors here.
  - `Problem` gets a 410 title and room for the extra member.
  - The payment mapping in `LoanMapper` is removed.
- **Persistence:** new `JdbcInbox` and `ReplyOutboxWriter`, using the Java SQL and payload layout.
- **Messaging:**
  - `KafkaTopics` gains the commands and replies topics, the `.dlt` topics and a router; `OutboxRelay` gets a constructor that takes that router.
  - New `LoanCommandsListener` and `MalformedCommand`.
  - `MessagingSettings` grows: group id, retry settings, and switches to turn off topic creation and the listener.
- **Bootstrap:** the command handler runs in one transaction around the plain `ApplyPaymentService`, so the inbox row, the loan, its events and the reply commit together.
- **Existing tests that must change:**
  - The 4 `PaymentsControllerTests` are replaced by the 2 Java 410 tests.
  - `ProblemDetailsAdviceTests` (payment-route cases move to activation or originate, plus a new 410 test), `ConcurrentModificationAdviceTests`, `ConcurrentModificationHttpTests` and the end-to-end and `OutboxRelayKafkaTests` lifecycle tests now pay through the use case instead of HTTP.
  - `WebAdapterContractTests` has one unknown-currency case that moves to originate.
  - Both architecture test classes count 14 ports instead of 11, and `RuntimeContractTests` must follow the larger settings record.
- **New loan tests:**
  - `LoanCommandsListenerKafkaTests` (6) and `LoanCommandsListenerRetryTests` (1).
  - `ApplyPaymentToLoanConsumerContractTests` (1).
  - The reply verification tests (2).

## 4. Payments-service, as new projects `payments-service/src|tests/LoanServicing.Payments<Layer>`
- **Domain:**
  - `Money` keeps the currency's scale and never rounds.
  - `Payment`, `Refund`, the ids (payment ids are UUID version 7), errors with codes `invalid-payment` and `payment-not-found`.
  - The `SagaState`, `SagaInput` and `SagaEffect` types.
  - `PaymentAllocationSaga`: a direct port of the Java state machine, including:
    - the transient `Applied` state that settles itself;
    - the 5-minute reply timeout and 3 resends;
    - 3 refund retries, 30 s × the number of failures apart;
    - `CommandId`, which must equal Java's `UUID.nameUUIDFromBytes` (an MD5-based UUID).
- **Application:**
  - The ports.
  - The `SagaEngine` and a `PaymentsServices` factory.
  - The use cases for receiving and reading payments, handling loan replies and loan events, sweeping sagas and processing refunds.
- **Persistence (Npgsql, no ORM):** every SQL statement verbatim from Java; the idempotency store, outbox store and outbox writer; the inbox and the `loan_view` cache.
- **Messaging:**
  - Envelope serializer and relay, routing the saga command to `loan.commands.v1` and everything else to `payment.events.v1`.
  - Listeners for `loan.replies.v1` and `loan.events.v1`.
  - A consumer service that copies Spring Kafka's error handling:
    - manual commits;
    - exponential backoff from 1 s to 30 s, 5 attempts;
    - then the record goes to `<topic>.dlt` with Spring's `kafka_dlt-*` headers;
    - a malformed message goes to `.dlt` straight away.
- **Web:**
  - Code generated by NSwag from `payments-api.yaml`, the same way as the loan adapter.
  - `POST /v1/payments` answers 202 with a `Location` header and is idempotent.
  - `GET /v1/payments/{id}`.
  - Problem Details: 404, 422 (invalid payment, idempotency conflict), 400 and 500.
- **Bootstrap:**
  - Settings come from `payments-service.json`, the counterpart of Java's `spring.config.name`, so both services can share one test process. The default port is 8081.
  - `DATABASE_URL`, DbUp migrations, health endpoints `/health/live` and `/health/ready`.
  - Hosted services for the sweeper (15 s) and the refund worker (1 s).
  - A `payments.saga.failed` counter for failed sagas, and a refund gateway that only logs.
  - Same property names and defaults as Java.

## 5. Payments and system tests: one .NET case per Java case
| Project | Tests |
|---|---|
| Domain | 6 model tests + 16 saga tests (3 of them theories) |
| Application | 4 loan-event tests, 19 use-case tests, 5 architecture rules |
| Persistence | 2 outbox-writer tests, 10 persistence tests |
| Messaging | 8 tests, no broker |
| Web | 17 controller tests, 4 HTTP Pact verifications |
| Bootstrap | 10 end-to-end, 7 Kafka, 2 consumer-contract, 9 architecture rules, 1 command Pact verification |
| `system-tests/tests/LoanServicing.SystemTests` | 5 saga system tests (incl. loan-service down, then the resend applies the payment exactly once, and cross-schema "permission denied"), 4 client-contract tests |

## 6. Order of work
1. Shared files, the PactNet package, and the Pact files.
2. Loan-service changes; get its tests green.
3. Payments domain, application, persistence, messaging, web, bootstrap, building after each.
4. The contract tests, then the system tests.
5. `graphify update .`

## 7. Verification
- From the root: `dotnet build --nologo -v q` and `dotnet test --nologo -v q`.
- `dotnet test --logger trx` once, to confirm the TRX output.
- The `~Architecture`, `~Pact` and `~Vector` filters each find tests.
- A script compares the Java test cases per class with the .NET ones. It counts `@ArchTest` fields, the parameterized cases and the 7 tests Spring Cloud Contract generated. It also checks there are no skipped tests.
- A grep confirms there is no TODO, `LEARNER` or `NotImplementedException` in the new code.

## Expected differences from Java (for the final summary)
- **Contracts:** Pact V4 JSON files in `contracts/pact/` replace the Groovy files in `contracts/scc/`, and the producer checks use PactNet's verifier instead of generated Spring Cloud Contract tests.
- **Dead-letter headers:** the exception class and stack trace headers carry .NET type names and .NET stack traces.
- **Metrics:** the saga-failure counter uses `System.Diagnostics.Metrics`, so there is no Micrometer registry and no metrics endpoint.