# ADR 0027: Jib images: base, user, tags, agent

## Status
Accepted (team decision, P7, benchmark subject)

## Context
The services need reproducible images without Dockerfiles, plus the OTel agent.

## Options
1. Dockerfile per service.
2. Spring Boot buildpacks.
3. Jib.

## Decision
Use **Jib** in each bootstrap module, with base `eclipse-temurin:21-jre` pinned by digest, user `1000:1000`, `-XX:MaxRAMPercentage=75`, and tags `<git-sha>` and `local`. The OTel Java agent is added via `extraDirectories` and enabled by `JAVA_TOOL_OPTIONS`, so the agent version is pinned in the POM. A plain Dockerfile is used only for the `kafka-init` sidecar.

## Consequences
- Builds need no Docker daemon in CI.
- Image layers split dependencies from classes, so rebuilds are fast.
