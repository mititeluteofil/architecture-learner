# Plan: port P6 (payments-service) to .NET 10

## Context

- **Starting point:** the workspace holds the .NET port of loan-service at the end of P5.
- **What P6 adds (`spec/java/`):**
  - a second bounded context, **payments-service**, with its own schema, an orchestrated allocation saga, an inbox, DLTs and an outbox;
  - **changes to loan-service:**
    - a command listener on `loan.commands.v1` that replies on `loan.replies.v1` through the outbox;
    - an inbox;
    - `POST /v1/loans/{id}/payments` now always answers 410;
    - migrations V004 and V005.
  - **contract tests** on both sides.
- **Goal:** one solution (`LoanServicing.slnx`) where `dotnet build` and `dotnet test` stay green from the root, with behaviour identical to the Java code.
- **Already decided, not revisited:** the PLAN and ADRs 0022–0026. Java tools map to the stack pack: xUnit, FluentAssertions, NetArchTest, Confluent.Kafka, DbUp, Testcontainers, NSwag, and **PactNet** in place of Spring Cloud Contract. ADR-0025 itself says "if a second stack is ever added, migrate to Pact".

## 0. Shared inputs (copy verbatim from `spec/java/`)

**Contracts**
- `contracts/commands/loan/ApplyPaymentToLoan.v1.json`
- `contracts/replies/loan/PaymentAppliedToLoan.v1.json`
- `contracts/replies/loan/PaymentRejectedByLoan.v1.json`
- `contracts/events/payment/{PaymentCompleted,PaymentRefunded,RefundIssued}.v1.json`
- `contracts/openapi/payments-api.yaml`
- `contracts/openapi/loan-api.yaml` (replace it):
  - the payments operation becomes deprecated, with only a 410 Problem response;
  - the `PaymentRequest`, `PaymentResponse` and `AllocationResponse` schemas are removed.

**Migrations**
- `infra/docker/db/migrations/loan/V004__inbox.sql`
- `infra/docker/db/migrations/loan/V005__outbox_topic.sql` (adds the `topic` column, default `loan.events.v1`)
- `infra/docker/db/migrations/payments/V001…V007`: payments, payment_sagas, refunds, outbox with topic and message_key, inbox, idempotency_keys, loan_view

**New contract files: `contracts/pact/*.json`**
- These are Pact V4 files, translated by hand from the 7 Groovy contracts. They are the single source of truth, as the Groovy files were.
- Translation rules:
  - consumer values become the example values;
  - `producer(regex(...))` becomes regex matchers;
  - `bodyMatchers` become matching rules.
- The files:
  - `payments-api-client-payments-service.json`: HTTP, with `shouldAcceptPayment`, `shouldRejectNonPositiveAmount`, `shouldReturn404ForUnknownPayment`, `shouldReturnPayment`.
  - `loan-service-payments-service.json`: message `applyPaymentToLoan`; the provider state / description is `paymentReceived()`.
  - `payments-service-loan-service.json`: messages `paymentAppliedToLoan` and `paymentRejectedByLoan`.
- The Groovy files are not copied, because nothing in .NET can run them.

**`Directory.Packages.props`:** add
- `PactNet` 5.1.0 (verified on nuget.org);
- `Microsoft.Extensions.Logging.Abstractions` 10.0.x. It plays the role of slf4j in the payments application layer (see the architecture rules in step 2).

## 1. loan-service changes (domain and application are unchanged)

**Messaging, `src/LoanService.Adapter.Messaging`**
- Add a ProjectReference to `LoanService.Application`.
- `KafkaTopics`: add `LoanCommands`, `LoanReplies`, `DeadLetterSuffix = ".dlt"`, `LoanCommandsDlt`.
- `KafkaTopicsInitializer`: create 4 topics with 6 partitions each: events, commands, replies, commands.dlt.
- `IOutbox.Message`: add `Topic`, defaulting to `loan.events.v1`.
- `OutboxRelay`: send to `message.Topic`.
- `EventEnvelopeSerializer`:
  - `SchemaBase` becomes `https://architecturelearner.dev/contracts/`;
  - `DataSchema(eventType, topic)` becomes `<base><topic.Split('.')[1]>/<ctx>/<Name>.json`.
