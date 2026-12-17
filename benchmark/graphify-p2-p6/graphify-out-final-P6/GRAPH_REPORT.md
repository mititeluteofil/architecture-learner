# Graph Report - graphify__B6__1-a  (2026-12-16)

## Corpus Check
- 352 files · ~60,996 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 8 file(s) not represented in the graph (top: .properties 5, .factories 2, (none) 1)

## Summary
- 2511 nodes · 8469 edges · 113 communities (81 shown, 32 thin omitted)
- Extraction: 87% EXTRACTED · 13% INFERRED · 0% AMBIGUOUS · INFERRED: 1115 edges (avg confidence: 0.85)
- Token cost: 0 input · 0 output

## Graph Freshness
- Built from commit: `1b607613`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- LoanId
- LoanTest
- payments/adapter/web/PaymentsControllerTest.java
- LoanRepository
- org.springframework.http.ResponseEntity
- InMemoryIdempotencyStoreTest
- spring
- AtomicityTest
- LoanArchitectureTest.java
- loan/adapter/persistence/PostgresSupport.java
- .execute
- environment
- uuid
- .newId
- com.fasterxml.jackson.databind.ObjectMapper
- OutboxRelay
- org.junit.jupiter.api.Test
- LoanCommandsListenerKafkaTest
- ProblemDetailsAdviceTest
- org.apache.kafka.clients.admin.NewTopic
- PLAN — P2 `loan-core-modern` (days 4–6)
- LoanPropertiesTest.java
- JdbcOutboxStoreTest
- .draftLoan
- .ofPercent
- loan/adapter/web/IdempotentExecution.java
- OutboxRelayTest
- OutboxStore
- org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessage
- spec/README.md
- PLAN — P6 `payments-service` (days 17–19)
- loan/adapter/messaging/OutboxRelay.java
- DatabaseUrlEnvironmentPostProcessorTest
- PLAN — P1 `loan-core-java8`
- PLAN — P5 `loan-persistence-events` (days 14–16)
- PLAN — P8 `loan-platform-k8s` (days 23–25)
- PLAN — P7 `loan-platform-docker` (days 20–22)
- PLAN — P9 `loan-platform-cloud` (days 26–29)
- ADR 0004: Money Rounding Rules
- SagaRepository
- Money
- ADR 0007: Sealed domain-exception hierarchy
- ADR 0008: Subject codebase layout: one reactor, one module per hexagon layer
- ADR 0009: Loan aggregate owns the repayment schedule (annuity, monthly)
- ADR 0013: Contract-first OpenAPI with generated interfaces
- ADR 0014: RFC 9457 Problem Details and the error mapping table
- ADR 0015: Idempotency keys on POST
- ADR 0017: Spring `JdbcClient` with hand-written mapping, no ORM
- ADR 0018: Flyway, migrations under `infra/docker/db/migrations/<service>/`
- ADR 0019: Optimistic locking with a version column
- ADR 0020: Transactional outbox with an in-process polling relay
- ADR 0021: Event envelope, topics and keys
- ADR 0022: Payments is a separate bounded context owning its schema
- ADR 0023: Orchestrated saga for payment allocation
- ADR 0024: Kafka consumers: inbox dedupe, retries, dead-letter topics
- ADR 0025: Spring Cloud Contract for HTTP and messaging contracts
- LoanRowMapper.java
- ADR 0027: Jib images: base, user, tags, agent
- ADR 0028: Compose topology, profiles and one-shot migration containers
- ADR 0029: OpenTelemetry Java agent and the `grafana/otel-lgtm` stack
- ADR 0030: One generic service chart plus our own platform chart, no third-party charts
- ADR 0031: HPA on CPU for loan-service only; consumers bounded by partitions
- ADR 0032: Virtual threads, with the connection pool as the stated limit
- ADR 0033: AWS target: ECS Fargate, RDS, MSK Serverless, ALB
- ADR 0034: Terraform layout and what LocalStack can and can't cover
- ADR 0035: GitHub Actions with OIDC and an approval-gated deploy
- ADR 0036: Day 29: budget alarm, same-day destroy
- Money
- dev.architecturelearner.loanservicing:loan-application
- PaymentAllocationSagaTest.java
- ADR 0006: Loan state as a sealed hierarchy with state data
- FixedClock
- Project instructions (identical for every benchmark arm)
- refresh.sh
- setup.sh
- dev.architecturelearner.loanservicing:loan-servicing-parent
- .aLoanThatIsDownWhileTheSagaRunsAppliesThePaymentExactlyOnceAfterTheResend
- PaymentsServiceEndToEndTest
- SagaId
- PaymentId
- Loan
- HandleApplyPaymentCommand
- spring
- com.fasterxml.jackson.databind.JsonNode
- loan/bootstrap/UseCaseConfiguration.java
- org.springframework.context.annotation.Bean
- LoanId
- PaymentsControllerTest
- loan/bootstrap/DatabaseUrlEnvironmentPostProcessor.java
- java.util.Currency
- DomainException
- JdbcIdempotencyStoreTest
- IdempotentExecution
- CommandErrorHandling.java
- org.springframework.kafka.core.KafkaTemplate
- StoredResponse
- PaymentsMessagingTest
- ADR 0002: Loan ID Constraint
- JdbcIdempotencyStore
- ADR 0011: Domain events recorded in the aggregate, pulled by the application
- ADR 0016: Health and configuration follow `infra/CONTRACT.md`
- ADR 0003: Loan Construction Invariants and Status Transitions
- ADR 0010: Ports catalogue
- MutableClock
- Status
- MalformedCommand
- IdempotencyConflict
- MalformedMessage

