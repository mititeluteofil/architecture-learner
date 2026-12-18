# Port P6 (payments-service) to .NET 10 / C# 14

## Context
The workspace holds the .NET port of P2–P5 (`loan-service`, 12 projects in `LoanServicing.slnx`). P6 (`spec/java`) adds a second
bounded context, `payments-service` (6 modules), an orchestrated allocation saga over Kafka (commands/replies, inbox dedupe,
retries + DLT), Spring Cloud Contract tests, a `system-tests` module, and changes loan-service: `POST /v1/loans/{id}/payments`
becomes 410, loan-service consumes `loan.commands.v1` and replies on `loan.replies.v1` through its outbox. Goal: same behaviour,
contracts, SQL, topics, env vars and a 1:1 test counterpart for every Java test, green under plain `dotnet test`.

Conventions to keep (from the existing port): Java camelCase test names → snake_case `[Fact]`s; `TimeProvider` for `Clock`;
`JdbcClient`/`TransactionTemplate` (AsyncLocal ambient tx) over Npgsql; DbUp `DatabaseMigrations`; `*Settings` reading Spring
keys + env form; `Problem`/`ContractFilter`/`RequestBinding`/`JacksonConverters` emulating Spring MVC; NSwag-generated
controller bases from the OpenAPI file at build time; `AssemblyInfo.cs` disabling parallelization in container test projects;
`WebApplicationFactory` + Kestrel port 0 for bootstrap tests; `Match(...)` methods for exhaustive "sealed" switches.

## 1. Shared files (copy byte-identical from `spec/java/`)
- `contracts/openapi/loan-api.yaml` (overwrite), `contracts/openapi/payments-api.yaml`
- `contracts/events/loan/PaymentAppliedToLoan.v1.json`, `PaymentRejectedByLoan.v1.json`; `contracts/events/payments/*.json` (4)
- `contracts/scc/**` (README + 7 `.groovy`)
- `infra/docker/compose.yaml` (overwrite), `infra/docker/db/init/01-schemas.sql`, `migrations/loan/V004__inbox.sql`,
  `migrations/payments/V001..V006*.sql`
- Check: `diff -r contracts spec/java/contracts && diff -r infra spec/java/infra && diff -r curriculum spec/java/curriculum`.
- `Directory.Packages.props`: add `PactNet 5.1.0`, `Microsoft.Extensions.Logging.Abstractions 10.0.x` (slf4j-api analogue).

## 2. loan-service changes (P5 → P6)
**Application** (`LoanServicing.LoanApplication`)
- `Port/In/IHandleApplyPaymentCommand.cs` (+ nested `Command(Guid CommandId, Guid SagaId, PaymentId, LoanId, Money)`).
- `Port/Out/IInbox.cs` (`bool FirstTime(Guid)`), `Port/Out/ILoanReplyPublisher.cs` with nested abstract record `LoanReply`
  (+ `Match`), `PaymentAppliedToLoan`, `PaymentRejectedByLoan`, enum `Reason { LOAN_CLOSED, CURRENCY_MISMATCH, NOT_FOUND }`.
- `Service/HandleApplyPaymentCommandService.cs`: inbox → `IApplyPayment.Execute` → applied reply; `catch (DomainException)` →
  rejected reply with reason via `DomainException.Match` (NotFound→NOT_FOUND, CurrencyMismatch/InvalidAmount→CURRENCY_MISMATCH,
  IllegalTransition→LOAN_CLOSED). `ConcurrentModification` propagates.

**Persistence**: `JdbcInbox.cs` (`INSERT … ON CONFLICT DO NOTHING` = 1), `ReplyOutboxWriter.cs` (same `outbox` table,
aggregate `loan`, type `loan.<Name>.v1`, payload via `Utf8JsonWriter`/`JsonText.Writer`, `paymentId` = `PaymentId.Value`,
amounts via `DecimalText`/plain string, occurred_at truncated to µs); register both in `PersistenceAdapterExtensions`.

**Messaging**
- `KafkaTopics`: add `LoanCommands`, `LoanReplies`, `DeadLetterSuffix=".dlt"`, topic specs (6 partitions; DLT 1), `TopicFor(eventType)`
  (the two reply types → replies, else events).
- `OutboxRelay`: router `Func<OutboxMessage,string>` ctor + the existing single-topic ctor.
- New `LoanCommandsListener` (parse only; unknown type → warn+ignore; unparsable → `MalformedCommand`), `MalformedCommand`,
  `CommandErrorHandling` (Spring `DefaultErrorHandler` semantics: deliveries = `attempts`, delays initial·2ⁿ capped at max,
  `MalformedCommand` not retried, then publish key+value unchanged to `<topic>.dlt` with Spring-style `kafka_dlt-*` headers,
  then commit), `KafkaListenerService` (BackgroundService: Confluent consumer, group id, `AutoOffsetReset.Earliest`,
  manual commit after success/DLT; waits for topics).
