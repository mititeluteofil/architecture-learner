# ADR 0013: Contract-first OpenAPI with generated interfaces

## Status
Accepted (team decision, P4, benchmark subject)

## Context
The HTTP API is consumed by tests, by the smoke script, and later by payments-service clients. Code-first drifts from the docs.

## Options
1. Code-first with springdoc.
2. Contract-first: hand-written OpenAPI, generated server interfaces and DTOs.
3. Contract-first with hand-written controllers checked against the spec.

## Decision
**Contract-first.** `contracts/openapi/loan-api.yaml` (OpenAPI 3.0.3) is the source of truth. `openapi-generator-maven-plugin` (generator `spring`, `interfaceOnly=true`, `useSpringBoot3=true`, `useTags=true`) generates the interfaces and DTOs into `target/`. Controllers implement the interfaces; mappers turn DTOs into commands. Generated DTOs never enter the application layer.

## Consequences
- Changing the API means editing the YAML first.
- The generated code isn't committed.
- Money is a string amount plus a currency in the API.