## God Nodes (most connected - your core abstractions)
1. `Loan` - 110 edges
2. `Money` - 85 edges
3. `LoanId` - 75 edges
4. `Money` - 69 edges
5. `LoanId` - 56 edges
6. `PaymentId` - 53 edges
7. `SagaId` - 51 edges
8. `Term` - 44 edges
9. `Saga` - 41 edges
10. `Payment` - 39 edges

## Surprising Connections (you probably didn't know these)
- `Consequences` --references--> `ApplyPayment`  [INFERRED]
  spec/adr/0010-ports-catalogue.md → loan-service/loan-application/src/main/java/dev/architecturelearner/loanservicing/loan/application/port/in/ApplyPayment.java
- `Decision` --references--> `LoanEvent`  [INFERRED]
  spec/adr/0011-domain-events-in-aggregate.md → loan-service/loan-domain/src/main/java/dev/architecturelearner/loanservicing/loan/domain/event/LoanEvent.java
- `Consequences` --references--> `LoanId`  [INFERRED]
  spec/adr/0002-loan-id-constraint.md → loan-service/loan-domain/src/main/java/dev/architecturelearner/loanservicing/loan/domain/model/LoanId.java
- `Context` --references--> `LoanId`  [INFERRED]
  spec/adr/0002-loan-id-constraint.md → loan-service/loan-domain/src/main/java/dev/architecturelearner/loanservicing/loan/domain/model/LoanId.java
- `Decision` --references--> `LoanId`  [INFERRED]
  spec/adr/0002-loan-id-constraint.md → loan-service/loan-domain/src/main/java/dev/architecturelearner/loanservicing/loan/domain/model/LoanId.java

## Import Cycles
- None detected.

## Communities (113 total, 32 thin omitted)

### Community 0 - "LoanId"
Cohesion: 0.10
Nodes (20): ApplyPayment, Command, RecordingEventPublisher, CurrencyMismatch, IllegalTransition, InvalidAmount, LoanActivated, LoanClosed (+12 more)

### Community 1 - "LoanTest"
Cohesion: 0.14
Nodes (4): Active, InstallmentAllocation, LoanTest, LoanTransitionTest

### Community 2 - "payments/adapter/web/PaymentsControllerTest.java"
Cohesion: 0.08
Nodes (17): DelinquencyRunsController, PaymentsController, ConcurrentModificationAdviceTest, DelinquencyRunsControllerTest, PaymentsControllerTest, WebTestSupport, EvaluateDelinquency, Command (+9 more)

### Community 3 - "LoanRepository"
Cohesion: 0.12
Nodes (18): LoansController, ActivateLoan, Command, CloseLoan, Command, GetLoan, Command, OriginateLoan (+10 more)

### Community 4 - "org.springframework.http.ResponseEntity"
Cohesion: 0.09
Nodes (6): PaymentsMoved, ProblemDetailsAdvice, ConcurrentModificationHttpTest, IdempotencyConflict, ProblemDetailsAdvice, DomainException