- Replace topic creation in `OutboxRelayService` with one `TopicCreator` creating events, commands, commands.dlt, replies before
  relay/listener start (`TopicAlreadyExists` ignored).
- `MessagingSettings`: add `CommandsGroupId`, `RetryInitialInterval/MaxInterval/Attempts`, `ListenersEnabled`, `CreateTopics`
  (the last two stand in for `spring.kafka.listener.auto-startup` / `spring.kafka.admin.auto-create`, used by contract tests).

**Web**: `PaymentsController` overrides the regenerated `ApplyPayment(Guid loanId, string? key)` and throws `PaymentsMoved`
(`[Obsolete]`/`#pragma` for CS0672 since the operation is `deprecated`). `ProblemDetailsAdvice` maps it to 410
`/problems/payments-moved`, code `payments-moved`, extra member `replacement: "POST /v1/payments"` → extend `Problem` with ordered
extension members and title `[410]="Gone"`. Make sure `ContractFilter` (no body param) and key binding accept the bare POST.
Remove `LoanMapper.ToDto(PaymentApplication)` (DTOs no longer generated).

**Bootstrap**: wire `IHandleApplyPaymentCommand` = tx.Required(new HandleApplyPaymentCommandService(inbox, **plain**
ApplyPaymentService, replies)); `LoanSettings` new keys `loan.messaging.commands.group-id` (loan-service),
`loan.messaging.retry.initial-interval` (PT1S) / `max-interval` (PT30S) / `attempts` (5). Env form = upper, `.`→`_`, drop `-`.

**Loan tests to change/add** (re-port bodies from the Java files):
- Web: `PaymentsControllerTests` → `the_old_payment_route_is_410_gone_with_problem_details`, `it_is_gone_without_a_key_or_a_body_too`;
  `ProblemDetailsAdviceTests` add `the_removed_payment_route_is_410_with_a_pointer_to_payments_service` and re-port cases that used
  the payment route; `ConcurrentModificationAdviceTests` payment case → `an_activation_that_loses_the_race_is_409`;
  `WebTestSupport`/`WebAdapterContractTests` (.NET-only) move off the payment route.
- Arch tests: port counts 11 → 14 (`the_port_rules_cover_all_fourteen_ports`).
- Bootstrap: re-port `ConcurrentModificationHttpTests` (3 Java cases incl. `the_old_payment_route_is_410_and_changes_nothing`),
  `LoanServiceEndToEndTests.originate_activate_pay_and_get` and `OutboxRelayKafkaTests` (pay through the use case), `AtomicityTests`
  as in Java. New: `CommandMessages.cs`, `LoanCommandsListenerKafkaTests` (6), `LoanCommandsListenerRetryTests` (1, NSubstitute
  handler throwing `ConcurrentModification`, 5 calls then DLT), `ApplyPaymentToLoanConsumerContractTests` (1),
  `Contract/LoanRepliesContractTests` (the 2 generated SCC tests: `validate_payment_applied_to_loan`, `validate_payment_rejected_by_loan`),
  `Contract/{ContractFiles,CapturingMessaging}.cs`. `KafkaSupport` gains `Send(topic,key,value)` and topic-parameterised `Consume`.