- New `IInbox` (`bool FirstDelivery(Guid)`).
- New `IReplyOutbox` (`void Append(Guid loanId, string type, string dataJson)`).
- New `MalformedMessageException`.
- New `ApplyPaymentCommandListener`, ported from the Java listener:
  - Parsing:
    - it reads `data` only;
    - missing or invalid fields, and `InvalidAmount`, throw `MalformedMessageException`;
    - a loan id that is not v7 is rejected with NOT_FOUND and the use case is not called.
  - Handling:
    - Transaction 1: `inbox.FirstDelivery(commandId)`, then `IApplyPayment.Handle`, then append `loan.PaymentAppliedToLoan.v1`.
    - On `DomainException`, transaction 1 rolls back and a reject runs in transaction 2. The reason mapping is `LoanNotFound`→NOT_FOUND, `CurrencyMismatch`→CURRENCY_MISMATCH, `IllegalTransition`→LOAN_CLOSED, and `InvalidAmount`→Malformed.
    - Reply JSON fields, in this order: commandId, sagaId, paymentId, loanId, applied/excess or reason. Amounts are written with a plain scale, e.g. `80.00`.
- New `KafkaConsumerErrorHandler`, replacing Spring's `DefaultErrorHandler`:
  - `Backoff` is [1s, 3s, 9s, 27s], with a constant max of 30 s.
  - Non-retryable errors are `MalformedMessageException`, `ArgumentException` and `DomainException`. They go to the DLT at once.
  - Other errors go to the DLT once the retries are used up.
  - The DLT record goes to the **same partition** of `<topic>.dlt`, with the key and value unchanged.
  - `static DeadLetterTopic(topic)`.
- New `KafkaListenerService` (a BackgroundService), playing the role of `@KafkaListener`. It is a Confluent consumer with:
  - group `Loan:Kafka:Commands:Group`, default `loan-service`;
  - `AutoOffsetReset=Earliest` and `EnableAutoCommit=false`;
  - one record at a time: handle, with retry or DLT through the error handler, then commit.
- Register all of this in `AddLoanMessaging`. Bootstrap supplies `IInbox`, `IReplyOutbox` and `IApplyPayment`.

**Persistence, `src/LoanService.Adapter.Persistence`**
- New `JdbcInbox(LoanDatabase, TimeProvider)`:
  - calls `RequireActive("Writing to the inbox")`;
  - runs `INSERT … ON CONFLICT (message_id) DO NOTHING`;
  - returns whether exactly one row was inserted.
- `JdbcOutbox.Row` gets `Topic`, and the lock query selects `topic`.
- `OutboxWriter`:
  - add `EventsTopic` and `RepliesTopic`;
  - insert the `topic` column;
  - new `AppendReply(loanId, type, dataJson)`, which calls `RequireActive("Writing a reply to the outbox")`.

**Web, `src/LoanService.Adapter.Web`**
- New `PaymentsMoved` exception: `Code = "payments-moved"`, `PaymentsEndpoint = "POST /v1/payments"`, and the message copied from Java.
- `PaymentsController`: always throws `PaymentsMoved`. Its generated signature becomes `ApplyPaymentAsync(Guid loanId)`.
- `ProblemDetailsAdvice`: maps `PaymentsMoved` to 410, type `/problems/payments-moved`, title "Payments moved", with the `paymentsEndpoint` extension.
- `LoanDtoMapper`: remove the payment mappings.
- `WebAdapterServiceCollectionExtensions`: update the registrations.

**Bootstrap, `src/LoanService.Bootstrap`**
- `LoanServiceConfiguration`:
  - the bridge maps `Topic`;
  - register `JdbcInbox` as `IInbox`, and `OutboxWriter.AppendReply` as `IReplyOutbox`.
- The listener's transaction is `ITransactionOperations`. The use case's own `InTransaction` call joins it.

**Loan tests, updated to match the Java at the end of P6** (the task requires this, which overrides the CLAUDE.md "don't modify tests" rule)
- Web tests:
  - `PaymentsControllerTest` is rewritten as the 2 tests for 410.
  - `ProblemDetailsTest` and `IdempotencyTest` are re-targeted to `POST /v1/loans`, as in the Java.
