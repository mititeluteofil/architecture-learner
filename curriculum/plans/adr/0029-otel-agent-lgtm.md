# ADR 0029: OpenTelemetry Java agent and the `grafana/otel-lgtm` stack

## Status
Accepted (team decision, P7, benchmark subject)

## Context
We need traces across HTTP → outbox → Kafka → consumer, and metrics and logs, in one place, with little code.

## Options
1. Micrometer Tracing with manual Kafka propagation.
2. The OTel Java agent plus a few manual spans.
3. Vendor APM.

## Decision
Use the **OTel Java agent** for auto-instrumentation (HTTP, JDBC, Kafka). The outbox writer stores the current `traceparent` in `outbox.headers`, and the relay sets it on the Kafka record, so a trace survives the outbox. The backend locally is **`grafana/otel-lgtm`** (one container). Custom metrics: outbox lag, saga states, inbox duplicates, DLT depth. Logs are JSON (`logstash-logback-encoder`) with trace IDs.

## Consequences
- Little instrumentation code.
- The agent adds about 1–2 s to start-up, accepted.
- In AWS the same OTLP goes to an ADOT collector (ADR-0033).
