---
title: Adapters are connected in bootstrap through small interfaces each adapter declares
author: Bench
date: 2026-12-16
branch: master
id: l-66689cc7
scope: repo
status: active
src: agent
touches:
  - loan-service/loan-adapter-web/src/main/java/dev/architecturelearner/loanservicing/loan/web/ProblemDetailsAdvice.java
  - loan-service/loan-adapter-web/src/main/java/dev/architecturelearner/loanservicing/loan/web/WebConfiguration.java
  - loan-service/loan-adapter-web/src/main/java/dev/architecturelearner/loanservicing/loan/web/idempotency/IdempotentExecutor.java
  - loan-service/loan-bootstrap/pom.xml
  - loan-service/loan-bootstrap/src/main/java/dev/architecturelearner/loanservicing/loan/bootstrap/UseCaseConfiguration.java
  - loan-service/loan-bootstrap/src/main/java/dev/architecturelearner/loanservicing/loan/bootstrap/adapter/InMemoryLoanRepository.java
  - loan-service/loan-bootstrap/src/main/java/dev/architecturelearner/loanservicing/loan/bootstrap/adapter/LoggingLoanEventPublisher.java
  - loan-service/loan-bootstrap/src/main/resources/application.yml
  - loan-service/loan-domain/src/main/java/dev/architecturelearner/loanservicing/loan/domain/error/DomainException.java
  - loan-service/loan-domain/src/main/java/dev/architecturelearner/loanservicing/loan/domain/model/Loan.java
---

## Decided
- Persistence and messaging adapters must not depend on each other, and only persistence may use Spring JDBC (ADR-0012). So each adapter declares the interface it needs and loan-bootstrap implements it: OutboxEventSerializer (persistence, backed by the messaging serializer), OutboxSource (messaging, backed by JdbcOutboxStore), and the web IdempotencyStore (backed by JdbcIdempotencyStore).
- A new Loan keeps version 0 (an existing domain test checks it); stored rows start at version 1, so the upsert inserts 1 and updates `WHERE version = expected`.
- Testcontainers 1.21.4 is imported as a BOM before Spring Boot's BOM, because the root pom imports (not inherits) Boot, so a version property is ignored.
## Tried and ruled out
- Calling the serializer or reading the outbox table directly from the other adapter: breaks the slice rule. LoanArchitectureTest in loan-application cannot see the adapters, so the real check is BootstrapArchitectureTest.
## Watch out
- A replayed 201 has no Location header: idempotency_keys has no headers column.
In the code: loan-bootstrap/.../bridge/BridgeConfiguration.java, UseCaseConfiguration.java (transactions), root pom.xml.