### Community 5 - "InMemoryIdempotencyStoreTest"
Cohesion: 0.21
Nodes (4): InMemoryIdempotencyStore, Entry, InMemoryIdempotencyStoreTest, MutableClock

### Community 6 - "spring"
Cohesion: 0.05
Nodes (41): name, auto-offset-reset, password, url, username, health, web, include (+33 more)

### Community 7 - "AtomicityTest"
Cohesion: 0.07
Nodes (15): WebTestApplication, LoanServiceApplication, AtomicityTest, TestDb, WebTestApplication, PaymentsServiceApplication, ADRs, API (v1) (+7 more)

### Community 8 - "LoanArchitectureTest.java"
Cohesion: 0.09
Nodes (19): LoanArchitectureTest, ArchCondition<>, LoanServiceArchitectureTest, PaymentsArchitectureTest, PaymentsServiceArchitectureTest, ADR 0012: Architecture rules and property tests, Consequences, Context (+11 more)

### Community 11 - "environment"
Cohesion: 0.07
Nodes (30): KAFKA_ADVERTISED_LISTENERS, KAFKA_CONTROLLER_LISTENER_NAMES, KAFKA_CONTROLLER_QUORUM_VOTERS, KAFKA_GROUP_INITIAL_REBALANCE_DELAY_MS, KAFKA_LISTENER_SECURITY_PROTOCOL_MAP, KAFKA_LISTENERS, KAFKA_NODE_ID, KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR (+22 more)

### Community 12 - "uuid"
Cohesion: 0.08
Nodes (4): OutboxJanitor, OutboxStore, CommandMessages, MoneyRoundingVectorsTest

### Community 13 - ".newId"
Cohesion: 0.14
Nodes (5): OutboxWriter, JdbcLoanRepositoryTest, LoanFixtures, OutboxWriterTest, Row

### Community 15 - "com.fasterxml.jackson.databind.ObjectMapper"
Cohesion: 0.11
Nodes (6): LoanCommandsListenerRetryTest, LoanServiceEndToEndTest, OutboxRelayKafkaTest, RelayCrashTest, LoanEventsListener, PaymentsCommandContractBase

### Community 17 - "org.junit.jupiter.api.Test"
Cohesion: 0.12
Nodes (4): DomainExceptionTest, LoanIdTest, MoneyTest, Tests

### Community 18 - "LoanCommandsListenerKafkaTest"
Cohesion: 0.13
Nodes (3): ApplyPaymentToLoanConsumerContractTest, KafkaSupport, LoanCommandsListenerKafkaTest

### Community 20 - "org.apache.kafka.clients.admin.NewTopic"
Cohesion: 0.11
Nodes (4): KafkaTopics, MessagingAdapterConfiguration, KafkaTopics, MessagingAdapterConfiguration

### Community 21 - "PLAN — P2 `loan-core-modern` (days 4–6)"
Cohesion: 0.29
Nodes (6): ADRs, Done when, Key types, Module, Package tree, PLAN — P2 `loan-core-modern` (days 4–6)

### Community 22 - "LoanPropertiesTest.java"
Cohesion: 0.16
Nodes (3): LoanEventsTest, LoanPropertiesTest, LoanSpec

### Community 27 - "OutboxRelayTest"
Cohesion: 0.10
Nodes (11): EventEnvelopeSerializer, EventSender, EventEnvelopeSerializerTest, OutboxStore, OutboxRelayTest, OutboxStore, FakeStore, Sent (+3 more)

### Community 28 - "OutboxStore"
Cohesion: 0.08
Nodes (10): Outcomes, EventEnvelopeSerializer, EventSender, OutboxJanitor, OutboxRelay, OutboxStore.Outcomes, OutboxStore, BatchHandler (+2 more)

### Community 29 - "org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessage"
Cohesion: 0.10
Nodes (7): RaceConfiguration, CapturingMessaging, ContractMessagingConfiguration, ContractVerifierMessaging<>, CapturingMessaging, ContractMessagingConfiguration, ContractVerifierMessaging<>

### Community 30 - "spec/README.md"
Cohesion: 0.17
Nodes (10): ADR 0005: Records for value objects; `Loan` stays a class, Consequences, Context, Options, Status, ADR index, Fixed across all projects, Index (+2 more)