- Bootstrap tests:
  - `LoanServiceEndToEndTest`: 410, and outstanding stays 1200.00.
  - `AtomicityTest`: replays activation.
  - `ConcurrentModificationHttpTest`: races two delinquency runs; `version` = 3.
  - `ApiClient`: `Pay` runs the in-process `IApplyPayment`, and there is a new `RunDelinquency`.
  - `OutboxRelayKafkaTest`: in-process pay; 5000.00 gives 1239.32 applied and 3760.68 excess.
- Messaging tests: `FakeOutbox`, `OutboxRelayTest` and `EventEnvelopeSerializerTest` get the topic and the new schema base.
- Persistence tests: `PostgresFixture.Clean` also truncates `inbox`, and the csproj copies `contracts/replies/loan/*.json`.

**New loan tests**
- In `LoanService.Adapter.Messaging.Tests`:
  - `ApplyPaymentCommandListenerTest` (7 tests);
  - `DataSchemaPerTopicTest` (2);
  - `KafkaConsumerConfigurationTest` (4; the DLT is checked with an NSubstitute `IProducer`).
- In `LoanService.Adapter.Persistence.Tests`: `JdbcInboxTest` (4) and `ReplyOutboxTest` (3).
- In `LoanService.Bootstrap.Tests`:
  - `CommandDeadLetterTest`;
  - `Contract/KafkaContractMessaging` (mark / receive / send helpers);
  - `Contract/LoanMessagingContractTest`, the provider side: PactVerifier `WithMessages` over `payments-service-loan-service.json`. The scenarios `paymentApplied()` and `paymentForUnknownLoan()` call the listener and `relay.Poll()`, then read the envelope from `loan.replies.v1`.
  - `Contract/ApplyPaymentCommandStubTest`, the consumer side: PactNet message consumer for `applyPaymentToLoan`. Its verify callback produces the example to `loan.commands.v1` and waits for the reply row `loan.PaymentRejectedByLoan.v1:NOT_FOUND`.

## 2. payments-service projects

Each is added to the slnx. Namespace `LoanServicing.PaymentsService.<Layer>`, assembly `PaymentsService.<Layer>`. The csproj shape copies the loan projects.

