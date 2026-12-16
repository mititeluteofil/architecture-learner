# ADR 0008: Subject codebase layout: one reactor, one module per hexagon layer

## Status
Accepted (team decision, P3, benchmark subject)

## Context
The benchmark needs one codebase that grows project by project, with tags as starting points. The curriculum's `projects/p<N>-…` layout makes a fresh module per project, which doesn't grow.

## Options
1. One module per project (curriculum style).
2. One Maven reactor at `benchmark/subject/`, one module per layer per service, evolving across projects.
3. A single module with packages per layer.

## Decision
Use **one reactor** at `benchmark/subject/`. Each service has the modules `*-domain`, `*-application`, `*-adapter-web`, `*-adapter-persistence`, `*-adapter-messaging` and `*-bootstrap`. Contracts live in `contracts/` and infrastructure in `infra/`, both inside the subject, so a benchmark workspace is self-contained. Each project ends with the git tag `subject-p<N>`.

## Consequences
- Module boundaries enforce dependency direction at compile time, and ArchUnit covers the rest.
- Paths in all later plans are relative to `benchmark/subject/`.
- The subject's `infra/` duplicates the repo-level `infra/` layout, deliberately: the benchmark copies only the subject.