### Community 31 - "PLAN — P6 `payments-service` (days 17–19)"
Cohesion: 0.18
Nodes (10): ADRs, Allocation policy (ADR-0026), Bounded contexts (ADR-0022), Contracts (ADR-0025), Done when, Messaging (ADR-0024), PLAN — P6 `payments-service` (days 17–19), Saga: `PaymentAllocationSaga` (ADR-0023, orchestrated by payments-service) (+2 more)

### Community 34 - "PLAN — P1 `loan-core-java8`"
Cohesion: 0.20
Nodes (9): For `code-scaffolder`, For `infra-scaffolder`, For `test-scaffolder`, Key type signatures, Module layout, Notes for the learner, Package tree, PLAN — P1 `loan-core-java8` (+1 more)

### Community 35 - "PLAN — P5 `loan-persistence-events` (days 14–16)"
Cohesion: 0.20
Nodes (9): ADRs, Data model (`infra/docker/db/migrations/loan/`), Done when, Events (ADR-0021), Flow (ADR-0020), Modules and packages, PLAN — P5 `loan-persistence-events` (days 14–16), Scope (+1 more)

### Community 36 - "PLAN — P8 `loan-platform-k8s` (days 23–25)"
Cohesion: 0.20
Nodes (9): ADRs, Autoscaling (ADR-0031), Concurrency (ADR-0032), Done when, Layout (ADR-0030), PLAN — P8 `loan-platform-k8s` (days 23–25), Probes and resources, Scope (+1 more)

### Community 37 - "PLAN — P7 `loan-platform-docker` (days 20–22)"
Cohesion: 0.22
Nodes (8): ADRs, Compose topology (ADR-0028), Done when, Images (ADR-0027), Observability (ADR-0029), PLAN — P7 `loan-platform-docker` (days 20–22), Scope, Tests and checks

### Community 38 - "PLAN — P9 `loan-platform-cloud` (days 26–29)"
Cohesion: 0.22
Nodes (8): ADRs, CI/CD (ADR-0035), Day 29 (ADR-0036), Done when, PLAN — P9 `loan-platform-cloud` (days 26–29), Target on AWS (ADR-0033), Terraform layout (ADR-0034), Tests and checks

### Community 39 - "ADR 0004: Money Rounding Rules"
Cohesion: 0.25
Nodes (7): ADR 0004: Money Rounding Rules, Consequences, Context, Decision, Options, References, Status: Accepted

### Community 40 - "SagaRepository"
Cohesion: 0.05
Nodes (41): StrictStringsConfig, WebAdapterConfiguration, PaymentsController, StrictStringsConfig, WebAdapterConfiguration, GetPayment, HandleLoanEvent, Command (+33 more)

### Community 41 - "Money"
Cohesion: 0.09
Nodes (15): Installment, Money, RepaymentSchedule, MoneyConvertTest, ADR 0001: Money-Currency Mismatch, Consequences, Context, Decision (+7 more)

### Community 42 - "ADR 0007: Sealed domain-exception hierarchy"
Cohesion: 0.29
Nodes (6): ADR 0007: Sealed domain-exception hierarchy, Consequences, Context, Decision, Options, Status

### Community 43 - "ADR 0008: Subject codebase layout: one reactor, one module per hexagon layer"
Cohesion: 0.29
Nodes (6): ADR 0008: Subject codebase layout: one reactor, one module per hexagon layer, Consequences, Context, Decision, Options, Status

### Community 44 - "ADR 0009: Loan aggregate owns the repayment schedule (annuity, monthly)"
Cohesion: 0.29
Nodes (6): ADR 0009: Loan aggregate owns the repayment schedule (annuity, monthly), Consequences, Context, Decision, Options, Status

### Community 45 - "ADR 0013: Contract-first OpenAPI with generated interfaces"
Cohesion: 0.29
Nodes (6): ADR 0013: Contract-first OpenAPI with generated interfaces, Consequences, Context, Decision, Options, Status

### Community 46 - "ADR 0014: RFC 9457 Problem Details and the error mapping table"
Cohesion: 0.29
Nodes (6): ADR 0014: RFC 9457 Problem Details and the error mapping table, Consequences, Context, Decision, Options, Status

### Community 47 - "ADR 0015: Idempotency keys on POST"
Cohesion: 0.29
Nodes (6): ADR 0015: Idempotency keys on POST, Consequences, Context, Decision, Options, Status

### Community 48 - "ADR 0017: Spring `JdbcClient` with hand-written mapping, no ORM"
Cohesion: 0.29
Nodes (6): ADR 0017: Spring `JdbcClient` with hand-written mapping, no ORM, Consequences, Context, Decision, Options, Status

