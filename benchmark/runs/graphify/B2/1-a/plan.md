# Plan: P2 `loan-core-modern`

P2 ports the P1 domain to Java 21 as `loan-service/loan-domain`, the first module of a new Maven reactor at the workspace root. No code has been written or built yet.

P1 stays untouched and outside the reactor. The spec says it stays where it is, its parent POM doesn't exist here, and most of its `LoanTest` is `fail("LEARNER…")` stubs. P1's `Loan` also has real bugs that I won't carry over:
- The invariant checks are inverted.
- The payment result is discarded.
- `PAID_IN_FULL → DELINQUENT` is allowed.

## Files to create

**Build**
- **`pom.xml`**: the parent, with Java 21, the Spring Boot 3.3.5 BOM import and pinned plugin versions.
- **`loan-service/loan-domain/pom.xml`**: test-scope dependencies only (JUnit 5, AssertJ, and Jackson to read the vectors).
- **`.gitignore`**: `target/`.
- **`curriculum/vectors/money-rounding.json`**: the spec names this file but it isn't in the repo, so I create it at that path.

**`error/`** (ADR-0007)
- A sealed `DomainException` with a stable `code()`.
- Its subtypes are `CurrencyMismatch`, `IllegalTransition(from, to)`, `InvalidAmount` and `LoanNotFound`.

**`model/`**
- **`Money`** (record):
  - Negative amounts, or more decimals than the currency allows, throw `InvalidAmount`; nothing is rounded silently.
  - Fewer decimals are padded, so `10.1` equals `10.10`.
  - Only `times(factor, mode)` rounds.
  - `isZero` and `compareTo` carry over from P1.
- **`LoanId`** (record): UUID v7 only. `newId()` is written by hand because P1's UUID library would be a non-test dependency.
- **`BorrowerId`** (record), and **`LoanState`** (sealed) with its five state records.
- **`Loan`**: a final class returning immutable copies, with equality by id.

Each `Loan` command is one exhaustive `switch` over all five states, with no `default`:

| Command | Draft | Active | Delinquent | PaidInFull | Closed |
|---|---|---|---|---|---|
| `activate` | Active | refuse | refuse | refuse | refuse |
| `applyPayment` | refuse | Active or PaidInFull | Delinquent or PaidInFull | refuse | refuse |
| `markDelinquent` | refuse | Delinquent | refuse | refuse | refuse |
| `cure` | refuse | refuse | Active | refuse | refuse |
| `close` | refuse | refuse | refuse | Closed | refuse |

- **Refusals:** these throw `IllegalTransition`.
- **Payments:** zero payments and overpayments throw `InvalidAmount`. A part payment on a delinquent loan leaves it delinquent; only `cure` reactivates it.
- **Invalid arguments:** a non-v7 id, `daysPastDue` below 1, or a date before the current state's date throws `IllegalArgumentException`.

**Tests**
- **`MoneyTest`, `LoanIdTest`, `LoanTest`**: ported, with every stub turned into a real assertion. Cases the new API makes impossible are replaced by checks on a new draft. "Activation before start date" is dropped because a draft has no date.
- **`LoanTransitionTest`**: all 25 (from, to) pairs, with the states read from the sealed hierarchy.
- **`MoneyRoundingVectorsTest`**: one case per JSON row, covering several rounding modes for EUR, JPY and KWD.
- **`DomainExceptionTest`**: pins the four error codes.

## Steps
1. Create the POMs and `.gitignore`.
2. Write `error/` and `model/` together, since they reference each other.
3. Add the vectors and tests.
4. Run the checks below, then `graphify update .`.

## Verification
1. `mvn -q -B verify` from the root is green, and the surefire reports show every suite ran.
2. Temporarily adding a sixth state breaks compilation; then revert it.
3. The new module's main code has no `enum LoanStatus`, no `default` branch, and only the single `instanceof` in `Loan.equals`.
4. `mvn dependency:tree` shows test-scope dependencies only.
5. `git status` shows `spec/` and `projects/` unchanged.

## For you to confirm
1. **Do you have the original `money-rounding.json`?** If not, I'll write the rows myself, so the test only checks `Money.times` against values I worked out.
2. **Is it fine to include `LoanNotFound` now?** ADR-0007 lists it but the P2 package tree doesn't. I plan to include it, unused until P3.
3. **Are separate `currency-mismatch` and `invalid-amount` codes OK?** ADR-0007 requires codes without naming them, and P4 maps both errors to `/problems/unprocessable-amount`. P4 would do that grouping.
4. **How do you want to handle the `subject-p2` tag?** There is no git remote, so it can't be pushed from here. I won't commit or tag unless you ask.

The plan is saved at `C:\Users\mtoma\.claude\plans\implement-project-p2-p2-loan-core-modern-jolly-hartmanis.md`.