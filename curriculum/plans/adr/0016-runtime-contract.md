# ADR 0016: Health and configuration follow `infra/CONTRACT.md`

## Status
Accepted (team decision, P4, benchmark subject)

## Context
P7–P9 run the services in compose, Kubernetes and ECS. All of them expect the stack-neutral contract.

## Options
1. Spring defaults (`/actuator/health`, `SERVER_PORT`).
2. Map Spring onto the contract.

## Decision
Set `server.port=${PORT:8080}`, `management.endpoints.web.base-path=/` and `management.endpoints.web.path-mapping.health=health`, with probe groups exposed so `/health/live` and `/health/ready` work. `DATABASE_URL` is translated into the datasource by a small `DatabaseUrlEnvironmentPostProcessor` in bootstrap (from P5). Only the contract's env vars are read in deployed environments.

## Consequences
- One image runs unchanged in compose, kind and ECS.