### Community 49 - "ADR 0018: Flyway, migrations under `infra/docker/db/migrations/<service>/`"
Cohesion: 0.29
Nodes (6): ADR 0018: Flyway, migrations under `infra/docker/db/migrations/<service>/`, Consequences, Context, Decision, Options, Status

### Community 50 - "ADR 0019: Optimistic locking with a version column"
Cohesion: 0.29
Nodes (6): ADR 0019: Optimistic locking with a version column, Consequences, Context, Decision, Options, Status

### Community 51 - "ADR 0020: Transactional outbox with an in-process polling relay"
Cohesion: 0.29
Nodes (6): ADR 0020: Transactional outbox with an in-process polling relay, Consequences, Context, Decision, Options, Status

### Community 52 - "ADR 0021: Event envelope, topics and keys"
Cohesion: 0.29
Nodes (6): ADR 0021: Event envelope, topics and keys, Consequences, Context, Decision, Options, Status

### Community 53 - "ADR 0022: Payments is a separate bounded context owning its schema"
Cohesion: 0.29
Nodes (6): ADR 0022: Payments is a separate bounded context owning its schema, Consequences, Context, Decision, Options, Status

### Community 54 - "ADR 0023: Orchestrated saga for payment allocation"
Cohesion: 0.29
Nodes (6): ADR 0023: Orchestrated saga for payment allocation, Consequences, Context, Decision, Options, Status

### Community 55 - "ADR 0024: Kafka consumers: inbox dedupe, retries, dead-letter topics"
Cohesion: 0.29
Nodes (6): ADR 0024: Kafka consumers: inbox dedupe, retries, dead-letter topics, Consequences, Context, Decision, Options, Status

### Community 56 - "ADR 0025: Spring Cloud Contract for HTTP and messaging contracts"
Cohesion: 0.29
Nodes (6): ADR 0025: Spring Cloud Contract for HTTP and messaging contracts, Consequences, Context, Decision, Options, Status

### Community 57 - "LoanRowMapper.java"
Cohesion: 0.07
Nodes (15): LoanRowMapper, LoanMapper, ConcurrentModification, Closed, Delinquent, Draft, LoanState, PaidInFull (+7 more)

### Community 58 - "ADR 0027: Jib images: base, user, tags, agent"
Cohesion: 0.29
Nodes (6): ADR 0027: Jib images: base, user, tags, agent, Consequences, Context, Decision, Options, Status

### Community 59 - "ADR 0028: Compose topology, profiles and one-shot migration containers"
Cohesion: 0.29
Nodes (6): ADR 0028: Compose topology, profiles and one-shot migration containers, Consequences, Context, Decision, Options, Status

### Community 60 - "ADR 0029: OpenTelemetry Java agent and the `grafana/otel-lgtm` stack"
Cohesion: 0.29
Nodes (6): ADR 0029: OpenTelemetry Java agent and the `grafana/otel-lgtm` stack, Consequences, Context, Decision, Options, Status

### Community 61 - "ADR 0030: One generic service chart plus our own platform chart, no third-party charts"
Cohesion: 0.29
Nodes (6): ADR 0030: One generic service chart plus our own platform chart, no third-party charts, Consequences, Context, Decision, Options, Status

### Community 62 - "ADR 0031: HPA on CPU for loan-service only; consumers bounded by partitions"
Cohesion: 0.29
Nodes (6): ADR 0031: HPA on CPU for loan-service only; consumers bounded by partitions, Consequences, Context, Decision, Options, Status

### Community 63 - "ADR 0032: Virtual threads, with the connection pool as the stated limit"
Cohesion: 0.29
Nodes (6): ADR 0032: Virtual threads, with the connection pool as the stated limit, Consequences, Context, Decision, Options, Status

### Community 64 - "ADR 0033: AWS target: ECS Fargate, RDS, MSK Serverless, ALB"
Cohesion: 0.29
Nodes (6): ADR 0033: AWS target: ECS Fargate, RDS, MSK Serverless, ALB, Consequences, Context, Decision, Options, Status

### Community 65 - "ADR 0034: Terraform layout and what LocalStack can and can't cover"
Cohesion: 0.29
Nodes (6): ADR 0034: Terraform layout and what LocalStack can and can't cover, Consequences, Context, Decision, Options, Status

