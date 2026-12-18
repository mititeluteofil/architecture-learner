The plan for P3 is ready, and nothing in the repository has been changed. I ran the schedule maths as a quick script on about 4,000 random loans: principal always summed exactly and nothing went negative.

# P3 implementation plan

Base package: `dev.architecturelearner.loanservicing.loan`.

## 1. Build
- **`pom.xml`**: add the module `loan-service/loan-application`. Manage `loan-domain`, jqwik 1.8.5 (matches Boot 3.3.5's JUnit 5.10) and ArchUnit 1.3.0.
- **`loan-domain/pom.xml`**: add jqwik as a test dependency, with no compile dependencies. A `junit-platform.properties` file keeps jqwik's database under `target/`.
- **`loan-application/pom.xml`** (new): depends on `loan-domain`, and builds a test-jar containing only `application/testing`.

jqwik and ArchUnit aren't in your local Maven repository, so the first build needs network access.

## 2. Domain (`loan-domain`)
- **`domain.model`, new records:** `InterestRate`, `Term`, `PaymentId`, `Installment`, `RepaymentSchedule`, `InstallmentAllocation` and `PaymentApplication`.
- **`domain.service`:**
  - `ScheduleCalculator` uses the annuity formula with `HALF_EVEN` at the currency's minor unit, and the last installment absorbs the remainder. Principal is capped at the remaining balance, which matters for tiny loans.
  - `DelinquencyPolicy` defaults to 30 days, inclusive.
- **`domain.event`:** sealed `LoanEvent` with the seven events in the spec.
- **`Money`:** add `convertTo(currency, rate, roundingMode)`, needed for the ADR-0001 conversion.
- **`Loan`, rewritten as a mutable aggregate:**
  - `originate` replaces `draft`.
  - `applyPayment` pays interest then principal, oldest installment first, and returns any excess. It validates everything before changing state.
  - `evaluateDelinquency` replaces the public `markDelinquent` and `cure`. It does nothing on draft, paid or closed loans.
  - `pullEvents()` and `version()` follow the spec. `restore(...)` rebuilds a stored loan without events, for the in-memory repository now and P5 later.

## 3. Application (`loan-application`)
- **`port.in`:** the six use-case interfaces, each with a nested command record.
- **`port.out`:** `LoanRepository`, `LoanEventPublisher` and `ExchangeRates`, with no default methods.
- **`service`:** one service per use case: load, run the command, `save`, then `publish(pullEvents())`. Dates come from the injected `Clock`.
- **Currency mismatch:** `ApplyPaymentService` gets a rate, converts and retries once. With no rate, the original `CurrencyMismatch` is thrown and nothing is saved.
- **Test-jar:** `InMemoryLoanRepository` (stores copies, so a forgotten `save` fails a test), `RecordingEventPublisher` and `FixedClock`.

## 4. Tests
- **Unit:**
  - schedule values, such as 1000.00 at 12% over 3 months giving principal 330.02 / 333.32 / 336.66
  - rounding ties and month-end dates
  - allocation
  - 29 versus 30 days past due, and cure
  - event order
- **jqwik, 1000 tries:** the three properties in the plan, plus associativity of `Money` addition from ADR-0012.
- **Use cases:** every service against the in-memory adapters, including nothing published if `save` fails.
- **`LoanArchitectureTest`:** the six ADR-0012 rules, plus no default methods on ports. Adapter rules may match nothing until P4 and P5.

**Existing tests that must change:** `LoanTest` and `LoanTransitionTest` assert the immutable style that ADR-0009 ends. I'll port them and keep all 25 state pairs. Two expectations change: overpayment returns an excess, and evaluating a loan with nothing due does nothing.

## 5. Order and verification
1. Build files, value objects and schedule, then `mvn -q -B test`.
2. Events, `Loan`, ported tests and properties, then `mvn -q -B test`.
3. Application module, test-jar, use-case and ArchUnit tests.
4. `mvn -q -B verify` from the root, checking the reports for 1000 tries and that the ArchUnit rules ran.
5. Add a forbidden import temporarily to confirm the ArchUnit test fails, then revert it.
6. Run `graphify update .` and confirm `spec/` is untouched.

## Worth knowing
- **Release tag:** the plan's "done" list includes pushing `subject-p3`. I've left that out because the repository has no remote and you haven't asked for a commit or tag.
- **Delinquency runs on one loan per command:** ADR-0010 gives the repository no "find all", and adding a port needs an ADR. P4's `/v1/delinquency-runs` will have to supply the loan IDs.
- **Early payoff:** paying only the outstanding principal doesn't settle an interest-bearing loan, because the scheduled interest is also due.
- **Converted payments:** `applied` and `excess` are in the loan's currency, which matters for P6 refunds.

The plan is also saved at `C:\Users\mtoma\.claude\plans\implement-project-p3-p3-loan-domain-hex-abstract-otter.md`.