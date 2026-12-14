# ADR 0025: Spring Cloud Contract for HTTP and messaging contracts

## Status
Accepted (team decision, P6, benchmark subject)

## Context
Two services must not break each other. `infra/CONTRACT.md` names Pact because it works across languages, but the benchmark subject is Java only.

## Options
1. Pact.
2. Spring Cloud Contract.
3. End-to-end tests only.

## Decision
Use **Spring Cloud Contract** (Groovy DSL in `contracts/scc/`) for both the HTTP API and Kafka messages. Producer-side tests are generated and run in `mvn verify`; consumers use the generated stubs (the Stub Runner, with the Kafka stub trigger). This deviates from the Pact recommendation in `infra/CONTRACT.md`; the deviation is accepted because the subject is Java only.

## Consequences
- Contracts sit next to the code and run in the normal build.
- If a second stack is ever added, migrate to Pact.
