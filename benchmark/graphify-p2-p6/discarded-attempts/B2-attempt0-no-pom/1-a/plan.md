# P2 `loan-core-modern`: implementation plan

No project files have been changed. P2 goes into a new Maven reactor at `benchmark/subject/`, with `loan-domain` as its first module.

## What the repo looks like today
- **The target doesn't exist yet:** there is no `benchmark/subject/`, so I create the reactor too.
- **P1 can't be built here:** its parent POM (`../../pom.xml`) is missing, and most of `LoanTest` is `fail("LEARNER: ...")` stubs. The spec says P1 stays where it is, so I won't touch it.
- **P1 has bugs I won't port:**
  - The constructor checks are inverted.
  - `applyPayment` throws away the subtraction result.
  - `markDelinquent` accepts a paid-in-full loan, which ADR-0003 forbids.
- **The rounding vectors are missing:** `curriculum/vectors/money-rounding.json` isn't in the repo, so I have to write it.

## Files (all new)
```text
curriculum/vectors/money-rounding.json
benchmark/subject/.gitignore                     target/
benchmark/subject/pom.xml
benchmark/subject/loan-service/loan-domain/pom.xml
  src/main/java/dev/architecturelearner/loanservicing/loan/domain/
    model/  Money LoanId BorrowerId LoanState Draft Active Delinquent PaidInFull Closed Loan
    error/  DomainException CurrencyMismatch IllegalTransition InvalidAmount LoanNotFound
  src/test/java/dev/architecturelearner/loanservicing/loan/domain/model/
    MoneyTest MoneyRoundingVectorsTest LoanIdTest LoanTest LoanTransitionTest
```

## Steps

**1. Build**
- The parent POM sets Java release 21, imports the Spring Boot 3.3.5 BOM and pins the plugin versions. All of these are in the local Maven cache.
- `loan-domain` has test-scope dependencies only: JUnit, AssertJ and Jackson (to read the vectors).
- A `testResources` entry points at `curriculum/vectors`, so the spec's file is the only copy.

**2. Errors (ADR-0007)**
- `DomainException` is an abstract sealed class with an abstract `code()` and final subtypes.
- The codes are `currency-mismatch`, `illegal-transition`, `invalid-amount` and `loan-not-found`.
- `IllegalTransition` carries `LoanState from, to`.

**3. Value objects (ADR-0001, 0002, 0004, 0005)**
- **`Money`:**
  - Too many decimals throws `InvalidAmount` instead of rounding silently. Negative amounts also throw it, as P1 rejected them.
  - Valid amounts are padded to the currency's scale, so `10.1` equals `10.10`.
  - It has `plus`, `minus`, `times(factor, mode)`, `zero` and `isPositive`. I also keep `isZero` and `compareTo`, which the ported tests need.
- **`LoanId`:** accepts UUID v7 only; other versions throw `IllegalArgumentException`. `newId()` builds the v7 value with the JDK alone.
- **`BorrowerId`:** checks for null only.

**4. State (ADR-0006)**
- `LoanState` is sealed, with the five records from the spec.
- Dates can't be null, and `daysPastDue` must be at least 1.

**5. `Loan` (ADR-0003, 0005, 0006)**
- It is a final, immutable class with a private constructor and equality by id. `draft` requires a positive principal.
- Each command is one exhaustive `switch (state)` with no `default`:

| Command | Draft | Active | Delinquent | PaidInFull | Closed |
|---|---|---|---|---|---|
| `activate` | Active | refuse | refuse | refuse | refuse |
| `applyPayment` | refuse | pay | pay | refuse | refuse |
| `markDelinquent` | refuse | Delinquent | refuse | refuse | refuse |
| `cure` | refuse | refuse | Active | refuse | refuse |
| `close` | refuse | refuse | refuse | Closed | refuse |

- **Refuse** throws `IllegalTransition(state, target)`. For payments, the target is `PaidInFull`.
- **Pay** rejects zero amounts, overpayment and the wrong currency. A zero balance moves the loan to `PaidInFull`.
- A partial payment leaves the state unchanged, so it does not cure a delinquent loan.
- On an active loan, a payment dated before `since` throws `IllegalArgumentException`, to cover P1's "received before the loan start date" test.

**6. Tests**
- **`MoneyTest` and `LoanIdTest`:** all P1 cases on the new API. "Normalised half even" becomes "excess scale is rejected". I add cases for currencies with 0 and 3 decimals.
- **`MoneyRoundingVectorsTest`:** parameterised over about 15 vectors covering all seven rounding modes, JPY and KWD. It fails if the file is missing or empty.
- **`LoanTest`:** the P1 stubs become real tests, plus `cure`, equality and immutability. Some stubs are dropped because the new API can't express them:
  - balance above principal, negative balance, mixed currencies or a chosen status at construction
  - activation before a start date
- **`LoanTransitionTest`:** all 25 (from, to) pairs against ADR-0003, plus all 25 (command, state) pairs with the exact error contents.
- **Not ported:** `MoneyPropertiesTest`. The P2 plan doesn't list it, and ADR-0012 puts jqwik in P3.

**7. Finish:** run `graphify update .`.

## Verification
1. `mvn -q -B -f benchmark/subject/pom.xml verify` is green.
2. Temporarily adding a sixth state breaks compilation in `Loan`; then I revert it.
3. In `benchmark/subject` there is no `enum LoanStatus` and no `default` branch. The only `instanceof` is the one in `Loan.equals`.
4. The module has only test-scope dependencies.
5. `git status` shows no changes under `projects/` or `spec/`.

## Points to confirm
1. **Do you have the original vectors file?** If not, I write it at the spec's path. That path is outside `benchmark/subject/`, so copying only the subject, as ADR-0008 describes, would break this test.
2. **Is it right to include `LoanNotFound`?** ADR-0007 lists it but the plan's package tree doesn't. I follow the ADR.
3. **Is the payment date rule acceptable?** After a cure, `since` is the cure date, so an earlier payment posted late would be refused. Delinquent loans get no date check.
4. **Who handles the `subject-p2` tag?** The repo has no remote, so it can't be pushed from here. I won't commit or tag unless you ask.

The plan is also saved at `C:\Users\mtoma\.claude\plans\implement-project-p2-p2-loan-core-modern-gleaming-token.md`.