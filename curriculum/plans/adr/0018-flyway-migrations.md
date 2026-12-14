# ADR 0018: Flyway, migrations under `infra/docker/db/migrations/<service>/`

## Status
Accepted (team decision, P5, benchmark subject)

## Context
`infra/CONTRACT.md` requires one source of truth for plain-SQL migrations. Two services each own a schema.

## Options
1. Hibernate DDL auto.
2. Flyway, with migrations inside each app jar.
3. Flyway, with the shared migration folder read from the filesystem.

## Decision
Use **Flyway** with plain SQL in `infra/docker/db/migrations/loan/` and `.../payments/`, named `V<NNN>__<what>.sql`. Tests and local runs use `spring.flyway.locations=filesystem:`. Deployed environments run Flyway as a one-off container or Job (ADR-0028, ADR-0030) with `spring.flyway.enabled=false` in the app. Migrations are forward-only.

## Consequences
- App start never races on migrations across replicas.
- A migration is a reviewed SQL file, never generated.
