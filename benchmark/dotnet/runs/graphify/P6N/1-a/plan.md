# Plan — port P6 (payments-service) to .NET 10 / C# 14

## Context
The workspace holds the .NET port of P2–P5 (`loan-service/`, 6 src + 6 test projects in `LoanServicing.slnx`).
`spec/java/` is the Java code at the end of P6: it adds a second bounded context `payments-service` (6 modules), an
orchestrated allocation saga over Kafka (commands/replies, inbox dedupe, DLT), Spring Cloud Contract contracts,
a `system-tests` module (both services in one JVM), and changes loan-service (old payment route → 410, command
listener, reply outbox, inbox). Goal: reproduce all of that in .NET with identical HTTP/Kafka/SQL behaviour and a
.NET counterpart for every Java test case, keeping `dotnet test` from the root green.

## Shared files (copy unchanged from `spec/java/`)
- `contracts/openapi/loan-api.yaml` (overwrite: payment route deprecated, 410 only, Payment* schemas gone),
  `contracts/openapi/payments-api.yaml`, `contracts/events/loan/PaymentAppliedToLoan.v1.json`,
  `contracts/events/loan/PaymentRejectedByLoan.v1.json`, `contracts/events/payments/*.json` (4).
- `infra/docker/compose.yaml` (overwrite), `infra/docker/db/init/01-schemas.sql`,
  `infra/docker/db/migrations/loan/V004__inbox.sql`, `infra/docker/db/migrations/payments/V001..V006`.
- `curriculum/vectors/money-rounding.json` is unchanged.

## Contracts: Spring Cloud Contract → Pact (ADR-0025, .NET tool = PactNet 5.1.0)
The Groovy DSL cannot be read from .NET, so `contracts/scc/*.groovy` become Pact V4 files in `contracts/pact/`,
hand-translated 1:1 (same names/descriptions, bodies, status, headers; `anyUuid()`/`regex()` → Pact `regex` matching
rules whose example value is SCC's consumer value, e.g. `applied.amount` example `350.00` + rule `[0-9]+\.[0-9]{2}`,
`Location` example `/v1/payments/…4a5c` + uuid regex; `anyNonBlankString` → regex `.*\S.*`), plus `contracts/pact/README.md`
(port of `contracts/scc/README.md`: who produces, who consumes, which test checks):
- `payments-client-payments-service.json` — HTTP: `post_payment_accepted`, `post_payment_negative_amount`,
  `get_payment_completed`, `get_payment_not_found`.
- `loan-service-payments-service.json` — message `apply_payment_to_loan` (`loan.commands.v1`).
- `payments-service-loan-service.json` — messages `payment_applied_to_loan`, `payment_rejected_by_loan` (`loan.replies.v1`).
Producer side = PactNet `PactVerifier` (the SCC generated tests), one `[Fact] validate_<name>` per interaction via
`WithFilter(description)`, classes named `*PactVerificationTests` (stack `contract` filter `~Pact`):
HTTP against the web adapter on Kestrel `127.0.0.1:0` with substituted use cases (port of `PaymentsHttpContractBase`);
messages via `WithMessages(...)` whose scenario runs the real use case → outbox → relay → a capturing `IEventSender`
(port of `CapturingMessaging`/`ContractMessagingConfiguration`, 20 s poll) and returns the captured envelope.
Consumer side reads the checked-in pact file directly, exactly as the Java consumers read the Groovy files
(`ContractFiles` → `PactFiles` helper returning the example body/headers): `LoanRepliesConsumerContractTests`,
`ApplyPaymentToLoanConsumerContractTests`, and `PaymentsClientContractTests` (own stub server serving the example
responses, matched on method, exact path and `Idempotency-Key`).

## Layout and solution
- New projects (all added to `LoanServicing.slnx`, names follow the existing `LoanServicing.Loan<Layer>` pattern):
  `payments-service/src/LoanServicing.Payments{Domain,Application,AdapterWeb,AdapterPersistence,AdapterMessaging,Bootstrap}/`,
  `payments-service/tests/LoanServicing.Payments{Domain,Application,AdapterWeb,AdapterPersistence,AdapterMessaging,Bootstrap}.Tests/`,
  and `system-tests/tests/LoanServicing.SystemTests/` (Java `system-tests` is a test-only module; it references both bootstraps).