### Community 66 - "ADR 0035: GitHub Actions with OIDC and an approval-gated deploy"
Cohesion: 0.29
Nodes (6): ADR 0035: GitHub Actions with OIDC and an approval-gated deploy, Consequences, Context, Decision, Options, Status

### Community 67 - "ADR 0036: Day 29: budget alarm, same-day destroy"
Cohesion: 0.29
Nodes (6): ADR 0036: Day 29: budget alarm, same-day destroy, Consequences, Context, Decision, Options, Status

### Community 68 - "Money"
Cohesion: 0.06
Nodes (8): Rows, PaymentMapper, View, Command, InMemoryPayments, Money, Payment, PaymentModelTest

### Community 69 - "dev.architecturelearner.loanservicing:loan-application"
Cohesion: 0.21
Nodes (13): dev.architecturelearner.loanservicing:loan-adapter-messaging, dev.architecturelearner.loanservicing:loan-adapter-persistence, dev.architecturelearner.loanservicing:loan-adapter-web, dev.architecturelearner.loanservicing:loan-application, dev.architecturelearner.loanservicing:loan-bootstrap, dev.architecturelearner.loanservicing:loan-domain, dev.architecturelearner.loanservicing:payments-adapter-messaging, dev.architecturelearner.loanservicing:payments-adapter-persistence (+5 more)

### Community 70 - "PaymentAllocationSagaTest.java"
Cohesion: 0.09
Nodes (27): PaymentAllocationSaga, SagaEffect, Ignored, PublishCompleted, PublishRefunded, RaiseAlert, RecordApplication, RecordRejection (+19 more)

### Community 71 - "ADR 0006: Loan state as a sealed hierarchy with state data"
Cohesion: 0.33
Nodes (5): ADR 0006: Loan state as a sealed hierarchy with state data, Consequences, Context, Options, Status

### Community 78 - ".aLoanThatIsDownWhileTheSagaRunsAppliesThePaymentExactlyOnceAfterTheResend"
Cohesion: 0.06
Nodes (9): Spring Cloud Contract contracts (ADR-0025), ContractFiles, ContractFiles, Http, PaymentSagaSystemTest, PaymentsClient, Accepted, PaymentsClientContractTest (+1 more)

### Community 79 - "PaymentsServiceEndToEndTest"
Cohesion: 0.09
Nodes (8): LoanRepliesListener, Applied, Rejected, Reply, PaymentUseCasesTest, MutableClock, PaymentsServiceEndToEndTest, TestDb

### Community 80 - "SagaId"
Cohesion: 0.08
Nodes (7): JdbcSagaRepository, PaymentsPersistenceTest, ConcurrentModification, InMemorySagas, Saga, SagaId, SagaState

### Community 81 - "PaymentId"
Cohesion: 0.07
Nodes (17): JdbcRefundRepository, InMemoryRefunds, PaymentId, Refund, RefundId, RefundReason, EXCESS, REJECTED (+9 more)

### Community 82 - "Loan"
Cohesion: 0.07
Nodes (9): JdbcLoanRepository, Paid, Command, LoanRepository, InMemoryLoanRepository, CrashRecoveryTest, BorrowerId, Loan (+1 more)

### Community 83 - "HandleApplyPaymentCommand"
Cohesion: 0.09
Nodes (12): LoanCommandsListener, ReplyOutboxWriter, HandleApplyPaymentCommand, Command, LoanReply, PaymentAppliedToLoan, PaymentRejectedByLoan, Reason (+4 more)

### Community 84 - "spring"
Cohesion: 0.05
Nodes (41): name, auto-offset-reset, password, url, username, health, web, include (+33 more)

### Community 85 - "com.fasterxml.jackson.databind.JsonNode"
Cohesion: 0.15
Nodes (3): KafkaSupport, LoanRepliesConsumerContractTest, PaymentsKafkaTest

### Community 86 - "loan/bootstrap/UseCaseConfiguration.java"
Cohesion: 0.16
Nodes (4): Inbox, LoanReplyPublisher, HandleApplyPaymentCommandService, UseCaseConfiguration

### Community 87 - "org.springframework.context.annotation.Bean"
Cohesion: 0.14
Nodes (6): JdbcInbox, PersistenceAdapterConfiguration, JdbcInbox, JdbcOutboxStore, JdbcPaymentRepository, PersistenceAdapterConfiguration

