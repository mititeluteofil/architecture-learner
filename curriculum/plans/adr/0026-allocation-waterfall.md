# ADR 0026: Allocation waterfall and overpayment refund

## Status
Accepted (team decision, P6, benchmark subject)

## Context
A payment must be split across installments, interest and principal, and overpayments need a rule.

## Options
1. Principal first.
2. Interest then principal, oldest installment first.
3. Keep overpayments as credit.
4. Refund overpayments.

## Decision
**Waterfall:** for the oldest unsettled installment first, pay **interest, then principal**, then move to the next installment. Any amount left after the loan is fully paid is the **excess**, which is **refunded** by the saga. It is not kept as credit, because a credit balance would be a new ledger concept that's out of scope. When the outstanding balance reaches zero, the loan becomes `PaidInFull`. The waterfall runs in `Loan.applyPayment` (loan domain).

## Consequences
- `PaymentApplication` returns `applied`, `excess` and per-installment lines.
- Fees and penalties can later be added as a first step of the waterfall.