- `Directory.Packages.props`: add `PactNet` 5.1.0 (already in the local NuGet cache). Nothing else new.
- `.gitignore` already covers `bin/ obj/ TestResults/`; add `pacts/` only if PactNet writes output there.
- Test projects that use Postgres/Kafka get `AssemblyInfo.cs` with `DisableTestParallelization = true` (as in loan).

## Loan-service changes (P5 → P6)
Domain: none. Application: add `Port/In/IHandleApplyPaymentCommand` (+nested `Command`), `Port/Out/IInbox`,
`Port/Out/ILoanReplyPublisher` (nested `LoanReply`, `PaymentAppliedToLoan`, `PaymentRejectedByLoan`, `Reason` — keep
nested so "ports are interfaces" holds), `Service/HandleApplyPaymentCommandService` (inbox → apply → reply; `DomainException.Match`:
NotFound→NOT_FOUND, CurrencyMismatch/InvalidAmount→CURRENCY_MISMATCH, IllegalTransition→LOAN_CLOSED; ConcurrentModification not caught).
- **Web:** regenerate from the new `loan-api.yaml`; `PaymentsController` throws `PaymentsMoved` (no deps, no idempotency;
  override carries `[Obsolete]` because NSwag marks the deprecated operation, TreatWarningsAsErrors); new `PaymentsMoved.cs`;
  `ProblemDetailsAdvice` maps it to 410 `/problems/payments-moved`, code `payments-moved`, detail = message, extra member
  `replacement: "POST /v1/payments"` after `code`; `Problem` gets `[410]="Gone"` and optional extra members;
  remove `LoanMapper.ToDto(PaymentApplication)`.
- **Persistence:** `JdbcInbox` (`INSERT … ON CONFLICT (message_id) DO NOTHING`, ==1), `ReplyOutboxWriter` (aggregate_type
  `loan`, aggregate_id = loan, event type `loan.PaymentAppliedToLoan.v1`/`loan.PaymentRejectedByLoan.v1`, µs-truncated time,
  payload order as Java), register both in `PersistenceAdapterExtensions`.
- **Messaging:** `KafkaTopics` (+`LoanCommands`, `LoanReplies`, `.dlt` 1 partition, `TopicFor`), `OutboxRelay` router ctor
  (keep single-topic ctor for existing tests), `LoanCommandsListener` (+`MalformedCommand`; any parse failure incl.
  `InvalidAmount`/non-v7 id → malformed; unknown type → warn and ack), `CommandErrorHandling` + consumer service (see runtime above),
  topic creation for events/commands/commands.dlt/replies, `MessagingSettings` gains group id (`loan.messaging.commands.group-id`,
  default `loan-service`), retry (`loan.messaging.retry.*` PT1S/PT30S/5), `spring.kafka.admin.auto-create`,
  `spring.kafka.listener.auto-startup` switches.
- **Bootstrap:** `UseCaseConfiguration` registers `IHandleApplyPaymentCommand` = `tx.Required` around a service built with
  the *plain* `ApplyPaymentService` (one transaction for inbox, loan, events, reply); `LoanSettings` reads the new keys;
  consumer `AutoOffsetReset.Earliest`.
- **Tests to change:** delete the 4 `PaymentsControllerTests` → the 2 Java 410 tests; `ProblemDetailsAdviceTests` (payment-route
  cases move to activation/originate + new 410 test → 17); `ConcurrentModificationAdviceTests` (activation race);
  `LoanServiceEndToEndTests.originate_activate_pay_and_get` (410 then `IApplyPayment` from DI, outstanding 616.70);
  `ConcurrentModificationHttpTests` (3 tests via `IApplyPayment`; inner racing payment on a thread with
  `ExecutionContext.SuppressFlow()` so it does not join the ambient transaction); `OutboxRelayKafkaTests` lifecycle via `IApplyPayment`;
  `WebAdapterContractTests.an_unknown_currency_problem_has_no_detail` → originate; port-count assertions 11 → 14 in both
  architecture test classes; `RuntimeContractTests` for the bigger `MessagingSettings`. `KafkaSupport` gains
  `Consume(topic, predicate, timeout)` and `Send(topic, key, value)`.