## 3. payments-service (new, `payments-service/src|tests`, namespaces `LoanServicing.Payments*`)
| Project | Contents (1:1 with Java) |
|---|---|
| `PaymentsDomain` | `Error/{DomainException(+Match),InvalidPayment,PaymentNotFound}`; `Model/{LoanId,Money,Payment,PaymentId(v7 via Guid.CreateVersion7),Refund(+Status),RefundId,RefundReason,RejectionReason,Saga,SagaId}`; `Saga/{SagaState (abstract record + Match, IsFinal),SagaInput,SagaEffect,Step,Transition,PaymentAllocationSaga}`; private copies of `Currency`, `ExactDecimal`, `DecimalText` (payments must not reference loan code). `CommandId` = Java `UUID.nameUUIDFromBytes`: MD5 of UTF-8 `"{saga}:{STEP}"`, set version 3 / IETF variant, `new Guid(bytes, bigEndian: true)`. Enum `ToString` names must stay `APPLY_TO_LOAN` etc. (stored in DB). |
| `PaymentsApplication` | ports In (`IGetPayment`+`Status`+`View`, `IHandleLoanEvent`, `IHandleLoanReply`+`Reply/Applied/Rejected`, `IProcessRefunds`, `IReceivePayment`, `ISweepSagas`), Out (`IIdempotencyStore`, `IInbox`, `ILoanViews`, `IOutboxStore`, `IPaymentMessagePublisher`+4 messages, `IPaymentRepository`, `IRefundGateway`, `IRefundRepository`, `ISagaAlerts`, `ISagaRepository`, `IUnitOfWork`), `Error/ConcurrentModification`, services incl. internal `SagaEngine` and public `PaymentsServices` factory; logging via `ILogger<T>` (NullLogger default). |
| `PaymentsAdapterPersistence` | copies of `JdbcClient`, `TransactionTemplate`, `ITransactionRunner`, `JsonText`, `JdbcOutboxStore`, `JdbcIdempotencyStore`; plus `JdbcPaymentRepository`, `JdbcRefundRepository`, `JdbcSagaRepository` (FOR UPDATE, version lock), `JdbcLoanViews` (char(3) trim), `JdbcInbox`, `OutboxWriter` (aggregate `payment`, key = loan id), `Rows`, `PersistenceAdapterExtensions`. |
| `PaymentsAdapterMessaging` | copies of `EventEnvelopeSerializer` (source `/payments-service`, schema base `…/events/payments/`), `IEventSender`, `KafkaEventSender`, `OutboxRelay(+Service)`, `OutboxJanitor(+Service)`, `InstantText`, `KafkaListenerService`, `ConsumerErrorHandling`; `KafkaTopics` (4 topics + replies.dlt, loan.events.dlt; `TopicFor`), `LoanEventsListener` (`STATE_AFTER` map), `LoanRepliesListener`, `MalformedMessage`, `MessagingSettings`, `MessagingAdapterExtensions`. |
| `PaymentsAdapterWeb` | NSwag over `payments-api.yaml` (copy `nswag.json`, `CodeGen/Class.liquid`, csproj targets); copies of `Problem`, `ContractFilter`, `ContractPattern`, `RequestBinding`, `JacksonConverters`, `WebJson`; `IdempotentExecution` (null key → run directly; scope `payments`), `IdempotencyConflict`, `PaymentMapper`, `PaymentsController` (202 + Location), `ProblemDetailsAdvice` (404 payment-not-found, 422 invalid-payment, 422 idempotency-conflict, 400 validation, 500), `WebAdapterExtensions`. |
| `PaymentsBootstrap` | `PaymentsServiceApplication` (`Create(args)`; PORT default **8081**; settings file `payments-service.json`, not `appsettings.json`, so both services can share one test output like Java's `payments-service.yml`), `DatabaseUrl`, `DatabaseMigrations` (`migrations/payments` linked from infra), `HealthEndpoints`, `PaymentsSettings` (`payments.messaging.enabled`, `payments.sagas.scheduling.enabled`, `payments.sagas.sweep-interval` PT15S, `refund-interval` PT1S, `payments.outbox.relay.interval` PT0.5S, `janitor.interval` PT1H, `payments.idempotency.ttl` PT24H, `payments.messaging.group-id` payments-service, `payments.messaging.retry.*`), `TransactionBoundary : IUnitOfWork`, `UseCaseConfiguration`, `SagaSchedulers` (two hosted fixed-delay loops), `Alert/MeterSagaAlerts` (`System.Diagnostics.Metrics` counter `payments.saga.failed`, tag `step`, plus error log), `Refund/LoggingRefundGateway`, `UtcClock`. Default conn string: Database=loans; Username=payments; Password=payments. |

**Payments tests** (one .NET case per Java case; counts in brackets):
- `PaymentsDomain.Tests`: `PaymentModelTests` [6], `PaymentAllocationSagaTests` [18, parameterised one → `[Theory]`+`MemberData`],
  plus a .NET-only golden check that `CommandId` equals Java's `nameUUIDFromBytes` value.
- `PaymentsApplication.Tests`: `Architecture/PaymentsArchitectureTests` [5] (NetArchTest; "no Spring" → no `Microsoft.AspNetCore`,
  `Microsoft.Extensions.DependencyInjection/Hosting/Configuration`, Npgsql, Confluent; `paymentsNeverUsesLoanCode` → no
  `LoanServicing.Loan*` namespaces), `Service/PaymentUseCasesTests` [19], `Service/LoanEventsTests` [4], `UseCaseTestBase`,
  `Testing/Fakes.cs`.
- `PaymentsAdapterPersistence.Tests`: `PaymentsPersistenceTests` [10], `OutboxWriterTests` [2] (JsonSchema.Net over
  `contracts/events/payments`), `PostgresSupport`.
- `PaymentsAdapterMessaging.Tests`: `PaymentsMessagingTests` [8].
- `PaymentsAdapterWeb.Tests`: `PaymentsControllerTests` [17], `WebTestSupport`, `PaymentsHttpContractTests` [4 generated SCC tests:
  `validate_get_payment_completed`, `validate_get_payment_not_found`, `validate_post_payment_accepted`,
  `validate_post_payment_negative_amount`] with the stubs of `PaymentsHttpContractBase`.
- `PaymentsBootstrap.Tests`: `PaymentsServiceArchitectureTests` [9 + .NET "rules can fail / see all projects"],
  `PaymentsServiceEndToEndTests` [10], `PaymentsKafkaTests` [7], `LoanRepliesConsumerContractTests` [2],
  `Contract/PaymentsCommandContractTests` [1 generated: `validate_apply_payment_to_loan`], `Contract/{ContractFiles,CapturingMessaging}`,
  `KafkaSupport`, `TestDb`/`TestPostgres`, `PaymentsServiceFactory` (Java has no payments `DatabaseUrl` test; none added).

## 4. system-tests → `system-tests/tests/LoanServicing.SystemTests/` (test-only module, refs both bootstraps)
- `Platform.cs`: Testcontainers Postgres 16 (`postgres/postgres`, db `loans`, `01-schemas.sql` mapped into
  `/docker-entrypoint-initdb.d/`) + Kafka 3.8; start/stop each service via `XxxServiceApplication.Create([...])` + `StartAsync`
  on port 0, with users `loan`/`payments`, fast intervals as in Java; `Count`/`Update` helpers per DB user.
- `PaymentSagaSystemTests` [5] (incl. stopping loan-service mid-saga, forcing the deadline by SQL, exactly-once by balance + inbox
  rows; payments user cannot read loan tables), `Http.cs`, `PaymentsClient.cs`, `PaymentsClientContractTests` [4].

## 5. Contracts: Spring Cloud Contract → PactNet (ADR-0025 mapping)
- The Groovy files stay the single source. `ContractFiles.cs` (test code) parses the DSL subset they use (`name`, `label`,
  `input.triggeredBy`, `outputMessage{sentTo, body}`, `request{method,url,headers,body}`, `response{status,headers,body}`, maps,
  `$(anyUuid())`, `$(regex())`, `$(consumer(),producer())`, `$(anyNonBlankString())`, `contentType applicationJson()`) and
  builds PactNet V4 HTTP or message interactions: literal → exact, dynamic → `Match.Regex(consumerExample, producerRegex)`,
  content types → regex `application/json.*` / `application/problem\+json.*`. A tiny regex-example generator supplies examples
  for regex-only values (asserted to match).
- Producer ("generated") tests: write a pact per contract via PactNet, then `PactVerifier`: HTTP against the web adapter on
  Kestrel port 0 with NSubstitute use cases; messages via `WithMessages` whose scenario runs the trigger (real use case + DB +
  outbox + relay into `CapturingMessaging`) and returns the captured envelope.
- Consumer tests (`ApplyPaymentToLoanConsumerContractTests`, `LoanRepliesConsumerContractTests`, `PaymentsClientContractTests`):
  PactNet consumer side (`VerifyAsync` for messages, mock server for HTTP) feeding the contract example to the real code.
- One copy of `ContractFiles.cs` per service (as Java); PaymentsAdapterWeb.Tests and SystemTests link the payments copy.
  Pact files go to `bin/.../pacts` (git-ignored).

## 6. Solution & misc
- Add 13 projects to `LoanServicing.slnx` (6 src + 6 tests + SystemTests); each csproj mirrors its loan sibling
  (`InternalsVisibleTo`, linked contracts/migrations, `<Using Include="Xunit"/>`).
- `.gitignore` already covers bin/obj/TestResults; add `pacts/` if written outside bin.
- After adding files: `graphify update .`.

## Verification
1. `dotnet build --nologo -v q` (warnings are errors).
2. `dotnet test --nologo -v q` from root (Docker running), then `dotnet test --nologo --logger trx`.
3. Filters: `--filter FullyQualifiedName~Architecture`, `~Vector`, `~Contract`, `~SystemTests`.
4. Test-count audit: script comparing Java `@Test/@ArchTest` names (camel→snake) plus generated SCC tests to .NET test names
   per class; every Java case must map; no `Skip`.
5. `diff -r` of contracts/infra/curriculum vs `spec/java`; `grep -rn "LEARNER\|TODO\|NotImplementedException"` finds nothing.

## Expected deviations to report at the end
- Spring Cloud Contract → PactNet: Groovy contracts are parsed by test code into Pact interactions; generated-test names kept as
  `validate_<contract>`; consumer stub server replaced by Pact mock server.
- Kafka retries happen in-process (sleep between deliveries) instead of Spring's seek-and-redeliver; observable effect (5 handler
  calls, then DLT with the original key/value) is the same.
- Micrometer counter → `System.Diagnostics.Metrics` counter of the same name/tag; no actuator metrics endpoint (none in Java either).
- `payments-service.yml` → `payments-service.json`.
