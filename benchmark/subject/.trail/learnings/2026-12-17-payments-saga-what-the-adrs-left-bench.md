---
title: "Payments saga: what the ADRs left open"
author: Bench
date: 2026-12-17
branch: master
id: l-4b0e080a
scope: repo
status: active
src: agent
touches:
  - loan-service/loan-bootstrap/src/main/resources/application.yml
  - loan-service/loan-bootstrap/src/test/resources/application.properties
  - pom.xml
---

## Decided
- A reply that arrives after the saga is Failed is honoured (Failed handles LoanApplied/LoanRejected like AwaitingLoan). Otherwise a loan that applied the payment late would leave the payer's money stuck with no refund. The failure text stays on the saga as a record.
- maxResends=3 means 3 resends after the first send (4 sends in all), then Failed. ADR-0023 says 'at most 3 times' and could be read either way; attempts counts resends.
- Applied is a real state but never persists: AwaitingLoan x LoanApplied goes through Applied x Settle inside one handle() call, so the single exhaustive switch over SagaState stays the only place transitions live.
- The refund id is derived from the saga id (Refund.idFor) and refunds.saga_id is unique, so retries of the refund step ask the gateway with the same id and a saga can never refund twice. The gateway call is outside the transaction on purpose; a crash after it just asks again.
- The command's envelope id is the commandId and the outbox row id is a different random uuid, because a resend inserts a second outbox row for the same envelope; loan's inbox drops the copy.
- Inbox insert, ApplyPayment and the reply row are one transaction. A DomainException rolls that back (so the inbox row is gone too) and a second transaction records the inbox row plus a PaymentRejectedByLoan reply. ConcurrentModification is rethrown so Kafka retries; the inbox row rolled back with it, so the retry is not mistaken for a duplicate.
- A loan id that is not a v7 uuid is NOT_FOUND, not a poison message: LoanId rejects it with IllegalArgumentException and nobody could ever pay it. Only a message that is not an envelope at all is Malformed and goes straight to the .dlt (no retries).
- Loan tables moved into schema loan with spring.flyway.schemas=loan plus spring.datasource.hikari.schema=loan; the migrations themselves stay unqualified so the persistence tests still run them in public.
- Spring Cloud 2023.0.5 with contract plugin 4.1.5. The 4.1.3 and 4.1.4 maven plugins declare Java 22 as the minimum (plugin.xml), so they refuse to run on Java 21; 4.1.2 and 4.1.5 declare 17.
- Stub Runner 4.1.x has no Kafka transport. It looks up a MessageVerifierSender/Receiver bean from the test context, so system-tests has KafkaStubTrigger, one bean typed MessageVerifierSender<Message<?>> that writes the triggered stub to the contract's sentTo topic on the real broker. It has to be typed with Spring's Message and be the only such bean, or Stub Runner's own Spring Integration auto-configuration fails to start the context.
- Consumer tests read the producers' stubs from each producer module's target/stubs through surefire additionalClasspathElements and stubsMode=CLASSPATH, not from stub jars, so mvn test works without an install step. The producer modules build first because system-tests depends on both bootstrap jars.
- Producer messaging tests drive the real chain (listener, outbox, relay) and read what a Mockito Kafka producer received; the generated test's ContractVerifierMessaging is a subclass in the test base (convert() maps a ProducerRecord).
- payments-service reads payments.yml (spring.config.name=payments, set in main and in PaymentsServiceApplication.CONFIG_NAME) so it does not collide with loan-bootstrap's application.yml when both jars are on one classpath. Its tests need payments.properties, not application.properties, for the same reason.
- Both bootstrap modules repackage with classifier exec so the plain jar stays the main artifact; system-tests depends on those plain jars.
- payments gets its own db role and schema from infra/docker/db/init/01-payments-role.sql (mounted into compose, copied into the Testcontainers postgres). loan runs as the superuser in schema loan; system tests query both schemas as the superuser.

## Watch out
- Invalid amount from loan (no exchange rate, so ApplyPaymentService turns a currency mismatch into InvalidAmount) is reported as CURRENCY_MISMATCH. Payments already refuses non-positive amounts at intake, so InvalidAmount from loan can only mean the currency.
- loan.consumer.enabled=false in loan-bootstrap's test application.properties keeps the listener container from starting in tests that have no broker. Tests that need the consumer start the whole app with the property left on (system-tests).
- Loan.outstandingBalance() is outstanding PRINCIPAL only, and interest is paid first. To pay a loan off, or to check a payment was applied once, sum principalDue+interestDue (or principalPaid+interestPaid) over schedule().installments().
- The plugin decides 'nothing to generate - all stubs are up to date' from the contracts folder, not its files: after editing a contract, run mvn clean or the old generated tests and stubs stay.
- A stub's anyUuid() is fixed per stub, so triggering the same label twice delivers the same envelope id (a redelivery, which is what the inbox tests use).
- SpringApplicationBuilder.properties() are DEFAULT properties, the lowest precedence, so application.yml wins over them. System tests pass datasource, ports and intervals as command-line args (--key=value) to run().
- DatabaseUrlEnvironmentPostProcessor exists in both bootstrap modules; the payments copy acts only when spring.config.name is payments, so the two do not both rewrite one environment.
- Spring Boot's Kafka consumers both use group payments-service (replies and events listeners) on different topics; that works, but they trigger a rebalance when they join one after the other.

## Tried and ruled out
- regex() for time and on in a message body: a consumer-side stub fills it from the regex, including the ^ and $ anchors and impossible dates, and the real consumer then dead-letters it. Use $(consumer(valid value), producer(regex)).