- **New loan tests (bootstrap):** `CommandMessages`, `LoanCommandsListenerKafkaTests` (6), `LoanCommandsListenerRetryTests` (1,
  handler substituted to always throw `ConcurrentModification`, exactly 5 calls then DLT), `ApplyPaymentToLoanConsumerContractTests` (1),
  `Contract/{CapturingMessaging, PactFiles, LoanRepliesContractBase}` + `LoanRepliesPactVerificationTests`
  (`validate_payment_applied_to_loan`, `validate_payment_rejected_by_loan`). Bootstrap test csproj links `contracts/pact/*.json`
  and `contracts/events/payments/*.json`.

## Payments-service tests (one .NET case per Java case; `[Theory]` for `@ParameterizedTest`)
- Domain: `PaymentModelTests` (6), `PaymentAllocationSagaTests` (16 methods; 3 theories: 3 reasons, resends 0..2, 2 refund reasons).
- Application: `Testing/Fakes.cs` (MutableClock as `TimeProvider` at 2030-01-10T10:00Z, in-memory repos with version check,
  RecordingPublisher, InMemoryInbox, InMemoryLoanViews, RecordingAlerts, ScriptedRefundGateway, DirectUnitOfWork),
  `Service/UseCaseTestBase`, `LoanEventsTests` (4), `PaymentUseCasesTests` (19), `Architecture/PaymentsArchitectureTests` (5 NetArchTest
  rules incl. "payments never uses loan code" = no dependency on `LoanServicing.Loan`).
- Persistence (Testcontainers Postgres 16, payments migrations via DbUp): `PostgresSupport`, `OutboxWriterTests` (2, JsonSchema.Net
  against `contracts/events/payments`), `PaymentsPersistenceTests` (10; duplicate refund → `PostgresException` 23505 as the
  `DuplicateKeyException` counterpart; FOR UPDATE turn-taking with threads).
- Messaging (no broker): `PaymentsMessagingTests` (8).
- Web: `WebTestSupport` (TestServer, NSubstitute use cases, map store), `PaymentsControllerTests` (17),
  `PaymentsHttpPactVerificationTests` (4, Kestrel + `PaymentsHttpContractBase` stubs).
- Bootstrap: `TestPostgres`, `KafkaSupport` (apache/kafka:3.8.0), `TestDb`, `PaymentsServiceFactory` (WebApplicationFactory, Kestrel,
  messaging and scheduling off by default), `PaymentsServiceEndToEndTests` (10), `PaymentsKafkaTests` (7), `LoanRepliesConsumerContractTests` (2),
  `PaymentsServiceArchitectureTests` (9; Npgsql only in persistence, Confluent.Kafka only in messaging),
  `Contract/{CapturingMessaging, PaymentsCommandContractBase}` + `PaymentsCommandPactVerificationTests` (`validate_apply_payment_to_loan`).
  Each class owning a factory with consumers disposes it at class end (the `@DirtiesContext(AFTER_CLASS)` counterpart).
