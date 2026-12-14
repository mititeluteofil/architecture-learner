# ADR 0032: Virtual threads, with the connection pool as the stated limit

## Status
Accepted (team decision, P8, benchmark subject)

## Context
Blocking JDBC and Kafka I/O with platform threads caps concurrency at the Tomcat pool size. Virtual threads remove that cap, and move the bottleneck to the database.

## Options
1. Platform threads with a tuned pool.
2. Reactive (WebFlux, R2DBC).
3. Virtual threads.

## Decision
Set **`spring.threads.virtual.enabled=true`**. The real limit is **HikariCP `maximumPoolSize`**, set by the `DB_POOL_SIZE` env var (default 10), with the budget pods × pool ≤ 80 of Postgres's 100 connections. No `synchronized` around I/O in our code; pgjdbc ≥ 42.6.

## Consequences
- Code stays plain blocking Java.
- Load tests must watch Hikari pending-connection metrics, not thread counts.
