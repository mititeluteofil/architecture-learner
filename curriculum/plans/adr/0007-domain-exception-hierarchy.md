# ADR 0007: Sealed domain-exception hierarchy

## Status
Accepted (team decision, P2, benchmark subject)

## Context
ADR-0001 chose exceptions over result types for money errors. P1 grew ad-hoc exceptions, one of which shadows `java.lang.IllegalStateException`.

## Options
1. Keep the ad-hoc exceptions.
2. Use a sealed `DomainException extends RuntimeException` with a fixed set of subtypes.
3. Switch to `Result`/`Either` types.

## Decision
Use a **sealed `DomainException`** with subtypes `CurrencyMismatch`, `IllegalTransition(from, to)`, `InvalidAmount` and `LoanNotFound`. Each carries a stable `code()` string. The P1 class that shadows `IllegalStateException` is not carried over.

## Consequences
- The P4 error mapping (ADR-0014) can switch exhaustively over `DomainException`.
- The codes are stable API: they appear in Problem Details and in saga rejection reasons (ADR-0023).