| Project | Contents (Java → .NET) |
|---|---|
| `src/PaymentsService.Domain` | **Error:** `PaymentsException` (abstract, `Code`), `InvalidPayment`, `PaymentNotFound`. **Model:** its own `Currency` (copied from `LoanService.Domain/Model/Currency.cs`, because payments must not reference loan), `Money` (pseudo-currency digits clamp to 0; no rounding: more decimals throw unless they are zeros; `ToString` gives `"100.00 EUR"`), `Payment`, `PaymentId` (`Guid.CreateVersion7()`), `RejectionReason`. **Saga:** `SagaPolicy`, `SagaInput` / `SagaAction` / `SagaState` as abstract records with sealed subtypes and `StateName` / `Step`, `Transition` (value equality over the action list; `Ignored` singleton), `PaymentAllocationSaga` (mutable state, same transition table, ignored inputs keep the same state instance; `RefundIdOf` = Java `nameUUIDFromBytes`, MD5 v3, byte-identical) |
| `src/PaymentsService.Application` | `Error/ConcurrentModification`. **`Port/In`:** `IGetPayment`, `IHandleLoanReply`, `IIssueRequestedRefunds`, `IReceivePayment`, `ISweepTimedOutSagas`, `ITrackLoan`, with nested records. **`Port/Out`:** `IIdempotencyStore`, `IInbox`, `ILoanViews`, `IPaymentMessages`, `IPaymentRepository`, `IRefundGateway`, `IRefundRequests`, `ISagaAlerts`, `ISagaRepository`. **`Service/*`:** with `SagaActions` internal and `Batch` 50 / 20. Clock = `TimeProvider`; logging = `ILogger<T>` |
| `src/PaymentsService.Adapter.Web` | NSwag generation from `payments-api.yaml` (copy the loan csproj target and `nswag.json`). `PaymentsController` (202 + `Location` built from the request base URL + `/v1/payments/{id}`), `PaymentDtoMapper` (the state → status / applied / refunded / reason table), `ProblemDetailsAdvice` (404 payment-not-found, 422 invalid-amount, 422 idempotency-conflict, 400 validation), `IdempotentRequests`, `IdempotencyConflict`, `WebJsonConfiguration` (adapted from the loan adapter) |
| `src/PaymentsService.Adapter.Persistence` | `PaymentsDatabase` (a copy of `LoanDatabase`: ambient transaction, join and `RequireActive`), `PaymentsMigrations` (DbUp; journal `payments.schemaversions`; its own advisory-lock key), `JdbcPaymentRepository`, `JdbcSagaRepository` (state ↔ column table, optimistic version, `LockTimedOut … FOR UPDATE OF s SKIP LOCKED`), `JdbcRefundRequests`, `JdbcInbox`, `JdbcLoanViews` (COALESCE upsert), `JdbcIdempotencyStore`, `JdbcOutbox` (with topic and message_key), `PaymentOutboxWriter` (4 message types; key = loan id; `clock_timestamp()`). The SQL is verbatim from the Java. `numeric(19,4)` values are normalised through `Money` |
| `src/PaymentsService.Adapter.Messaging` | `KafkaTopics` (6 topics: payment.events, loan.commands, loan.replies, loan.events, and the two consumed `.dlt`), the topic initializer, `IOutbox`, `ITransactionOperations`, `EnvelopeSerializer` (source `/payments-service`, dataschema per topic, ISO_INSTANT time), `OutboxRelay` (sends to `Topic` with `Key`), `OutboxJanitor`, `LoanEventsListener`, `LoanRepliesListener`, `MalformedMessageException`, `KafkaConsumerErrorHandler` and listener services (group `Payments:Kafka:Group`, default `payments-service`; non-retryable: Malformed and `ArgumentException`), `SagaScheduler` (sweep every 30 s, refunds every 5 s; fixed-delay services like `OutboxSchedulers.cs`), `AddPaymentsMessaging` |
| `src/PaymentsService.Bootstrap` (Web SDK) | `Program` (an explicit `Main` in a namespaced class, so it does not clash with loan's global `Program` in the system test), `PaymentsServiceApplication.Build(args)`, `PaymentsServiceConfiguration` (`TransactionalUseCases`: GetPayment read-only REPEATABLE READ, the others READ COMMITTED; `SagaPolicy` from `Payments:Saga:Timeout` / `MaxResends`), `DatabaseUrl` (a copy of loan's, plus a mapping from query `currentSchema` to Npgsql `Search Path`), `HealthEndpoints` (copy), `LoggingRefundGateway`, `MeterSagaAlerts` (`System.Diagnostics.Metrics` counter `payments.saga.failed`, logs an ERROR "ALERT …"). **Config:** `payments.json` and `payments.Local.json`, playing the role of `spring.config.name=payments`. The builder drops the default appsettings sources, because loan's `appsettings.json` sits in the same test bin. Files are copied to the output |

**Test projects**

| Project | Contents |
|---|---|
| `tests/PaymentsService.Domain.Tests` | `MoneyTest`, `PaymentTest`, `PaymentAllocationSagaTest` (35-row `[MemberData]` matrix and all path, duplicate and timeout tests) |
| `tests/PaymentsService.Application.Testing` | `FakeRefundGateway`, the `InMemory*` fakes (IdempotencyStore, Inbox, LoanViews, PaymentRepository, RefundRequests, SagaRepository), `MutableClock` (start-instant constructor), `RecordingPaymentMessages`, `RecordingSagaAlerts` |
| `tests/PaymentsService.Application.Tests` | `Service/Fixtures` and `PaymentServicesTest` (18 tests); `Architecture/PaymentsArchitectureTest` (7 rules, see below) |
| `tests/PaymentsService.Adapter.Web.Tests` | `WebTestHost` (TestServer and substitutes), `PaymentsControllerTest` (16 tests). `Contract/PaymentsHttpContractTest`, the provider side: Kestrel on 127.0.0.1:0, substitutes configured as in `PaymentsHttpContractBase`, `PactVerifier` over the committed pact, and a custom header `Host: localhost` so `Location` matches the regex. `Contract/PaymentsApiStubClientTest`, the consumer side: PactNet mock server with the same 4 interactions and an `HttpClient` asserting them, then the generated pact's interactions are compared with the committed file |
| `tests/PaymentsService.Adapter.Persistence.Tests` | `PostgresFixture` (creates schema `payments` and migrates with the real files), `PaymentsPersistenceTest` (11), `PaymentSchemasTest` (3, JsonSchema.Net; the csproj copies the payments migrations and `contracts/{commands,replies,events/payment}`) |
| `tests/PaymentsService.Adapter.Messaging.Tests` | `EnvelopeSerializerTest`, `KafkaConsumerConfigurationTest`, `LoanEventsListenerTest`, `LoanRepliesListenerTest` |
| `tests/PaymentsService.Bootstrap.Tests` (references `LoanService.Bootstrap` as well, as the Java does) | `TestInfrastructure` (pg16 + kafka 3.8.0; creates role `payments_user`, schema `payments` and search_path; migrates loan; builds both database URLs). `TestInfrastructureStartup`, a hosting startup that applies only when ApplicationName = `PaymentsService.Bootstrap`: payments URL, Kafka, migrations, schedulers idle for 1 h. `PaymentAllocationSystemTest`: both apps through `Build(args)` on Kestrel port 0; the 4 ordered scenarios with the same args (timeout 4 s, resends 6, 0.2 s relays), including stopping and restarting loan-service. `PaymentsBootstrapArchitectureTest` (6 rules over `LoanService.*` + `PaymentsService.*`). `RuntimeContractTest`, `SchemaOwnershipTest`, `Contract/PaymentsMessagingContractTest` (provider, `paymentReceived()`), `Contract/LoanRepliesStubTest` (consumer: verify callback produces the example reply and waits for COMPLETED, or REFUND_PENDING/REFUNDED) |

