The plan is ready. I haven't edited anything. The full version is in `C:\Users\tmititelu\.claude\plans\implement-project-p3-p3-loan-domain-hex-frolicking-mccarthy.md`.

**Decision for you:** `LoanTest` and `LoanTransitionTableTest` check the P2 rule that every command returns a new, unchanged copy of the loan (`activate` returns a new instance, and overpaying throws). ADR-0009 ends that rule in P3, so these two test files can't stay as they are and still pass. I plan to update them to the new mutable `Loan` and keep the same behaviours, including the 25-row transition table. The only checks that change are the one about returning a new copy and the one where overpaying throws, which now returns the extra as "excess" (ADR-0026). The other three test files stay untouched. Say if you'd rather I handle this differently.

## Build
- **Parent `pom.xml`:** add the new `loan-service/loan-application` module, plus managed versions for jqwik 1.9.0 and archunit-junit5 1.3.0.
  - jqwik 1.9.0 is already in the local Maven cache and works with Spring Boot's JUnit version.
  - **ArchUnit is not cached**, so the first build has to download it from Maven Central.
- **`loan-domain/pom.xml`:** add jqwik for tests.
- **New `loan-application/pom.xml`:** depends on `loan-domain`, and also packages its test code as a test-jar so later modules can reuse the in-memory adapters.
- **`.gitignore`:** add `.jqwik-database`.

## Domain (`loan-domain`)
- **New value types in `model`:** `InterestRate` (0 to 100), `Term` (1 to 360 months), `PaymentId`, `Installment`, `RepaymentSchedule`, `InstallmentAllocation`, `PaymentApplication`. Invalid input throws `IllegalArgumentException` like `LoanId` does, because ADR-0007 fixes the set of domain exceptions.
- **`Loan` becomes a mutable aggregate:**
  - `originate(...)` replaces `Loan.draft`, builds the schedule and records `LoanOriginated`.
  - `activate` and `close` keep their current state checks, change the loan in place and record an event.
  - `applyPayment` follows ADR-0026: for the oldest unpaid installment first, pay interest, then principal. It returns `applied`, `excess` and per-installment lines. The loan becomes `PaidInFull` once every installment is settled.
  - `evaluateDelinquency` marks an `Active` loan delinquent at 30 or more days past due, and cures a `Delinquent` one when it drops below that. In any other state it does nothing.
  - `markDelinquent` and `cure` become package-private.
  - Also: `pullEvents()`, and `version()` (starts at 0; P5 manages it).
- **`event`:** a sealed `LoanEvent` with the seven event records from the spec.
- **`service`:**
  - `ScheduleCalculator` uses the annuity formula with `HALF_EVEN` rounding to 2 decimals, and the last installment absorbs any rounding remainder.
  - Each installment's principal is capped at the remaining balance. Without that cap some inputs break: for example 1.81 over 360 months at 0% rounds the payment up to 0.01, and the payments would overshoot the principal.
  - Due dates are `firstDue.plusMonths(i-1)`, so a 31 January start doesn't drift to the 28th.
  - `DelinquencyPolicy` holds the 30-day threshold.

## Application (`loan-application`, new module)
- **Driving ports in `port.in`:** `OriginateLoan`, `ActivateLoan`, `ApplyPayment`, `EvaluateDelinquency`, `CloseLoan`, `GetLoan`. Each takes a command record nested inside the interface, so "port packages contain only interfaces" can apply to top-level classes.
- **Driven ports in `port.out`:** `LoanRepository` (`findById`, `save`), `LoanEventPublisher`, and `ExchangeRates.rate(from, to)`. `Clock` is injected directly, and no port has default methods (ADR-0010).
- **Services:** one per use case. Each loads the loan (or throws `LoanNotFound`), runs the command dated from the clock, saves the loan, then publishes `pullEvents()` (ADR-0011).
  - `ApplyPaymentService` handles a currency mismatch by fetching the exchange rate, converting the payment and retrying once (ADR-0001).
- **Test-jar fixtures:** `InMemoryLoanRepository`, `RecordingLoanEventPublisher` and a `FixedClock`.

## Tests
- **Domain unit tests:** schedule maths (a known annuity of 10,000 EUR at 6% over 12 months is 860.66 a month), payment allocation, excess on overpayment, the 29-day vs 30-day threshold, curing, and event draining.
- **jqwik properties at 1,000 tries:**
  - the installments' principal sums exactly to the loan principal;
  - payments never make any balance negative;
  - outstanding equals principal minus principal paid;
  - `Money` addition is associative (from ADR-0012).
- **`LoanArchitectureTest`:** the six ADR-0012 rules. The two adapter rules are set to pass when no matching classes exist, since there are no adapters until P4/P5.
- **Use-case tests:** each one runs against the in-memory adapters.

## Verification
- Run `mvn -q -B test` from the root, and check the reports show the jqwik properties at 1,000 tries and the ArchUnit rules running.
- Check once that the architecture test fails when a domain class imports something from Spring, then remove that import.
- Run `trail check` before committing.
- I won't push the `subject-p3` tag unless you say so.

🌱 trail saved ~1,186 tokens this turn (1 call)