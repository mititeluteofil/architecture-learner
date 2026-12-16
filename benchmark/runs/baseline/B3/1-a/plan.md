# P3 `loan-domain-hex`: implementation plan

I've read the spec, the ADRs and all the existing code. I changed no project files and haven't run the build, so a green baseline is the first step.

## Needs your OK: two existing test files must change
CLAUDE.md says not to modify existing tests unless the task says so. ADR-0009 ends the immutable-copy style, so `LoanTest` and `LoanTransitionTest` can't compile or hold as written:
- **API:** they call `Loan.draft(...)` and chain returned copies, but P3 has `originate(...)` and commands that change the loan in place.
- **Immutability:** two tests assert that the original loan is unchanged. They become "the command changes the loan in place".
- **Overpayment:** one test expects overpayment to be rejected. Under ADR-0026 it becomes "the surplus is returned as excess".

I'll port every other scenario in those two files and leave the other six test classes alone.

## Step 1: Build
- **`pom.xml`:** add the `loan-service/loan-application` module and manage versions for `loan-domain`, jqwik 1.9.0 and `archunit-junit5` 1.3.0. Newer jqwik needs a later JUnit Platform than Boot 3.3.13 manages.
- **`loan-domain/pom.xml`:** add jqwik at test scope only. A `junit-platform.properties` test resource keeps the jqwik database under `target/`.
- **`loan-application/pom.xml` (new):** depends on `loan-domain`, and builds a test-jar containing only `**/application/testing/**`.

## Step 2: Domain (`loan-domain`)

**`domain.model`, new records**

| Type | Rules |
|---|---|
| `InterestRate` | 0 to 100 |
| `Term` | 1 to 360 |
| `PaymentId` | non-null UUID |
| `Installment` | one currency, 0 ≤ paid ≤ due, `isSettled()` |
| `RepaymentSchedule` | `annuity`, `outstandingPrincipal`, `oldestUnsettled`, `daysPastDue`, package-private `allocate` |
| `InstallmentAllocation`, `PaymentApplication` | allocation lines, applied amount and excess |

**`domain.service`**
- **`ScheduleCalculator` formula:** payment = principal × `qⁿ / (1 + q + … + qⁿ⁻¹)`, where `q` is 1 + the monthly rate. This also covers a 0% rate without dividing by zero.
- **Rounding:** it uses the existing `Money.times(…, HALF_EVEN)`. Principal per installment is capped at the remaining balance, and the last installment takes the remainder.
- **Due dates:** always counted from `firstDue`, so a loan due on the 31st doesn't drift.
- **`DelinquencyPolicy`:** delinquent at 30 or more days past due.

**`domain.event`**
- A sealed `LoanEvent` with the seven records from the spec.
- Each carries its business date except `LoanOriginated`, because `originate` takes no date.

**`Loan` (rewrite)**
- `originate`, `activate`, `applyPayment`, `evaluateDelinquency` and `close` change the loan and record events. Each state-dependent command keeps one exhaustive `switch`.
- `markDelinquent` and `cure` are no longer public; `evaluateDelinquency` drives both.
- `outstanding()` is derived from the schedule, so there is no second balance to keep in sync.
- A payment is fully calculated before anything is assigned, so a rejected one leaves the loan untouched.
- `pullEvents()` returns the events and clears the list. `version()` is 0 for a new loan.

## Step 3: Application (`loan-application`)
- **`port.in`:** the six use-case interfaces, each with `handle(Command)` and a nested `Command` record.
- **`port.out`:** `LoanRepository`, `LoanEventPublisher`, and `ExchangeRates` (returns an `Optional` rate).
- **`service`:** one class per use case. Commands load the loan or throw `LoanNotFound`, run, save, then publish `pullEvents()`. Dates come from an injected `Clock`, except a payment's date, which comes from its command.
- **Currency mismatch (ADR-0001):** `ApplyPaymentService` catches it, converts and retries once. With no rate available, it rethrows the original error and saves nothing.
- **Test-jar:** `InMemoryLoanRepository`, `RecordingLoanEventPublisher`, `FixedClock`.

## Step 4: Tests

| Tests | Cover |
|---|---|
| `ScheduleCalculatorTest` | known annuity figures, 0% rate, one-month term, JPY, month-end dates, tiny principal over 360 months |
| `InterestRateTest`, `TermTest`, `InstallmentTest` | bounds and invariants |
| `LoanPaymentTest` | interest before principal, oldest first, excess, no change on rejection |
| `LoanDelinquencyTest` | 29 and 30 days, cure, re-evaluation |
| `LoanEventsTest` | events and their order per command |
| `LoanTest`, `LoanTransitionTest` | ported, with all 25 transition rows kept |
| `LoanPropertiesTest`, `MoneyPropertiesTest` | the four ADR-0012 properties at 1000 tries |
| One test per service | happy path, not found, a failed save publishes nothing, currency conversion |
| `LoanArchitectureTest` | the six ADR-0012 rules; the adapter-isolation rule allows an empty match until P4 |

## Choices where the spec is silent
- **Cure:** happens at the next evaluation, once days past due drop below 30. A payment alone doesn't cure, because `applyPayment` receives no policy.
- **Re-evaluating a delinquent loan:** updates `daysPastDue`, keeps `since` and records no event.
- **Evaluating a `Draft`, `PaidInFull` or `Closed` loan:** does nothing.
- **`EvaluateDelinquency`:** takes one loan id, because ADR-0010 gives the repository no "find all". P4's `/delinquency-runs` will need ids supplied or a new ADR.
- **Early payments:** also cover future installments' scheduled interest, since ADR-0026 has no rebate.

## Verification
1. Run `mvn -q -B test` before editing, for the baseline.
2. Run `mvn -q -B -pl loan-service/loan-domain test` after step 2.
3. Run `mvn -B verify` at the end. Check that each property ran 1000 tries, the ArchUnit rules ran, and the test-jar holds only the `testing` package.
4. Add a forbidden import temporarily, confirm `LoanArchitectureTest` fails, then revert it.
5. Run `git status` to confirm there are no stray files.

The spec's "done" list includes pushing the `subject-p3` tag. I won't commit, tag or push unless you ask.

The plan is also saved at `C:\Users\emarcu\.claude\plans\implement-project-p3-p3-loan-domain-hex-zippy-starlight.md`.