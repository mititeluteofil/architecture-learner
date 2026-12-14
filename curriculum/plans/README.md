# Project plans P1–P9 (benchmark subject)

These plans turn `curriculum/masterplan.yaml` (Loan Servicing) into a buildable design. **The decisions are made already:** every choice is recorded as an ADR in [`adr/`](adr/). The team implements; it doesn't re-decide.

They are also the spec for the AI benchmark's subject codebase (`benchmark/PLAN.md` §3). Unlike the curriculum projects, the subject is complete code with no `LEARNER:` markers.

## Where the code lives

**One evolving codebase, not nine copies.** Each project builds on the previous one, and a git tag marks the end of each project (`subject-p2` … `subject-p9`). The tags are the benchmark's starting points (ADR-0008).

```text
benchmark/subject/
  pom.xml                      parent: Java 21, Spring Boot 3.3.x BOM
  contracts/                   openapi/ + events/ (JSON Schema): the single source of truth
  loan-service/
    loan-domain/               P2–P3  pure Java, no framework
    loan-application/          P3     use cases and ports
    loan-adapter-web/          P4     Spring MVC, generated from OpenAPI
    loan-adapter-persistence/  P5     JdbcClient, Flyway
    loan-adapter-messaging/    P5–P6  outbox relay, Kafka
    loan-bootstrap/            P4     Spring Boot app, wiring only
  payments-service/            P6     same module shape as loan-service
  infra/                       P5–P9  docker/ (compose, migrations), k8s/ (Helm), terraform/
```

**P1** stays where it is (`projects/p1-loan-core-java8`, Java 8). It is the learner's own work, and it is the input to P2. P2 modernises it into `loan-domain`.

## Index

| # | Plan | Days | Builds | ADRs |
|---|---|---|---|---|
| P1 | [p1-loan-core](p1-loan-core/PLAN.md) | 1–3 | Java 8 domain core (done; copied as is) | 0001–0004 |
| P2 | [p2-loan-core-modern](p2-loan-core-modern/PLAN.md) | 4–6 | Java 21 domain: records, sealed state, pattern switch | 0005–0007 |
| P3 | [p3-loan-domain-hex](p3-loan-domain-hex/PLAN.md) | 7–10 | Hexagon: aggregate, schedule, ports, events, ArchUnit, jqwik | 0008–0012 |
| P4 | [p4-loan-service-boot](p4-loan-service-boot/PLAN.md) | 11–13 | HTTP adapter, OpenAPI contract-first, Problem Details | 0013–0016 |
| P5 | [p5-loan-persistence-events](p5-loan-persistence-events/PLAN.md) | 14–16 | Postgres, Flyway, transactional outbox → Kafka | 0017–0021 |
| P6 | [p6-payments-service](p6-payments-service/PLAN.md) | 17–19 | Payments context, allocation saga, contracts | 0022–0026 |
| P7 | [p7-loan-platform-docker](p7-loan-platform-docker/PLAN.md) | 20–22 | Jib images, compose, OpenTelemetry + LGTM | 0027–0029 |
| P8 | [p8-loan-platform-k8s](p8-loan-platform-k8s/PLAN.md) | 23–25 | kind, Helm, HPA, virtual threads | 0030–0032 |
| P9 | [p9-loan-platform-cloud](p9-loan-platform-cloud/PLAN.md) | 26–29 | Terraform, LocalStack, GitHub Actions, AWS on Day 29 | 0033–0036 |

The capstone (chaos drill, Day 30) has no plan of its own. It exercises the failure paths these ADRs already define: outbox redelivery, saga compensation, pod loss.

## Fixed across all projects

- **Language and framework:** Java 21 (P2 on), Spring Boot 3.3.x, Jakarta namespace, Maven multi-module.
- **Base package:** `dev.architecturelearner.loanservicing.<service>.<layer>`.
- **Tests:** JUnit 5, AssertJ, jqwik, ArchUnit, Testcontainers, Spring Cloud Contract, PIT.
- **Runtime contract:** every service honours `infra/CONTRACT.md`: `PORT`, `/health/live`, `/health/ready`, `DATABASE_URL`, `KAFKA_BOOTSTRAP_SERVERS`, `OTEL_EXPORTER_OTLP_ENDPOINT`.
- **Definition of done per project:**
  - `mvn -f benchmark/subject verify` is green;
  - every ADR listed for the project is implemented;
  - the project's tag is pushed.

