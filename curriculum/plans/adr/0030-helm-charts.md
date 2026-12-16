# ADR 0030: One generic service chart plus our own platform chart, no third-party charts

## Status
Accepted (team decision, P8, benchmark subject)

## Context
Two services with the same shape, plus backing services in kind.

## Options
1. One chart per service.
2. One generic `service` chart with per-service values.
3. Third-party charts (e.g. Bitnami) for Postgres and Kafka.

## Decision
Use **one generic `charts/service`** (Deployment, Service, HPA, PDB, ConfigMap, Flyway hook Job) with `values/<service>.yaml` and the stack overlay `values-java.yaml`, plus **one small own `charts/platform`** (official `postgres:16`, `apache/kafka` KRaft, lgtm, kafka-init Job). No third-party charts: they are large and opaque, and their image licensing changed in 2025.

## Consequences
- The charts are small enough to read, which matters for the benchmark.
- We own upgrades of the backing services; acceptable for a local cluster.
