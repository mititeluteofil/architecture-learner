# PLAN — P7 `loan-platform-docker` (days 20–22)

**Goal:** Ship both services as OCI images built by Jib, and run the whole system with one `docker compose up`. One trace should follow a payment from HTTP through Kafka to the loan update, visible in Grafana.

## Scope

- **In:**
  - Jib configuration;
  - `infra/docker/compose.yaml`;
  - the topic-init sidecar;
  - the OpenTelemetry Java agent;
  - the `grafana/otel-lgtm` stack;
  - dashboards;
  - structured logs.
- **Out:** Kubernetes (P8).

## Images (ADR-0027)

- **Build:** Jib in each `*-bootstrap` POM.
  - Base image: `eclipse-temurin:21-jre`, pinned by digest.
  - Runs as a non-root user (`1000`).
  - `jvmFlags`: `-XX:MaxRAMPercentage=75`.
- **Tags:** `loan-service:<git-sha>` and `:local`. `mvn -Pimage jib:dockerBuild` builds locally.
- **OTel agent:** added to the image with Jib `extraDirectories` (`/otel/opentelemetry-javaagent.jar`) and enabled by `JAVA_TOOL_OPTIONS=-javaagent:/otel/opentelemetry-javaagent.jar`.

## Compose topology (ADR-0028)

| Service | Image | Profile |
|---|---|---|
| `postgres` | `postgres:16` (init script creates the `loan` and `payments` schemas and users) | `infra` |
| `kafka` | `apache/kafka:3.8` (KRaft, single node) | `infra` |
| `kafka-init` | plain Dockerfile sidecar: creates the topics from `infra/docker/kafka/topics.txt`, then exits | `infra` |
| `flyway-loan`, `flyway-payments` | `flyway/flyway` running the migration folders, then exiting | `infra` |
| `lgtm` | `grafana/otel-lgtm` (collector + Loki + Grafana + Tempo + Mimir), ports 3000/4317/4318 | `infra` |
| `loan-service` | Jib image, `depends_on` the healthy postgres and kafka and a completed flyway | `apps` |
| `payments-service` | Jib image | `apps` |

- **Run:** `docker compose --profile infra --profile apps up`.
- **Configuration:** services read only the env vars from `infra/CONTRACT.md`.
- **Health checks:** each service's compose healthcheck calls `/health/ready`.
- **Migrations:** compose runs Flyway as a one-off container, and the apps run with `spring.flyway.enabled=false` (ADR-0018).

## Observability (ADR-0029)

- **Traces:** from the OTel agent, covering HTTP, JDBC and Kafka producer/consumer. Context propagates through Kafka headers.
  - The outbox stores `traceparent` in `headers`, and the relay restores it, so a trace spans the outbox.
- **Metrics:** OTel/Micrometer through OTLP. Custom metrics:
  - `outbox.unpublished.count` and `outbox.lag.seconds`;
  - `saga.state{state}` and `saga.completed.duration`;
  - `inbox.duplicates.total`.
- **Logs:** JSON to stdout (`logstash-logback-encoder`; Boot 3.3 has no built-in structured logging), carrying the trace and span IDs. The agent exports them to Loki.
- **Dashboards:** "Payment flow" (RED per endpoint, saga states, outbox lag) provisioned from `infra/docker/grafana/dashboards/`.

## Tests and checks

- **Smoke test:** `infra/docker/smoke.sh` brings compose up, runs originate → activate → pay, then checks:
  - the loan balance;
  - the saga is `COMPLETED`;
  - Tempo has a trace containing both services.
- **Images:** build in CI without a Docker daemon (Jib `build` to a local registry, or `buildTar`).

## Done when

- **Behaviour:** the smoke test passes from a clean machine with only Docker installed.
- **Release:** the `subject-p7` tag is pushed.

## ADRs

- 0027 Jib images: base, user, tags, agent
- 0028 Compose topology, profiles and one-shot migration containers
- 0029 OpenTelemetry Java agent and the `grafana/otel-lgtm` stack
