---
title: "P5 persistence and outbox port: AsyncLocal tx, jsonb key order, DbUp journal, Npgsql pin"
author: Bench
date: 2026-12-18
branch: master
id: l-5bf7ba41
scope: repo
status: active
src: agent
touches:
  - Directory.Packages.props
  - loan-service/tests/LoanServicing.Loans.Host.Tests/LoanServiceFactory.cs
---

## Decided
- TransactionTemplate keeps the connection and tx in an AsyncLocal; PgClient uses it, else its own autocommit connection. AsyncLocal flows to new threads (Spring's ThreadLocal does not), so the SKIP LOCKED test starts the second relay under ExecutionContext.SuppressFlow(), or it would join the first relay's tx and lock nothing.
- idempotency_keys.response_body is jsonb, which reorders keys, so a replayed body is equal as JSON but not as text. LoanServiceEndToEndTest compares with JsonNode.DeepEquals (the only change to an existing assertion, with ProblemDetailsAdviceTest.CreateInstance passing 1L for long ctor params).
- DbUp journals in schemaversions, not flyway_schema_history; the migrations test checks that name. Same SQL files as Java, read from infra/docker/db/migrations/loan.
- Npgsql is pinned to 10.0.x: dbup-postgresql 7.0.1 needs >= 10.0.1 on net10, lower gives NU1605 (an error under warnings-as-errors).
## Watch out
- Host test factories in different classes start in parallel against one Postgres container; two DbUp runs at once fail. LoanServiceFactory migrates once in its static init and sets Loan:Migrations:Enabled=false.
- Settings for the app under test go through UseSetting; Program reads the connection string and Kafka address eagerly from builder.Configuration.
- Confluent producer has no max.block.ms; OutboxRelay bounds the ack wait with Task.Wait(sendTimeout) and throws TimeoutException.
