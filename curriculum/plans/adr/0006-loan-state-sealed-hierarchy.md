# ADR 0006: Loan state as a sealed hierarchy with state data

## Status
Accepted (team decision, P2, benchmark subject)

## Context
P1 has `enum LoanStatus`. Some states carry data: since when a loan is delinquent, how many days past due, when it was closed. With an enum, that data sits in nullable fields on `Loan`.

## Options
1. Keep the enum plus nullable fields.
2. Use a sealed interface `LoanState` with one record per state.
3. Use the State pattern with behaviour in each state class.

## Decision
Use a **sealed interface `LoanState`** with records `Draft`, `Active(since)`, `Delinquent(since, daysPastDue)`, `PaidInFull(on)` and `Closed(on)`. Transitions are one exhaustive `switch (state)` per command in `Loan`, with no `default` branch. The transitions follow ADR-0003, plus `Delinquent → Active` (cure).

## Consequences
- Adding a state is a compile error everywhere it isn't handled.
- No nullable state fields remain.
- Persistence (P5) stores `state`, `state_since` and `days_past_due` columns and maps them back explicitly.
