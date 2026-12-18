# P2 `loan-core-modern`: implementation plan

I've made no changes except the plan file. P2 becomes a new module, `benchmark/subject/loan-service/loan-domain`, following the P2 plan, ADRs 0001–0007 and the ADR-0008 layout.

**What I found in the repo**
- Only `projects/p1-loan-core-java8` exists. There is no `benchmark/`, no root `pom.xml` and no `curriculum/vectors/money-rounding.json`, so P2 has to create the reactor and the vectors file.
- P1 can't be built here because its parent POM is missing. All but one of the `LoanTest` cases are `fail("LEARNER…")` stubs. I leave P1 untouched, as the README says.
- P1's `Loan` contradicts the ADRs:
  - The principal and balance checks are inverted.
  - The payment result is discarded.
  - `PAID_IN_FULL → DELINQUENT` is allowed.
  - Delinquent loans can't take payments.

  I therefore port the intent from the ADRs and test names, not the method bodies.

## Files (all new)

```text
curriculum/vectors/money-rounding.json
benchmark/subject/.gitignore                       target/
benchmark/subject/pom.xml                          parent + reactor
benchmark/subject/loan-service/loan-domain/pom.xml
  src/main/java/dev/architecturelearner/loanservicing/loan/domain/
    model/  Money LoanId BorrowerId LoanState Draft Active Delinquent PaidInFull Closed Loan
    error/  DomainException CurrencyMismatch IllegalTransition InvalidAmount LoanNotFound
  src/test/java/dev/architecturelearner/loanservicing/loan/domain/
    model/  MoneyTest MoneyRoundingVectorsTest LoanIdTest LoanTest LoanTransitionTest
    error/  DomainExceptionTest
```

## Steps

**1. Maven**
- The parent imports the Spring Boot 3.3.13 BOM. It pins the compiler plugin (3.13.0, `<release>21</release>`) and surefire (3.2.5).
- `loan-domain` has only test dependencies: JUnit 5, AssertJ, and Jackson to read the vectors.
- A `<testResource>` entry points at `curriculum/vectors`.

**2. Errors (ADR-0007)**

`DomainException` is an abstract sealed class with a `code()` method and final subtypes:

| Type | Carries | `code()` |
|---|---|---|
| `CurrencyMismatch` | expected and actual currency | `currency-mismatch` |
| `IllegalTransition` | `LoanState from`, `Class<? extends LoanState> to` | `illegal-transition` |
| `InvalidAmount` | message | `invalid-amount` |
| `LoanNotFound` | `LoanId` | `loan-not-found` |

**3. Value objects**
- **`Money`:**
  - It never rounds in the constructor. Too many decimals or a negative amount throws `InvalidAmount`; fewer decimals are padded, so `10.1` equals `10.10`.
  - It has `plus`, `minus`, `times(factor, mode)`, `zero` and `isPositive`. `minus` below zero throws `InvalidAmount`.
  - I also keep P1's `isZero` and `compareTo`, because they have P1 tests and `Loan` needs them.
- **`LoanId`:** accepts UUID v7 only and otherwise throws `java.lang.IllegalArgumentException`. `newId()` builds the v7 value by hand, because the plan bans runtime dependencies. `toString()` returns the UUID string.
- **`BorrowerId`:** null check only.

**4. State (ADR-0006)**
- A sealed `LoanState` with five records and null-checked dates.
- `Delinquent` requires `daysPastDue >= 1`.

**5. `Loan`**
- It is a final class with a private constructor and equality by `id` only. Every command returns a new instance.
- `draft` requires a positive principal and sets the outstanding balance to it.
- Each command is one `switch` naming all five states, with no `default`:

| Command | Accepted from | Result |
|---|---|---|
| `activate` | `Draft` | `Active(on)` |
| `applyPayment` | `Active`, `Delinquent` | balance reduced, same state; `PaidInFull(on)` at zero |
| `markDelinquent` | `Active` | `Delinquent(on, days)` |
| `cure` | `Delinquent` | `Active(on)` |
| `close` | `PaidInFull` | `Closed(on)` |

- Anything else throws `IllegalTransition`. A refused payment reports `to = PaidInFull`.
- `applyPayment` also rejects:
  - zero amounts and overpayments (`InvalidAmount`)
  - another currency (`CurrencyMismatch`)
  - a date before the current state's `since` (`IllegalArgumentException`)

**6. Vectors**
- About 15 hand-computed rows of `{amount, currency, factor, mode, expected}`.
- They cover ties in both directions, the other rounding modes, an exact product, JPY (0 decimals) and KWD (3 decimals).

## Tests

- **`MoneyTest`:** all 13 P1 cases. The "normalised using half even" case becomes "excess scale is rejected" plus "lower scale is padded".
- **`LoanIdTest`:** all 7 P1 cases, using fixed UUID literals, plus a check that `newId()` sets the right UUID variant.
- **`LoanTest`:** real bodies for the P1 cases, plus cure, id-only equality and immutability.
  - Four construction cases can no longer be expressed through `draft`, so one test of the draft's initial state replaces them.
  - "Activation before start date" is dropped, because `Draft` has no date.
- **`LoanTransitionTest`:** a table of all 25 (from, to) pairs, 6 allowed. Refused pairs also check the exception's `from` and `to`. The table is compared with the sealed type's permitted subclasses.
- **`MoneyRoundingVectorsTest`:** driven by the JSON, and fails if the file is missing or empty.
- **`DomainExceptionTest`:** pins the four codes and includes an exhaustive `switch`.

## Verification

1. `mvn -B -f benchmark/subject/pom.xml verify` is green, with all 25 pairs and every vector executed.
2. Temporarily adding a sixth state breaks compilation in `Loan`; then I revert it.
3. A search of the main sources finds no `enum LoanStatus`, `default ->`, `LEARNER` or framework imports. The only `instanceof` is the one in `Loan.equals`.
4. `dependency:tree` shows only test-scoped dependencies.
5. `git status` shows new files only under `benchmark/` and `curriculum/`.

## Spec gaps and how I resolve them

1. **`LoanNotFound`** is in ADR-0007 but not in the plan's package tree. I include it, because the README requires every listed ADR to be implemented. Nothing throws it until P3.
2. **`newId()` or `random()`:** I use the P2 plan's name, not ADR-0002's.
3. **Missing vectors file:** I write it at the path the plan names. If you have the original, use that instead; the test may need its field names adjusted.
4. **Vectors sit outside `benchmark/subject`:** this follows the plan, but copying only the subject would break that test.
5. **`MoneyPropertiesTest` is not ported:** the plan names only three P1 tests, and ADR-0012 puts jqwik in P3.
6. **`subject-p2` tag:** it needs a commit and a remote, and no remote is configured. I won't commit or tag unless you ask.
7. **`mvn -q -B test` from the repo root** fails today and will still fail, because there is no root POM. Use the `-f benchmark/subject/pom.xml` form.

The plan is also saved at `C:\Users\emarcu\.claude\plans\implement-project-p2-p2-loan-core-modern-groovy-otter.md`.