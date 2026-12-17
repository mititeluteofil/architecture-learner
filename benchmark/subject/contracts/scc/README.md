# Spring Cloud Contract contracts (ADR-0025)

Groovy DSL, one file per interaction. A directory is owned by the service that **produces** the interaction.

| Directory | Producer | Consumer | Checked by |
|---|---|---|---|
| `payments-service/http/` | payments-service (`POST /v1/payments`, `GET /v1/payments/{id}`) | a CLI or test client | generated MockMvc tests in `payments-adapter-web`; `PaymentsClientContractTest` in `system-tests` |
| `payments-service/messaging/` | payments-service (`loan.commands.v1`) | loan-service | generated tests in `payments-bootstrap`; `ApplyPaymentToLoanConsumerContractTest` in `loan-bootstrap` |
| `loan-service/messaging/` | loan-service (`loan.replies.v1`) | payments-service | generated tests in `loan-bootstrap`; `LoanRepliesConsumerContractTest` in `payments-bootstrap` |

Spring Cloud Contract 4.1 has no Kafka support, so the message tests bring their own sender and receiver. Consumers
read these files straight from here: stub jars would make the services depend on each other's build output.
