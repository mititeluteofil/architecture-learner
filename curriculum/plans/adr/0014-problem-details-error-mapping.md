# ADR 0014: RFC 9457 Problem Details and the error mapping table

## Status
Accepted (team decision, P4, benchmark subject)

## Context
Errors need one shape and a stable mapping from domain errors to HTTP status.

## Options
1. Custom error JSON.
2. RFC 9457 Problem Details via Spring's `ProblemDetail`.

## Decision
Set `spring.mvc.problemdetails.enabled=true`. One `@RestControllerAdvice` switches exhaustively over the sealed `DomainException` (ADR-0007): 400 validation, 404 `LoanNotFound`, 409 `IllegalTransition` and `ConcurrentModification` (ADR-0019), 422 `CurrencyMismatch`, `InvalidAmount` and idempotency conflict. `type` is `/problems/<code>`, and the body adds a `code` extension member.

## Consequences
- Clients branch on `code`, not on message text.
- A new domain exception doesn't compile until it's mapped.
