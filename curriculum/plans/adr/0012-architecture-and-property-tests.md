# ADR 0012: Architecture rules and property tests

## Status
Accepted (team decision, P3, benchmark subject)

## Context
The layering must hold as the codebase grows, and agents in the benchmark must not be able to break it silently. The money and schedule maths need more than example-based tests.

## Options
1. Rely on code review.
2. ArchUnit rules and jqwik properties as part of `mvn verify`.

## Decision
**ArchUnit** (`LoanArchitectureTest` and `PaymentsArchitectureTest`):
1. `..domain..` depends only on `java..` and itself.
2. `..application..` doesn't depend on `..adapter..`.
3. Adapters don't depend on each other.
4. No `org.springframework..` in domain or application.
5. Only `adapter.persistence` uses `org.springframework.jdbc`.
6. Ports are interfaces in `port.in` / `port.out`.

**jqwik**, at 1000 tries:
- the schedule's principal sums to the loan principal;
- payments never make balances negative;
- outstanding = principal − principal paid;
- `Money` addition is associative within one currency.

## Consequences
- The benchmark's quality score uses ArchUnit violations directly.
- Property failures shrink to minimal counter-examples that are worth keeping as example tests.
