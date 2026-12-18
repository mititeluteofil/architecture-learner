# ADR 0028: Compose topology, profiles and one-shot migration containers

## Status
Accepted (team decision, P7, benchmark subject)

## Context
Developers and the benchmark need the full system locally with one command.

## Options
1. One compose file with everything always on.
2. Profiles: `infra` and `apps`; migrations as one-shot containers.

## Decision
Use one `infra/docker/compose.yaml` with profiles **`infra`** (postgres 16, apache/kafka 3.8 KRaft, kafka-init, flyway-loan, flyway-payments, grafana/otel-lgtm) and **`apps`** (both services). Apps `depends_on` healthy postgres and kafka and *completed* flyway and kafka-init. Only `infra/CONTRACT.md` env vars are passed.

## Consequences
- Developers can run infra in compose and apps from the IDE.
- The same topology is mirrored in the P8 platform chart.
