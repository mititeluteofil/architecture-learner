# Plan: port P6 (payments-service + allocation saga) to .NET 10 / C# 14

## Context
The workspace holds the .NET port of P2–P5 (loan-service only). P6 adds a second bounded context, `payments-service`.
It receives payments over HTTP and runs an orchestrated `PaymentAllocationSaga` with loan-service over Kafka
(command, then reply, then refund compensation). Consumers use an inbox to drop duplicates, failed messages go to a
dead-letter topic, and contract tests check both sides. P6 also changes loan-service:
- a command consumer, with replies sent through the outbox;
- the loan tables move to schema `loan`;
- `POST /v1/loans/{id}/payments` now answers 410.

The behaviour to match is `spec/java/` (main code and tests). The decisions are in `spec/p6-payments-service/PLAN.md` and ADRs 0022–0026. The tooling comes from `spec/stack/`.

Learnings to honour (`.trail/learnings/`):
- abstract record with a private ctor, nested sealed records, and a trailing `UnreachableException` arm;
- `TimeProvider` with an overridden `LocalTimeZone`;
- NSwag Partial controllers;
- the `traceId` is stripped from problem details;
- `PORT` is read from configuration;
- an `AsyncLocal` transaction, with `SuppressFlow` in the SKIP LOCKED tests;
- jsonb reorders keys, so compare as JSON;
- the DbUp journal table is `schemaversions`;
- migrate once per test run;
- write C# with the Write tool, not bash heredocs.