- System tests: `Platform` (Postgres `loans`/`postgres` with `01-schemas.sql` mounted into `/docker-entrypoint-initdb.d`, Kafka;
  starts each service via its own `WebApplicationFactory` on Kestrel port 0 with `DATABASE_URL` for user `loan`/`payments`,
  migrations from each bootstrap's linked folder, fast intervals as in Java: relay 0.1 s, retry 0.1→0.5 s, sweep 0.5 s, refund 0.3 s),
  `Http`, `PaymentsClient`, `PaymentSagaSystemTests` (5, incl. stop loan-service → forced deadline → resend → restart → applied once,
  and "permission denied" across schemas), `PaymentsClientContractTests` (4).

## Order of work
1. Copy shared files; add PactNet; write the 3 pact files + README.
2. Loan-service changes + fix its stale tests; `dotnet build` and `dotnet test loan-service/...` green.
3. Payments domain → application (+tests) → persistence → messaging → web → bootstrap (+tests), building after each.
4. Loan-side contract tests, then system tests.
5. `graphify update .`

## Verification
- `dotnet build --nologo -v q` (warnings are errors) and `dotnet test --nologo -v q` from the root; then
  `dotnet test --nologo --logger trx` once to confirm TRX output; filters `~Architecture`, `~Pact`, `~Vector` return tests.
- Count check: a script that lists Java test cases (`@Test`, `@ArchTest` fields, parameterized cases, the 7 generated SCC tests)
  per class and compares with .NET `[Fact]`/`[Theory]` cases per class; no `Skip=`.
- Grep for `TODO`, `LEARNER`, `NotImplementedException` in the new code → none.

## Behaviour/tests expected to differ from Java (to report in the summary)
- Contracts are Pact V4 JSON (`contracts/pact/`) instead of the Groovy DSL in `contracts/scc/`; producer checks use PactNet's verifier.
- DLT `kafka_dlt-exception-fqcn`/`-stacktrace` headers carry .NET type names and stack traces.
- The `payments.saga.failed` counter uses `System.Diagnostics.Metrics` (no Micrometer registry or actuator metrics endpoint).

## Payments-service main code (new) — `payments-service/src/LoanServicing.Payments<Layer>/`
Mirror the loan-service .NET style (records, `Match`-style exhaustive switches, `TimeProvider`, `JdbcClient` over
Npgsql, `TransactionTemplate`/`ITransactionRunner`, hosted services, NSwag-generated controller bases). Java → .NET:

- **PaymentsDomain** (no refs): `Error/{DomainException (abstract, Code; Match over InvalidPayment|PaymentNotFound), InvalidPayment "invalid-payment", PaymentNotFound "payment-not-found"}`;
  `Model/{LoanId, Money (scale = currency digits, never rounds, negative/over-precise → InvalidPayment with Java messages, "EUR vs USD"), Payment, PaymentId (UUIDv7), Refund(+Status), RefundId, SagaId (v4), RefundReason, RejectionReason, Saga}`;
  `Saga/{Step, SagaState (sealed record hierarchy, IsFinal), SagaInput, SagaEffect, Transition, PaymentAllocationSaga}`.
  `PaymentAllocationSaga.Handle` = verbatim port of the Java switch incl. auto-Settle of transient `Applied`, constants
  5 min / 3 resends / 3 refund retries / 30 s × failures, `StepOf/AttemptsOf/NameOf/Restore/DueIn`, and
  `CommandId(saga, step)` = Java `UUID.nameUUIDFromBytes` (MD5 v3 of UTF-8 `"<uuid>:APPLY_TO_LOAN"`, version/variant
  bits set, `new Guid(bytes, bigEndian: true)`). Ignored message text `"<Input> does not apply in state <State>"`.
  Currency: reuse the approach of `LoanServicing.LoanDomain/Model/Currency.cs` (copy into PaymentsDomain; contexts share no code).
- **PaymentsApplication** (→ Domain): `Error/ConcurrentModification`; `Port/In/{IGetPayment(+Status,View), IHandleLoanEvent, IHandleLoanReply (Applied|Rejected), IProcessRefunds, IReceivePayment, ISweepSagas}`;
  `Port/Out/{IIdempotencyStore, IInbox, ILoanViews, IOutboxStore, IPaymentMessagePublisher (4 messages), IPaymentRepository, IRefundGateway, IRefundRepository, ISagaAlerts, ISagaRepository, IUnitOfWork}`;
  `Service/{SagaEngine (internal), PaymentsServices (public factory; services internal), ReceivePaymentService, GetPaymentService, HandleLoanReplyService, HandleLoanEventService, SweepSagasService (BATCH 50), ProcessRefundsService}` — algorithms step by step as in Java (inbox first; lockById FOR UPDATE; commandId check; per-saga transaction in sweep/refunds, failures logged and skipped).
- **PaymentsAdapterPersistence** (→ Application, Npgsql): copy `JdbcClient`, `TransactionTemplate`, `ITransactionRunner`, `JsonText` from the loan adapter, then `Rows`, `JdbcPaymentRepository`, `JdbcSagaRepository` (0 rows → ConcurrentModification; Applied → InvalidOperationException), `JdbcRefundRepository`, `JdbcLoanViews` (upsert vs update-only), `JdbcInbox` (`ON CONFLICT DO NOTHING`, ==1), `JdbcIdempotencyStore` (advisory lock, ttl, envelope `{"location","body"}`), `JdbcOutboxStore` (same as loan), `OutboxWriter` (aggregate_type `payment`, aggregate_id = loan id, event type `payments.<Name>.v1`, occurred_at truncated to µs, payload field order as Java), `PersistenceAdapterExtensions.AddPaymentsPersistenceAdapter`. SQL verbatim from Java.
- **PaymentsAdapterMessaging** (→ Application, Confluent.Kafka): `KafkaTopics` (4 topics ×6, `.dlt` ×1, `TopicFor`), `EventEnvelopeSerializer` (source `/payments-service`, schema base `.../events/payments/`, reuse `InstantText`), `IEventSender`/`KafkaEventSender`, `OutboxRelay` (router ctor), `OutboxJanitor`(+service, 7 d, initial delay 1 min), `LoanRepliesListener`, `LoanEventsListener` (type→state map; currency only for LoanOriginated), `MalformedMessage`, `ConsumerErrorHandling` + a shared `KafkaListenerService` (see "Kafka consumer runtime"), `MessagingSettings`, `MessagingAdapterExtensions.AddPaymentsMessagingAdapter`.
- **PaymentsAdapterWeb** (→ Application, NSwag): generate from `contracts/openapi/payments-api.yaml` exactly as the loan web adapter does (`nswag.json`, `CodeGen/Class.liquid`, MSBuild targets). Copy/adapt `ContractFilter`, `ContractPattern`, `RequestBinding`, `JacksonConverters`, `WebJson`, `Problem`, `IdempotentExecution`, `IdempotencyConflict`; add `PaymentsController` (POST → 202 + relative `Location` + body; mapper runs before the idempotency store; scope `"payments|<key>"`, SHA-256 of request JSON), `GetPayment` 200, `PaymentMapper` (non-null members only), `ProblemDetailsAdvice` (404 payment-not-found, 422 invalid-payment, 422 idempotency-conflict, 400 validation, 500 internal-error; ConcurrentModification → 500 as in Java), `WebAdapterExtensions.AddPaymentsWebAdapter/UsePaymentsWebAdapter`.
- **Kafka consumer runtime** (the .NET stand-in for `@KafkaListener` + `DefaultErrorHandler` +
  `DeadLetterPublishingRecoverer`): one `BackgroundService` per listener id (`loan-replies`, `loan-events`; on the loan
  side `loan-commands`), Confluent consumer with group id from settings, `AutoOffsetReset.Earliest`,
  `EnableAutoCommit=false`, commit after a record is handled or dead-lettered. On an exception: retry the same record
  in-process with exponential backoff (initial, ×2, capped at max) for `attempts-1` retries; then produce the record
  (same key/value, partition chosen by Kafka) to `<topic>.dlt` with Spring's `kafka_dlt-original-topic/-partition/
  -offset/-timestamp/-timestamp-type/-consumer-group`, `kafka_dlt-exception-fqcn/-cause-fqcn/-message/-stacktrace`
  headers. `MalformedMessage`/`MalformedCommand` go to the DLT at once. Topics (with `.dlt`) are created at start-up
  via the admin client like the existing `OutboxRelayService.EnsureTopic`. Duplicated per service (contexts share no code,
  as in Java). Off when `*.messaging.enabled=false`.
- **PaymentsBootstrap** (Web SDK, Exe): `PaymentsServiceApplication` (`Create(args)`; loads `payments-service.json` instead of `appsettings.json`, the analogue of `spring.config.name`; default port 8081), `ListenPort`, `DatabaseUrl` (same translation as loan; default `Host=localhost;Port=5432;Database=loans;Username=payments;Password=payments`), `DatabaseMigrations` (DbUp over linked `infra/docker/db/migrations/payments/*.sql`), `HealthEndpoints` (`/health`, `/health/live`, `/health/ready`, body contains `UP`), `PaymentsSettings` (keys and defaults: `payments.idempotency.ttl` PT24H, `payments.messaging.enabled` true, `payments.messaging.group-id` payments-service, `payments.messaging.retry.{initial-interval PT1S,max-interval PT30S,attempts 5}`, `payments.outbox.relay.interval` PT0.5S, `payments.outbox.janitor.interval` PT1H, `payments.sagas.scheduling.enabled` true, `payments.sagas.sweep-interval` PT15S, `payments.sagas.refund-interval` PT1S, `KAFKA_BOOTSTRAP_SERVERS`), `SagaSchedulers` (two BackgroundServices, fixed delay, log-and-continue), `TransactionBoundary : IUnitOfWork`, `UseCaseConfiguration.AddPaymentsUseCases` (each use case wrapped in `tx.Required`), `UtcClock`, `Alert/MeterSagaAlerts` (`System.Diagnostics.Metrics` counter `payments.saga.failed` tag `step`, ERROR log text verbatim), `Refund/LoggingRefundGateway`.
