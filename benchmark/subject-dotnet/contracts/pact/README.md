# Pact contracts (ADR-0025)

Pact V4 JSON, one file per consumer/provider pair. They are the .NET counterpart of the Spring Cloud Contract Groovy
files of the Java code (`contracts/scc`): same interaction names, descriptions, bodies, status codes and headers.
`anyUuid()` and `regex(...)` became Pact `regex` matching rules whose example value is the consumer-side value of the
Groovy contract; `anyNonBlankString()` became the regex `.*\S.*`.

| File | Producer | Consumer | Checked by |
|---|---|---|---|
| `payments-client-payments-service.json` (HTTP: `POST /v1/payments`, `GET /v1/payments/{id}`) | payments-service | a CLI or test client | `PaymentsHttpPactVerificationTests` in `LoanServicing.PaymentsAdapterWeb.Tests`; `PaymentsClientContractTests` in `LoanServicing.SystemTests` |
| `loan-service-payments-service.json` (message `apply_payment_to_loan` on `loan.commands.v1`) | payments-service | loan-service | `PaymentsCommandPactVerificationTests` in `LoanServicing.PaymentsBootstrap.Tests`; `ApplyPaymentToLoanConsumerContractTests` in `LoanServicing.LoanBootstrap.Tests` |
| `payments-service-loan-service.json` (messages `payment_applied_to_loan`, `payment_rejected_by_loan` on `loan.replies.v1`) | loan-service | payments-service | `LoanRepliesPactVerificationTests` in `LoanServicing.LoanBootstrap.Tests`; `LoanRepliesConsumerContractTests` in `LoanServicing.PaymentsBootstrap.Tests` |

The provider tests use PactNet's `PactVerifier`. Consumers read these files straight from here, as the Java consumers
read the Groovy files: no pact broker and no stub artefacts, so the services do not depend on each other's build output.
The topic of a message is the `topic` metadata entry of the interaction.
