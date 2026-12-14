# PLAN — P3 `loan-domain-hex` (days 7–10)

**Goal:**
- Make `Loan` a real aggregate that owns its repayment schedule and records domain events.
- Put use cases behind ports.
- Enforce the hexagon with ArchUnit, and the money maths with jqwik.

## Scope

- **In:**
  - the repayment schedule (annuity);
  - payment application to installments;
  - delinquency evaluation;
  - domain events;
  - driving and driven ports;
  - in-memory adapters for tests.
- **Out:** HTTP (P4), database (P5).

## Modules

| Module | Depends on | Holds |
|---|---|---|
| `loan-domain` | nothing | aggregate, value objects, events, schedule maths |
| `loan-application` | `loan-domain` | use-case interfaces (driving ports), services, driven ports |
| `loan-application` test-jar | — | in-memory `LoanRepository`, recording `EventPublisher`, fixed `Clock` |

## Package tree

```text
loan.domain.model      Loan, Installment, RepaymentSchedule, InterestRate, Term, ...
loan.domain.event      LoanEvent (sealed): LoanOriginated, LoanActivated, PaymentApplied, LoanDelinquent, LoanCured, LoanPaidInFull, LoanClosed
loan.domain.service    ScheduleCalculator (pure), DelinquencyPolicy
loan.application.port.in   OriginateLoan, ActivateLoan, ApplyPayment, EvaluateDelinquency, CloseLoan, GetLoan
loan.application.port.out  LoanRepository, LoanEventPublisher, ExchangeRates
loan.application.service   one service per use case, wired by hand in tests
```

## Key types

```java
public record InterestRate(BigDecimal annualPercent) {}            // 0 <= r <= 100
public record Term(int months) {}                                  // 1..360
public record Installment(int number, LocalDate dueDate, Money principalDue, Money interestDue,
                          Money principalPaid, Money interestPaid) { boolean isSettled(); }
public record RepaymentSchedule(List<Installment> installments) {
    static RepaymentSchedule annuity(Money principal, InterestRate rate, Term term, LocalDate firstDue);
    Money outstandingPrincipal();
    Optional<Installment> oldestUnsettled();
}

public final class Loan {
    public static Loan originate(LoanId, BorrowerId, Money principal, InterestRate, Term, LocalDate firstDue);
    public PaymentApplication applyPayment(PaymentId, Money amount, LocalDate on); // ADR-0026 order: interest then principal, oldest first
    public void evaluateDelinquency(LocalDate today, DelinquencyPolicy policy);
    public List<LoanEvent> pullEvents();                                         // ADR-0011
    public long version();                                                       // used by P5 (ADR-0019)
}
public record PaymentApplication(PaymentId paymentId, Money applied, Money excess, List<InstallmentAllocation> lines) {}
```

From P3 on, `Loan` is a mutable aggregate root: methods change its state and record events. ADR-0009 explains why the P2 immutable-copy style ends here.

## Tests

- **Unit:** schedule maths, allocation, the delinquency threshold (30 days past due → `Delinquent`).
- **jqwik properties (ADR-0012):**
  - the installments' principal sums exactly to the loan principal;
  - applying payments never makes any balance negative;
  - the outstanding balance always equals principal minus principal paid.
- **ArchUnit (ADR-0012):** the rules in `LoanArchitectureTest`.
- **Use-case tests:** run against the in-memory adapters.

## Done when

- **Tests:** all ArchUnit rules and jqwik properties pass with 1000 tries.
- **Release:** the `subject-p3` tag is pushed.

## ADRs

- 0008 Subject codebase layout: one reactor, one module per hexagon layer
- 0009 Loan aggregate owns the repayment schedule (annuity, monthly)
- 0010 Ports catalogue
- 0011 Domain events recorded in the aggregate, pulled by the application
- 0012 Architecture rules and property tests
