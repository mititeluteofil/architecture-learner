# Plan: port P6 (payments-service) to .NET 10

I wrote the full plan to `.bench/plans/port-project-p6-p6-payments-service-validated-fiddle.md`. I changed no other files. Here are its main points.

## Context
P6 adds a second bounded context, payments-service, which runs an orchestrated allocation saga over Kafka. It also changes the existing loan-service in four ways:
- loan-service now listens for payment commands on `loan.commands.v1` and answers on `loan.replies.v1`, sending the replies through its outbox;
- it gets an inbox table;
- `POST /v1/loans/{id}/payments` always answers 410;
- two new migrations, V004 and V005.

The loan domain and application layers do not change in P6. The aim is that `dotnet build` and `dotnet test` stay green from the root, with the same behaviour as the Java code at the end of P6.

## 0. Shared inputs
- **Copy as is from `spec/java`:**
  - the command, reply and payment-event schemas;
  - `payments-api.yaml`;
  - the new `loan-api.yaml`, where the payments endpoint is deprecated and only answers 410;
  - loan migrations V004/V005 and payments migrations V001–V007.
- **New `contracts/pact/*.json` (3 files):** the 7 Groovy contracts translated by hand into Pact V4 files. The Groovy values become the examples, and its regexes become matchers. These files take the place of the Groovy ones as the single source of truth.
- **New packages:** `PactNet` 5.1.0 (it is on nuget.org) and `Microsoft.Extensions.Logging.Abstractions` 10.0.x.

## 1. loan-service changes
- **Messaging adapter:**
  - Add the new topics (commands, replies, commands dead-letter topic) and a topic on each outbox message. The relay sends to that topic, and the envelope's `dataschema` depends on it.
  - New `ApplyPaymentCommandListener`: it records the commandId in the inbox, applies the payment, and writes the reply, all in one transaction. On a domain error, a second transaction writes a rejection reply.
  - New `KafkaConsumerErrorHandler`: retries after 1 s, 3 s, 9 s and 27 s, then sends the message to `<topic>.dlt` on the same partition. Malformed messages, argument errors and domain errors go there at once.
  - New Confluent consumer `BackgroundService`.
- **Persistence:** new `JdbcInbox`; the outbox gets a `topic` column; `OutboxWriter.AppendReply`.
- **Web:** new `PaymentsMoved` exception, mapped to a 410 problem with code `payments-moved`. The payment mappings are removed.
- **Bootstrap:** wires the inbox and the reply outbox.
- **Existing loan tests that must change:** about a dozen, so they match the Java at the end of P6. These include `PaymentsControllerTest`, `LoanServiceEndToEndTest`, `AtomicityTest` and `ConcurrentModificationHttpTest`. The task requires this, which overrides the CLAUDE.md rule against changing tests.
- **New loan tests:** the listener, dead-letter, inbox, reply-outbox and data-schema tests, plus the Pact contract tests on both sides.

## 2. payments-service
Six source projects follow the loan layout, under `LoanServicing.PaymentsService.*`: Domain, Application, Adapter.Web, Adapter.Persistence, Adapter.Messaging and Bootstrap. There are seven test projects, including `Application.Testing` for the in-memory fakes.

Points that need care:
- **Saga:** the same transition table as the Java, and an ignored input keeps the same state object (a test checks this). The refund id must match Java's `nameUUIDFromBytes` exactly (an MD5-based UUID).
- **Money:** prints as `"100.00 EUR"` and never rounds.
- **Program:** payments gets a namespaced `Program` class, so it does not clash with loan's global `Program` in the system test.
- **Config:** payments reads `payments.json` (the equivalent of `spring.config.name=payments`).
- **Database URL:** a `currentSchema` parameter maps to Npgsql's `Search Path`.
- **System test:** both apps run in one test process on Kestrel, on random ports. It covers the four Java scenarios: full payment, overpayment, rejections, and loan-service stopped mid-saga then restarted.
- **Architecture tests:** `PaymentsArchitectureTest` has 7 rules and `PaymentsBootstrapArchitectureTest` has 6. Together they check both directions of payments ↔ loan independence.
- **Contract tests:** PactNet. The producer side verifies the committed pact files. The consumer side uses the PactNet mock server or message examples, and checks that its generated pact matches the committed file.

## Verification
- `dotnet build` and `dotnet test` at the root, with Docker running.
- Focused runs with `--filter PaymentAllocationSystemTest`, `--filter Architecture` and `--filter Contract`.
- `git status` stays clean after the tests, because pact files are written only under `bin/`.

## Differences from Java to report at the end
- Spring Cloud Contract becomes PactNet.
- Spring's Kafka error handler becomes a hand-written retry-then-dead-letter loop, without Spring's `kafka_dlt-*` headers.
- Micrometer becomes `System.Diagnostics.Metrics`, with the same counter name.
- Flyway becomes DbUp.
- `currentSchema` becomes `Search Path`.
- The payments application layer logs through `ILogger`, with a stated exception in the architecture rule.
- Pact verifies against a real host rather than Spring's mock MVC, so the HTTP contract check sends a `Host: localhost` header so that the `Location` header still matches the contract.