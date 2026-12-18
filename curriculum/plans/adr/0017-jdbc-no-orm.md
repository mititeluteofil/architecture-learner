# ADR 0017: Spring `JdbcClient` with hand-written mapping, no ORM

## Status
Accepted (team decision, P5, benchmark subject)

## Context
The aggregate is a mutable class with a child collection (installments) and a sealed state. JPA would need annotations on the domain, or a parallel entity model.

## Options
1. JPA/Hibernate with separate entities.
2. Spring Data JDBC.
3. Spring `JdbcClient` with explicit SQL and mappers.
4. jOOQ.

## Decision
Use **`JdbcClient`** (Spring 6.1) in `loan-adapter-persistence`. Saving is an upsert of `loans` with a version check (ADR-0019), then a delete-and-insert of changed installments. Loading is two queries. The mapping is hand-written in `LoanRowMapper`.

## Consequences
- The domain needs no annotations.
- SQL is visible and reviewable.
- More mapping code to maintain, and so more code for benchmark agents to navigate. That's intended.