### Community 88 - "LoanId"
Cohesion: 0.16
Nodes (12): JdbcLoanViews, OutboxWriter, OutboxWriterTest, LoanView, PaymentMessagePublisher, ApplyPaymentToLoan, PaymentCompleted, PaymentMessage (+4 more)

### Community 92 - "DomainException"
Cohesion: 0.14
Nodes (3): LoanLookup, DomainException, LoanNotFound

### Community 94 - "IdempotentExecution"
Cohesion: 0.27
Nodes (5): IdempotentExecution, WebTestSupport, IdempotencyStore, IdempotencyStore, StoredResponse

### Community 97 - "StoredResponse"
Cohesion: 0.30
Nodes (4): IdempotentExecution, IdempotencyStore, IdempotencyStore, StoredResponse

### Community 101 - "ADR 0002: Loan ID Constraint"
Cohesion: 0.25
Nodes (7): ADR 0002: Loan ID Constraint, Consequences, Context, Decision, Options, References, Status: Accepted

### Community 104 - "ADR 0011: Domain events recorded in the aggregate, pulled by the application"
Cohesion: 0.29
Nodes (6): ADR 0011: Domain events recorded in the aggregate, pulled by the application, Consequences, Context, Decision, Options, Status

### Community 105 - "ADR 0016: Health and configuration follow `infra/CONTRACT.md`"
Cohesion: 0.29
Nodes (6): ADR 0016: Health and configuration follow `infra/CONTRACT.md`, Consequences, Context, Decision, Options, Status

### Community 106 - "ADR 0003: Loan Construction Invariants and Status Transitions"
Cohesion: 0.33
Nodes (5): ADR 0003: Loan Construction Invariants and Status Transitions, Consequences, Context, References, Status: Accepted

### Community 107 - "ADR 0010: Ports catalogue"
Cohesion: 0.33
Nodes (5): ADR 0010: Ports catalogue, Consequences, Context, Options, Status

### Community 109 - "Status"
Cohesion: 0.50
Nodes (4): Status, FAILED, PENDING, SUCCEEDED

## Knowledge Gaps
- **24 isolated node(s):** `LOAN_CLOSED`, `CURRENCY_MISMATCH`, `NOT_FOUND`, `RECEIVED`, `AWAITING_LOAN` (+19 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 463 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **32 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `Money` connect `Money` to `LoanId`, `LoanTest`, `LoanRepository`, `AtomicityTest`, `LoanArchitectureTest.java`, `.execute`, `uuid`, `.newId`, `com.fasterxml.jackson.databind.ObjectMapper`, `org.junit.jupiter.api.Test`, `Loan`, `LoanPropertiesTest.java`, `.draftLoan`, `LoanRowMapper.java`, `java.util.Currency`, `.ofPercent`?**
  _High betweenness centrality (0.107) - this node is a cross-community bridge._
- **Are the 12 inferred relationships involving `Money` (e.g. with `.convertsAndRoundsToTargetMinorUnit()` and `.rejectsNonPositiveRate()`) actually correct?**
  _`Money` has 12 INFERRED edges - model-reasoned connections that need verification._
- **What connects `LOAN_CLOSED`, `CURRENCY_MISMATCH`, `NOT_FOUND` to the rest of the system?**
  _24 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `LoanId` be split into smaller, more focused modules?**
  _Cohesion score 0.09969558599695585 - nodes in this community are weakly interconnected._
- **Why does `Money` connect `Money` to `payments/adapter/web/PaymentsControllerTest.java`, `org.springframework.http.ResponseEntity`, `PaymentSagaSystemTest.java`, `PaymentAllocationSagaTest.java`, `SagaRepository`, `uuid`, `PaymentsServiceEndToEndTest`, `com.fasterxml.jackson.databind.ObjectMapper`, `PaymentId`, `SagaId`, `HandleApplyPaymentCommand`, `LoanId`, `PaymentsControllerTest`, `java.util.Currency`?**
  _High betweenness centrality (0.045) - this node is a cross-community bridge._
- **Should `LoanTest` be split into smaller, more focused modules?**
  _Cohesion score 0.13602693602693602 - nodes in this community are weakly interconnected._
- **Why does `Decision` connect `Money` to `LoanId`, `Loan`, `spec/README.md`?**
  _High betweenness centrality (0.042) - this node is a cross-community bridge._