## ADR index

| ADR | Title | Project |
|---|---|---|
| [0001](adr/0001-money-currency-mismatch.md) | Money-Currency Mismatch | P1 |
| [0002](adr/0002-loan-id-constraint.md) | Loan ID Constraint | P1 |
| [0003](adr/0003-loan-construction-and-transitions.md) | Loan Construction Invariants and Status Transitions | P1 |
| [0004](adr/0004-money-rounding-rules.md) | Money Rounding Rules | P1 |
| [0005](adr/0005-records-for-value-objects.md) | Records for value objects; `Loan` stays a class | P2 |
| [0006](adr/0006-loan-state-sealed-hierarchy.md) | Loan state as a sealed hierarchy with state data | P2 |
| [0007](adr/0007-domain-exception-hierarchy.md) | Sealed domain-exception hierarchy | P2 |
| [0008](adr/0008-subject-codebase-layout.md) | Subject codebase layout: one reactor, one module per hexagon layer | P3 |
| [0009](adr/0009-loan-aggregate-owns-schedule.md) | Loan aggregate owns the repayment schedule (annuity, monthly) | P3 |
| [0010](adr/0010-ports-catalogue.md) | Ports catalogue | P3 |
| [0011](adr/0011-domain-events-in-aggregate.md) | Domain events recorded in the aggregate, pulled by the application | P3 |
| [0012](adr/0012-architecture-and-property-tests.md) | Architecture rules and property tests | P3 |
| [0013](adr/0013-contract-first-openapi.md) | Contract-first OpenAPI with generated interfaces | P4 |
| [0014](adr/0014-problem-details-error-mapping.md) | RFC 9457 Problem Details and the error mapping table | P4 |
| [0015](adr/0015-idempotency-keys.md) | Idempotency keys on POST | P4 |
| [0016](adr/0016-runtime-contract.md) | Health and configuration follow `infra/CONTRACT.md` | P4 |
| [0017](adr/0017-jdbc-no-orm.md) | Spring `JdbcClient` with hand-written mapping, no ORM | P5 |
| [0018](adr/0018-flyway-migrations.md) | Flyway, migrations under `infra/docker/db/migrations/<service>/` | P5 |
| [0019](adr/0019-optimistic-locking.md) | Optimistic locking with a version column | P5 |
| [0020](adr/0020-transactional-outbox-polling-relay.md) | Transactional outbox with an in-process polling relay | P5 |
| [0021](adr/0021-event-envelope-topics.md) | Event envelope, topics and keys | P5 |
| [0022](adr/0022-payments-bounded-context.md) | Payments is a separate bounded context owning its schema | P6 |
| [0023](adr/0023-orchestrated-allocation-saga.md) | Orchestrated saga for payment allocation | P6 |
| [0024](adr/0024-kafka-consumers-inbox.md) | Kafka consumers: inbox dedupe, retries, dead-letter topics | P6 |
| [0025](adr/0025-spring-cloud-contract.md) | Spring Cloud Contract for HTTP and messaging contracts | P6 |
| [0026](adr/0026-allocation-waterfall.md) | Allocation waterfall and overpayment refund | P6 |
| [0027](adr/0027-jib-images.md) | Jib images: base, user, tags, agent | P7 |
| [0028](adr/0028-compose-topology.md) | Compose topology, profiles and one-shot migration containers | P7 |
| [0029](adr/0029-otel-agent-lgtm.md) | OpenTelemetry Java agent and the `grafana/otel-lgtm` stack | P7 |
| [0030](adr/0030-helm-charts.md) | One generic service chart plus our own platform chart, no third-party charts | P8 |
| [0031](adr/0031-autoscaling.md) | HPA on CPU for loan-service only; consumers bounded by partitions | P8 |
| [0032](adr/0032-virtual-threads.md) | Virtual threads, with the connection pool as the stated limit | P8 |
| [0033](adr/0033-aws-target.md) | AWS target: ECS Fargate, RDS, MSK Serverless, ALB | P9 |
| [0034](adr/0034-terraform-layout-localstack.md) | Terraform layout and what LocalStack can and can't cover | P9 |
| [0035](adr/0035-ci-cd-oidc.md) | GitHub Actions with OIDC and an approval-gated deploy | P9 |
| [0036](adr/0036-day-29-budget-teardown.md) | Day 29: budget alarm, same-day destroy | P9 |
