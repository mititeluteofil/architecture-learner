# PLAN — P2 `loan-core-modern` (days 4–6)

**Goal:** Port the P1 domain to Java 21 under the same tests, using records, sealed types and pattern-matching `switch`. This becomes `loan-service/loan-domain`, the first module of the benchmark subject.

## Scope

- **In:**
  - `Money`, `LoanId` and `BorrowerId` as records;
  - loan state as a sealed hierarchy;
  - a sealed domain-error hierarchy;
  - the P1 tests ported and kept green.
- **Out:** ports, persistence, Spring (P3+).

## Module

`benchmark/subject/loan-service/loan-domain`: packaging `jar`, `<release>21</release>`, no dependencies except test ones.

## Package tree

```text
dev.architecturelearner.loanservicing.loan.domain
  model/     Loan, LoanId, BorrowerId, Money, LoanState (sealed) + Draft, Active, Delinquent, PaidInFull, Closed
  error/     DomainException (sealed) + CurrencyMismatch, IllegalTransition, InvalidAmount
```

## Key types

```java
public record Money(BigDecimal amount, Currency currency) {
    // compact ctor: non-null, scale <= currency default fraction digits (ADR-0004: rounding passed in)
    public Money plus(Money other);                 // throws CurrencyMismatch (ADR-0001)
    public Money minus(Money other);
    public Money times(BigDecimal factor, RoundingMode mode);
    public static Money zero(Currency c);
    public boolean isPositive();
}
public record LoanId(UUID value) { /* UUID v7 only (ADR-0002) */ public static LoanId newId(); }
public record BorrowerId(UUID value) {}

public sealed interface LoanState permits Draft, Active, Delinquent, PaidInFull, Closed {}
public record Draft() implements LoanState {}
public record Active(LocalDate since) implements LoanState {}
public record Delinquent(LocalDate since, int daysPastDue) implements LoanState {}
public record PaidInFull(LocalDate on) implements LoanState {}
public record Closed(LocalDate on) implements LoanState {}

public final class Loan {          // stays a class: identity + invariants (ADR-0005)
    public static Loan draft(LoanId id, BorrowerId borrower, Money principal);
    public Loan activate(LocalDate on);
    public Loan applyPayment(Money amount, LocalDate on);
    public Loan markDelinquent(LocalDate on, int daysPastDue);
    public Loan cure(LocalDate on);               // Delinquent -> Active
    public Loan close(LocalDate on);
}
```

All transitions follow the ADR-0003 table, implemented as one exhaustive `switch` over `LoanState` (ADR-0006). There is no `default` branch: the compiler checks that every state is covered.

## Tests

- **Ported:** P1's `LoanTest`, `MoneyTest` and `LoanIdTest`, rewritten to the new API.
- **New:** a table-driven transition test covering every (from, to) pair in ADR-0003, both allowed and refused.
- **Vectors:** `curriculum/vectors/money-rounding.json` drives a parameterised `Money.times` test.

## Done when

- **Code:** no `enum LoanStatus` and no `instanceof` chains remain.
- **Exhaustiveness:** adding a sixth state breaks the build.
- **Release:** the `subject-p2` tag is pushed.

## ADRs

- 0005 Records for value objects; `Loan` stays a class
- 0006 Loan state as a sealed hierarchy with state data
- 0007 Sealed domain-exception hierarchy