## Cross-cutting decisions (closest .NET equivalents)
| Java | .NET |
|---|---|
| Spring Cloud Contract (Groovy) | **PactNet 5.1.0** (the stack pack's `contract` tool). The pact files are committed in `contracts/pact/` in place of `contracts/scc/`. All contract tests sit in a `.Pact` namespace, so `FullyQualifiedName~Pact` (verify.yaml) selects them. |
| `@KafkaListener` + `DefaultErrorHandler` + DLT | A hand-written Confluent consumer loop (`KafkaConsumerLoop`) run by a Host `BackgroundService` on a dedicated thread. On failure it retries in process with backoff of 1, 2, 4, 8 and 16 s (5 retries, 30 s cap). `MalformedMessageException` is never retried. When retries run out it produces to `<topic>.dlt` with the same key and value plus `kafka_dlt-*` headers, then commits the offset. Offsets are committed by hand (`EnableAutoCommit=false`, earliest). |
| `spring.config.name=payments` | The payments Host loads `payments.json`, not `appsettings.json`. This avoids an output clash when system-tests reference both hosts. Its entry class is `LoanServicing.Payments.Host.PaymentsServiceApplication` with an explicit `Main`, so it does not clash with loan's global `Program`. |
| Hikari `schema` + Flyway `schemas` | The Npgsql connection string gets `Search Path=<schema>`, from config `Loan:Database:Schema`=`loan` and `Payments:Database:Schema`=`payments`. `DatabaseMigrator.Migrate(cs, folder, schema?)` creates the schema if it is missing and journals to `<schema>.schemaversions`. Adapter tests migrate without a schema, into `public`, as the Java adapter tests do. |
| Micrometer counter | `System.Diagnostics.Metrics` counter `payments.saga.failed`. |
| `UUID.nameUUIDFromBytes` | A hand-written MD5 v3 UUID in `Refund.IdFor`. |
| ISO `PT5M` config | `Payments:Saga:Timeout` parses either a TimeSpan or ISO 8601 (`XmlConvert.ToTimeSpan`). |

Packages to add to `Directory.Packages.props`: `PactNet` 5.1.0. Everything else is already pinned: Npgsql, dbup-postgresql, Confluent.Kafka, Testcontainers.*, JsonSchema.Net, NSubstitute, NetArchTest, Mvc.Testing.

## Step 1: shared contracts and infra (copy from `spec/java/`)
- `contracts/openapi/loan-api.yaml`: replace with the Java version. `applyPayment` becomes deprecated, answers 410 `Gone`, and `ProblemDetail` gains `alternate`.
- Add `contracts/openapi/payments-api.yaml`, `contracts/messages/*.v1.json` (3 files) and `contracts/events/payment/*.v1.json` (4 files).
- Add `infra/docker/db/migrations/loan/V004__inbox.sql`, `infra/docker/db/migrations/payments/V001__payments.sql` and `V002__messaging.sql`, and `infra/docker/db/init/01-payments-role.sql`. Update `infra/docker/compose.yaml` to mount `./db/init` and fix the header comment.

## Step 2: loan-service P6 delta
**Persistence** (`loan-service/src/LoanServicing.Loans.Adapter.Persistence`)
- `PostgresInbox(PgClient, TimeProvider)`. `FirstDelivery(Guid)` runs `INSERT INTO inbox ... ON CONFLICT DO NOTHING` and returns true when it inserted a row. Register it in `PersistenceServiceCollectionExtensions`.
- `PostgresOutboxStore.Append(id, aggregateType, aggregateId, eventType, payloadJson, headersJson, occurredAt)` uses the same INSERT as `OutboxWriter`.
- `DatabaseMigrator.Migrate(cs, folder, string? schema = null)` gets the schema handling described above.

**Messaging** (`LoanServicing.Loans.Adapter.Messaging`)
- `KafkaTopics` gains:
  - `LoanCommandsName`, `LoanRepliesName`;
  - `All()`: events, commands and replies with 6 partitions, plus `loan.commands.v1.dlt` with 1;
  - `DeadLetter(t)` and `TopicFor(eventType)`.
- `OutboxRelay` sends to `KafkaTopics.TopicFor(message.EventType)`.
- `EventEnvelopeSerializer.DataSchema` gets a reply branch: `contracts/messages/<Name>.v1.json`.
- New files, ported from `spec/java/loan-service/loan-adapter-messaging/.../messaging/`:
  - `Envelope`, `MalformedMessageException`, `ApplyPaymentToLoanMessage`, `LoanReplies` (types and the `Reason` enum, JSON key order as in Java), `ICommandInbox`, `IReplyOutbox`.
  - `ITransactionRunner`, because messaging may not reference Persistence (arch test).
  - `KafkaErrorHandling`: `BackOffIntervals()`, `IsRetryable(Exception)`, constants.
  - `KafkaConsumerLoop`.
  - `LoanCommandListener` with `OnCommand(ConsumeResult)` and `internal Handle(msg)`. Transaction 1 is inbox plus apply plus the applied reply. A `ConcurrentModification` is rethrown. Any other `DomainException` leads to transaction 2: inbox plus the rejected reply.
- Parse-error mapping: `FormatException` or `ArgumentException` on the loan id becomes `LoanNotFound`; on the amount or currency it becomes `InvalidAmount("Unusable amount ...")`. `ReasonOf` is an exhaustive switch.
- `AddLoanMessaging` registers the listener.

**Web** (`LoanServicing.Loans.Adapter.Web`)
- `PaymentEndpointGone` (`Alternate = "/v1/payments"`). `LoansController.ApplyPaymentAsync` always throws it and the `IApplyPayment` dependency goes away; the signature follows the regenerated NSwag interface.
- `ProblemDetailsExceptionHandler` maps it to 410, `/problems/gone`, "Endpoint removed", code `gone`, extension `alternate`.

**Host** (`LoanServicing.Loans.Host`)
- `Bridges.cs`: `ICommandInbox` maps to `PostgresInbox`. `IReplyOutbox` maps to `store.Append(Guid.NewGuid(), "Loan", ...)` with the clock time. `ITransactionRunner` maps to `TransactionTemplate`.
- `LoanCommandConsumer : BackgroundService` subscribes to `loan.commands.v1` with group `loan-service`. It is gated by `Loan:Consumer:Enabled` (default true).
- `OutboxScheduler.EnsureTopic` creates `KafkaTopics.All()`.
- `Program.cs` applies `Search Path=loan` and migrates with schema `loan`. `appsettings.json` gets the new keys.

**Loan tests**, changed and new (the Java tests changed in P6, so this edit is in scope):
- `LoansControllerTest`: `PaymentReturnsAllocation` becomes `PaymentEndpointIsGoneAndPointsToPaymentsService`.
- `ProblemDetailsAdviceTest`: currencyMismatch and invalidAmount are now triggered through originate.
- `LoanServiceEndToEndTest`: the pay step expects 410 with `alternate` and `code`.
- `LoanServiceFactory`: migrate with schema `loan`, add `Search Path`, and set `Loan:Consumer:Enabled=false`.
- New `PostgresInboxTest` (3 tests, ported from JdbcInboxTest).
- New `LoanCommandListenerTest` (9) and `ReplyRoutingAndErrorHandlingTest` (4).
- New `Pact/LoanRepliesPactProviderTest`, the provider side of `paymentAppliedToLoan` and `paymentRejectedByLoan`. It does what `LoanMessagingBase` does: the real listener, then `InMemoryOutbox`, then `OutboxRelay` into a recording producer. It returns the envelope with `kafka_topic` and `kafka_messageKey` metadata.

## Step 3: payments-service (new; same shape as loan)
Projects live under `payments-service/src/` and `payments-service/tests/`, namespace `LoanServicing.Payments.*`. Add every project to `LoanServicing.slnx`.

- **Domain**:
  - `Error/`: `DomainException` with a private protected ctor, plus the 5 sealed subclasses with their exact codes and messages.
  - `Model/`: the id records (no v7 check), `Currency` (copied table), `Money` (normalise, InvalidPayment rules, `Minus`, `IsZero`, `IsPositive`), `Payment`, `Refund` (with `IdFor` and `Pending`), `LoanView`, and the enums `RefundCause`, `RefundStatus`, `RejectionReason`, keeping UPPER_SNAKE names for wire and DB values.
  - `Event/`: `PaymentEvent` and its 4 records.
  - `Saga/`: `SagaState`, `SagaInput`, `SagaEffect` (closed records), `Transition`, `SagaPolicy`, and `PaymentAllocationSaga` (record, exhaustive switch, transition table exactly as in the Java code).
- **Application**:
  - `Port/In`: `IGetPayment`, `IReceivePayment`, `IHandleLoanReply` (Reply, Applied, Rejected), `IIssueRefunds`, `ISweepSagas`, `IRecordLoanEvent`.
  - `Port/Out`: `IPaymentRepository`, `ISagaRepository`, `IRefundRepository`, `IRefundGateway`, `ISagaAlerts`, `ISagaMessages`, `ILoanViewRepository`, `IUnitOfWork` (Func and Action overloads).
  - `View/PaymentView`.
  - `Service/`: the 6 services plus an internal `SagaCoordinator` and `TimeProviderExtensions`.
  - The request hash is SHA-256 lowercase hex over `loanId|plainAmount|CUR|yyyy-MM-dd`, using invariant culture. Sweep compares with `ReferenceEquals`.
- **Adapter.Persistence**:
  - `PgClient` and `TransactionTemplate`, copied from loan; payments may not reference loan.
  - `PostgresPaymentRepository` (23505 becomes `DuplicateIdempotencyKey`), `PostgresSagaRepository` (join with payments, optimistic `version`), `PostgresRefundRepository`, `PostgresLoanViewRepository`, `PostgresInbox`.
  - `PostgresOutbox` with `Append`, `RelayBatch` (FOR UPDATE SKIP LOCKED, stop on failure, attempts+1) and `DeletePublishedBefore`.
  - `OutboxWriter : ISagaMessages`, using a µs-truncated monotonic clock and the `IEnvelopeBuilder` port.
  - `DatabaseMigrator`, `AddPaymentsPersistence`.
- **Adapter.Messaging**: `KafkaTopics` (4 topics plus 2 DLTs), `Envelope`, `MalformedMessageException`, `PaymentsEnvelopes` (compact JSON, Java `Instant.toString` time, plain amounts), `IOutboxSource`/`OutboxMessage`, `IPaymentsInbox`, `ITransactionRunner`, `OutboxRelay` (only the `ce_type` header; send timeout 10 s; batch 100), `KafkaErrorHandling`, `KafkaConsumerLoop`, `LoanReplyListener`, `LoanEventListener` (with `StateAfter` map), `AddPaymentsMessaging`.
- **Adapter.Web**:
  - NSwag generates from `payments-api.yaml`, configured like `loan-api.nswag`.
  - `PaymentsController` answers 202 with `Location`. `PaymentWebMapper` rescales DTO amounts to the currency's digits.
  - `ProblemDetailsExceptionHandler` follows the table: 404 / 422 / 422 / 409 / 409 / 400 validation, with framework 400s forced to `/problems/validation`.
- **Host**:
  - `PaymentsServiceApplication` (Main), `payments.json`.
  - `DatabaseUrl`, writing `ConnectionStrings:Payments`. Only `sslmode` is kept from the query; Java keeps the whole query.
  - `UseCaseRegistration` and `Bridge/Bridges.cs`: `IEnvelopeBuilder` maps to `PaymentsEnvelopes`; `IOutboxSource` and `IPaymentsInbox` map to persistence; `IUnitOfWork` and `ITransactionRunner` map to `TransactionTemplate`.
  - `Adapter/LoggingRefundGateway`, `Adapter/MetricsSagaAlerts`.
  - `JobsScheduler : BackgroundService`, gated by `Payments:Jobs:Enabled`, creates `All()` topics and runs three loops:
    - relay every 500 ms;
    - sweeper every 30000 ms;
    - refunds every 2000 ms.
  - `PaymentsConsumers : BackgroundService`, gated by `Payments:Consumer:Enabled`, runs one loop per listener with group `payments-service`.
  - Health endpoints and readiness work as in loan.
- **Tests**, one .NET test per Java test with the same names in PascalCase:
  - `Domain.Tests/Saga/PaymentAllocationSagaTest` (14 tests, including the 56-cell table, plus a reflection guard on `SagaState` subtypes).
  - `Application.Tests`:
    - `Service/PaymentFlowTest` (14);
    - fixtures `World`, `InMemoryStore`, `DirectUnitOfWork`, `MutableClock`;
    - `Architecture/PaymentsArchitectureTest` (8 rules, NetArchTest), including "never depends on LoanServicing.Loans".
  - `Adapter.Persistence.Tests/PaymentsPersistenceTest` (10), with a Postgres fixture migrating into `Search Path=payments`.
  - `Adapter.Messaging.Tests`:
    - `PaymentsMessagingTest` (9), which validates schemas with JsonSchema.Net;
    - `KafkaRoundTripTest` (2, Testcontainers Kafka);
    - `InMemoryOutbox`, plus a recording `IProducer` (NSubstitute);
    - `Pact/PaymentsCommandPactProviderTest` (`applyPaymentToLoan`).
  - `Adapter.Web.Tests`:
    - `PaymentsControllerTest` (10), using `PaymentFixtures` and a test host with substituted use cases;
    - `Pact/PaymentsHttpPactProviderTest`, which verifies the HTTP pact against Kestrel with the `PaymentsHttpBase` stubs.
  - `Host.Tests`:
    - `HealthEndpointsTest` (2), `PaymentsServiceEndToEndTest` (7), `DatabaseUrlTest` (2), `BootstrapArchitectureTest` (7 rules);
    - `PaymentsServiceFactory`, which migrates once in a static init and turns jobs and the consumer off.

## Step 4: system tests (`system-tests/LoanServicing.SystemTests`)
The project references both Hosts and adds `[assembly: CollectionBehavior(DisableTestParallelization = true)]`.
- `SystemTestEnvironment` holds one `postgres:16-alpine` container, with `01-payments-role.sql` mapped into `/docker-entrypoint-initdb.d/`, and one `apache/kafka:3.8.0` container. It provides:
  - `Admin()`, a superuser `PgClient`;
  - `StartLoanService()`, a `WebApplicationFactory<Program>` running as superuser with `Search Path=loan`, migrations on and relay 200 ms;
  - `StartPaymentsService()`, a `WebApplicationFactory<PaymentsServiceApplication>` running as user `payments`/`payments` with relay 200 ms, sweeper 500 ms, refunds 300 ms, timeout 4 s and max-resends 20.
- `PaymentSagaIntegrationTest` (6, ordered), including stopping loan-service mid-saga: dispose its factory, wait for at least 3 identical resends, start a new factory, and check the payment completes exactly once.
- `Pact/PaymentsHttpStubClientTest` (4): `PaymentsClient` runs against the Pact mock server. These consumer tests produce the HTTP pact.
- `Pact/LoanConsumesPaymentsCommandContractTest`: the Pact message consumer callback produces the message onto the real `loan.commands.v1` for the real loan-service. It also checks that a redelivery is deduplicated.
- `Pact/PaymentsConsumesLoanRepliesContractTest` (3): it seeds the saga, then the Pact message callback produces the reply onto `loan.replies.v1`.
- Consumer tests write pacts to `bin/.../pacts`. Each one then asserts its interactions are JSON-equal to the committed `contracts/pact/*.json`. Provider tests verify the committed files. This avoids read/write races between test projects that run in parallel.

## Verification
1. `dotnet build` from the root. It must pass with warnings as errors and with NSwag generating both APIs.
2. `dotnet test` from the root, with Rancher Desktop running, so the Testcontainers tests run.
3. Run the targeted filters:
   - `--filter FullyQualifiedName~Architecture`
   - `~Pact`
   - `~Property`
   - `~Vector`
   - `~Idempoten`
4. Check by hand that every Java `@Test` in `spec/java/payments-service`, `spec/java/system-tests` and the P6 loan tests has a .NET counterpart. Count the tests per class against the lists above.
5. Save a trail learning about the Pact substitution, the consumer loop, the schema search path and the payments config name. Run `trail check` before committing.

## Differences to report in the final summary
- PactNet replaces SCC. Pact is consumer-driven and the pacts are committed JSON, not Groovy. The `contracts/scc` directory is not ported.
- The Kafka retry and DLT behaviour is a hand-written loop, not Spring's container: the same intervals, classification and DLT name, but the DLT headers are approximate.
- DbUp journals to `<schema>.schemaversions`, not `flyway_schema_history`.
- `DATABASE_URL` keeps only `sslmode` from the query.
- The saga timeout config accepts both TimeSpan and ISO 8601.
