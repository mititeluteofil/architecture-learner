# ADR 0009: Loan aggregate owns the repayment schedule (annuity, monthly)

## Status
Accepted (team decision, P3, benchmark subject)

## Context
A loan needs installments to allocate payments and to measure delinquency. The schedule could be its own aggregate, a read model, or part of `Loan`.

## Options
1. The schedule is a separate aggregate.
2. The schedule is inside `Loan`.
3. The schedule is computed on demand and never stored.

## Decision
The **schedule is part of the `Loan` aggregate**. It's computed once at origination with the annuity formula (monthly, `HALF_EVEN`, scale 2, the last installment absorbing the rounding remainder) and stored. From P3 on `Loan` is a **mutable aggregate root**: commands change it and record events. The P2 immutable-copy style ends here, because the aggregate is now persisted with a version (ADR-0019).

## Consequences
- Payment application and delinquency stay consistent inside one transaction.
- A loan of at most 360 installments loads in one query; that size is acceptable.
- Rescheduling isn't in scope; it would be a new command on the aggregate.
