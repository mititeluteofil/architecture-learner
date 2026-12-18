# ADR 0005: Records for value objects; `Loan` stays a class

## Status
Accepted (team decision, P2, benchmark subject)

## Context
P2 moves the P1 domain to Java 21. Records remove the equals/hashCode/toString boilerplate that P1 wrote by hand, but a record's state is fixed and fully public.

## Options
1. Everything as records, including `Loan`.
2. Value objects as records, `Loan` as a class.
3. Keep plain classes everywhere.

## Decision
`Money`, `LoanId`, `BorrowerId`, `InterestRate`, `Term`, `Installment` and all events are **records**, and their compact constructors check invariants. `Loan` stays a **final class**: it has identity (equality by `LoanId` only), hides its internal state, and from P3 on it changes over time (ADR-0009).

## Consequences
- Value equality comes free and is correct for value objects.
- `Loan` equality is by id only, written once by hand.
- Any accessors leaking from records are acceptable because value objects are immutable.
