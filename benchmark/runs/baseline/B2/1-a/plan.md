# Implementation plan: P2 `loan-core-modern`

I've only read the code so far: nothing has been edited, compiled or run. P2 ports the P1 domain to Java 21 as `loan-service/loan-domain`. There is no build at the workspace root yet, so it also creates the parent POM.

P1 can't be copied as is:
- The `Loan` constructor rejects positive principals.
- `applyPayment` throws away the subtraction result.
- `PAID_IN_FULL → DELINQUENT` is allowed, against ADR-0003.
- There is no borrower.
- `LoanTest` is almost all `fail("LEARNER…")` placeholders, so I'd port it by test name and write real assertions.

## Files (all new)

```text
.gitignore                          target/
pom.xml                             parent
loan-service/loan-domain/pom.xml    jar, test dependencies only
  src/main/java/dev/architecturelearner/loanservicing/loan/domain/
    model/  Money, LoanId, BorrowerId, LoanState, Draft, Active, Delinquent, PaidInFull, Closed, Loan
    error/  DomainException, CurrencyMismatch, IllegalTransition, InvalidAmount, LoanNotFound
  src/test/java/…/loan/domain/
    model/  MoneyTest, MoneyRoundingVectorsTest, LoanIdTest, BorrowerIdTest, LoanStateTest, LoanTest, LoanTransitionTest
    error/  DomainExceptionTest
```

`projects/`, `spec/` and `curriculum/` stay unchanged.

## Steps

1. **Build**
   - The parent sets Java release 21 and imports the Spring Boot 3.3.13 BOM. It doesn't inherit the Boot parent, so the domain stays framework-free.
   - Compiler, surefire, resources and jar plugin versions are pinned to the ones Boot 3.3.13 manages.
   - Test dependencies are JUnit, AssertJ and Jackson, which reads the vector file.
   - `money-rounding.json` is loaded from `curriculum/vectors` as a test resource, not copied.

2. **Errors (ADR-0007)**
   - `DomainException` is abstract and sealed, with an abstract `code()` and four final subtypes.
   - The codes are `currency-mismatch`, `illegal-transition`, `invalid-amount` and `loan-not-found`.
   - Nulls throw `NullPointerException`. Bad UUIDs, dates or day counts throw `IllegalArgumentException`.

3. **Value objects**
   - **`Money`:** never rounds on construction. Too many decimals throws `InvalidAmount`; fewer are padded, so `10.1` equals `10.10`. Only `times` rounds, using the mode passed in. `compareTo` and `isZero` are kept from P1.
   - **`LoanId`:** accepts UUID v7 only. `newId()` uses just the JDK, because P1's generator library would be a runtime dependency.
   - **`BorrowerId`:** must be non-null.

4. **State and `Loan`**
   - `Loan` is an immutable final class with a private constructor and equality by id.
   - Each command is one `switch` listing all five states, with no `default`:

   | Command | Accepted from | Result |
   |---|---|---|
   | `activate` | `Draft` | `Active` |
   | `applyPayment` | `Active`, `Delinquent` | balance reduced; `PaidInFull` at zero, otherwise same state |
   | `markDelinquent` | `Active` | `Delinquent` |
   | `cure` | `Delinquent` | `Active` |
   | `close` | `PaidInFull` | `Closed` |

   - Anything else throws `IllegalTransition(from, to)`.
   - Non-positive principals or payments, and overpayments, throw `InvalidAmount`.

5. **Tests**
   - **Ported:** `MoneyTest`, `LoanIdTest` and `LoanTest`. P1 cases the new API can't express, such as a balance above the principal, become "a draft starts with outstanding = principal".
   - **Transitions:** 25 (from, to) rows from ADR-0003. Each row runs every command and checks that `to` is reached only when allowed.
   - **Vectors:** all 15 cases through `Money.times`, using EUR for scale 2 and JPY for scale 0.

## Verification

1. Run `mvn -q -B test`, then `mvn -B verify`, from the root. The reports should show the 15 vector cases and 25 transition rows.
2. Temporarily add a sixth state, confirm compilation fails in `Loan`, then revert.
3. Search `loan-service/` for `enum LoanStatus`, `LEARNER`, `default ->` and `instanceof`. Only the one `instanceof` in `Loan.equals` may remain.
4. Run `mvn dependency:tree` to confirm test-scope dependencies only, and `git status` to confirm `projects/` is untouched.

## Choices to check

These are places where the spec conflicts or is silent. I'll go with these unless you object:

- **`LoanNotFound` is included.** ADR-0007 lists it, but the plan's package tree doesn't.
- **`Money` can be negative.** The vectors expect `-2.35`, which P1's non-negative rule makes impossible. `Loan` enforces the positive-amount rules instead.
- **Error codes are distinct.** P4 gives `CurrencyMismatch` and `InvalidAmount` the same problem type, and can still map both to it.
- **Overpayment is rejected.** `applyPayment` returns only a `Loan`, so it can't report an excess. ADR-0026 replaces this later.
- **Commands dated before the current state's date are rejected.** This comes from P1's test names. The side effect is that a payment received before a cure but entered after it is refused.
- **`MoneyPropertiesTest` is not ported.** The plan names only three test classes, and jqwik arrives in P3.
- **The `subject-p2` tag is left to you.** The repo has no remote to push to, and tagging needs a commit you haven't asked for.