**`PaymentsArchitectureTest` (NetArchTest)**
1. Domain depends only on `System` and itself.
2. Application does not depend on `Adapter`.
3. Adapter slices do not depend on each other.
4. Domain and Application use no `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore`, or `Microsoft.Extensions` **except `Microsoft.Extensions.Logging`** (the slf4j equivalent).
5. Only persistence uses `System.Data` or `Npgsql`.
6. Top-level types in `Port.In` / `Port.Out` are interfaces.
7. Nothing in `LoanServicing.PaymentsService` depends on `LoanServicing.LoanService`.

**Reuse.** The patterns are copied, not referenced, to keep the contexts independent (ADR-0022):
- `LoanDatabase.cs`, `LoanMigrations.cs`, `OutboxSchedulers.cs`, `OutboxRelay.IsRetriable`, `EventEnvelopeSerializer.IsoInstant`, `DatabaseUrl.cs`, `HealthEndpoints.cs`, `IdempotentRequests.cs`;
- the test hosting pattern in `tests/LoanService.Bootstrap.Tests/TestInfrastructureStartup.cs`.

## 3. Order of work
1. Copy the contracts and migrations; add the packages.
2. Loan changes and their tests; run `dotnet test` (P2–P5 green, plus the new loan tests).
3. Payments Domain → Application (+Testing) → Persistence → Messaging → Web → Bootstrap, each with its tests.
4. Write the Pact files, then the contract tests on both sides; then the system test.

## Verification
- `dotnet build` at the root: 0 warnings, because warnings are errors.
- `dotnet test` at the root, with Docker (Rancher) running. All projects must pass, including the Testcontainers suites.
- Focused runs:
  - `dotnet test tests/PaymentsService.Bootstrap.Tests --filter PaymentAllocationSystemTest` (the three saga paths plus the kill/resend path);
  - `--filter Architecture`;
  - `--filter Contract`.
- Check that `git status` shows no files changed by the test runs: the pacts are written only under `bin/`.

## Known differences to report
- **Contracts:** Spring Cloud Contract becomes PactNet with committed pact files translated from the Groovy. The consumer tests use the PactNet mock server or message examples, not the stub runner.
- **Kafka errors:** Spring `DefaultErrorHandler`/`DeadLetterPublishingRecoverer` becomes a hand-written retry-then-DLT loop with the same backoff, same-partition DLT and the same non-retryable set. Spring's `kafka_dlt-*` headers are not reproduced.
- **Metrics:** Micrometer becomes `System.Diagnostics.Metrics` (same counter name).
- **Migrations:** Flyway becomes DbUp, with journal `schemaversions`.
- **Config:** `spring.config.name=payments` becomes `payments.json`.
- **Database URL:** the JDBC `currentSchema` becomes Npgsql `Search Path`.
- **Logging:** the payments application layer logs through `Microsoft.Extensions.Logging.Abstractions`; the architecture rule has a stated exception for it.
- **`Location` host:** the HTTP contract's `Location` needs `Host: localhost` in the provider verification, because the test does not use MockMvc.
