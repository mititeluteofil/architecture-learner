The plan is ready, but it can't be checked yet: there's no build in the repo today. It's saved at `C:\Users\tmititelu\.claude\plans\implement-project-p2-p2-loan-core-modern-parallel-petal.md`. I couldn't hand it over for approval with the usual exit-plan step because that tool isn't available in this session, so here is the full plan.

**Build**
- A root `pom.xml` as the parent: Java 21, imports the Spring Boot 3.3.5 BOM, and pins the compiler, surefire and resources plugins to versions already in the local Maven cache. Its only module is `loan-service/loan-domain`.
- `loan-service/loan-domain/pom.xml`: a `jar` with `<release>21</release>` and only test dependencies (JUnit Jupiter, AssertJ). The tests load the rounding vectors straight from `curriculum/vectors`, so there's one copy and it stays inside the workspace.
- A `.gitignore` with `target/`.
- If the BOM's AssertJ version (3.25.3) can't be downloaded, I'll pin the cached 3.26.3.

**Main code** (package `dev.architecturelearner.loanservicing.loan.domain`)
- **`error/`**: a sealed `DomainException extends RuntimeException` with a stable `code()`. The subtypes are `CurrencyMismatch`, `IllegalTransition(from, to)`, `InvalidAmount` and `LoanNotFound`, with codes in kebab-case (`illegal-transition`, …).
- **`model/Money`** (record):
  - Null checks, and `InvalidAmount` if the amount has more decimals than the currency allows. It never rounds on construction (ADR-0004).
  - Trailing zeros are normalised, so `10.1` and `10.10` are equal.
  - `plus`/`minus` throw `CurrencyMismatch` on different currencies. `times(factor, mode)` is the only place that rounds. Also `zero` and `isPositive`.
- **`LoanId`** (record): accepts only UUID v7. `newId()` generates v7 by hand, which replaces P1's UUID library because the module may have no main dependencies. **`BorrowerId`** is a record.
- **`LoanState`**: a sealed interface with the records `Draft`, `Active(since)`, `Delinquent(since, daysPastDue)`, `PaidInFull(on)` and `Closed(on)`.
- **`Loan`**: a final class, equal by id only, immutable (each command returns a new copy).
  - Creation: `draft(...)`.
  - Commands, each one exhaustive `switch` over the state with no `default`:

    | Command | Allowed move |
    |---|---|
    | `activate` | Draft → Active |
    | `markDelinquent` | Active → Delinquent |
    | `cure` | Delinquent → Active |
    | `applyPayment` | Active/Delinquent; reaches PaidInFull when the balance hits zero |
    | `close` | PaidInFull → Closed |

  - Every other move throws `IllegalTransition`. No `instanceof` and no `enum LoanStatus` anywhere.

**Tests**
- Ported to the new API: `MoneyTest`, `LoanIdTest`, and `LoanTest` with its nested groups. The P1 `fail("LEARNER…")` stubs become real assertions.
- New `LoanTransitionTableTest`: 25 rows (every state × every command). A summary test checks that the allowed (from, to) pairs are exactly the ADR-0003 table plus cure.
- New `MoneyRoundingVectorsTest`: runs all 15 cases from `money-rounding.json` through `Money.times`, using EUR for 2 decimals and JPY for 0. It uses a small regex parser because Jackson isn't in the local cache.
- P1's jqwik property test isn't ported; jqwik comes in P3 (ADR-0012).

**Decisions where the spec is silent or conflicts**
- **`Money` allows negative amounts.** The vectors expect `-2.345` → `-2.35`, which can't work otherwise. Positivity is checked in `Loan` instead (principal and payment must be positive, and overpaying throws `InvalidAmount`).
- **`LoanNotFound` is included.** ADR-0007 lists it, though the plan's package tree leaves it out, and the later 404 mapping (ADR-0014) needs it.
- **A non-v7 id throws `IllegalArgumentException`.** None of the four domain exceptions fits a malformed id.
- **A refused payment reports `PaidInFull` as its target**, since `applyPayment` is the only command that reaches that state.
- **Delinquent → Delinquent is refused**, because the ADR-0003 table doesn't list it.

**Verification**
- `mvn -q -B test` and `mvn -q -B verify` from the root.
- Search `loan-service/` for `instanceof` and `enum LoanStatus`; both should find nothing.
- As a throwaway check, add a sixth state to the sealed interface, confirm the build fails, then revert.

**Release:** the plan says to push a `subject-p2` tag, but this repo has no git remote, so it can't be pushed. I'll only commit and create a local tag if you ask. Before finishing I'll save one trail learning recording the decisions above and run `trail check`.

🌱 trail saved ~2,200 tokens this turn (1 call)