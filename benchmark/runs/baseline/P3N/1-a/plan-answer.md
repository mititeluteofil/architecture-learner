This is the plan for porting P3. Nothing has been changed except the plan file at `.bench/plans/port-project-p3-p3-loan-domain-hex-giggly-bumblebee.md`. P3 covers only the domain and application layers, so this step adds no HTTP, SQL, event schemas or topics.

## Context
P3 changes the P2 domain in two big ways:
- **`Loan` becomes a mutable aggregate.** It owns an annuity repayment schedule, applies payments interest-first and oldest installment first, evaluates delinquency, records events for the application to pull, and carries a `Version`.
- **An application layer is added.** It has 6 use-case interfaces (driving ports), 3 driven ports, one service per use case, in-memory test adapters, the architecture rules and the property tests.

## Schedule maths must match Java exactly
Java's `ScheduleCalculator` keeps 34 significant digits and multiplies exactly before it rounds. .NET `decimal` holds only 28–29 digits, so some results come out different.

For example, a principal of 1.20 EUR at 5%: Java's first interest is **0.01**, but plain `decimal` gives **0.00**. The extra digits that tip the value above the half-cent are lost, so it lands exactly on the half-cent and rounds to even.

To avoid this, I'll add a small **internal** helper, `Domain/Service/ExactDecimal.cs`. It uses `BigInteger` and does only what the calculator needs: exact add and multiply, multiply and divide rounded half-to-even at 34 digits, and rounding to the currency's decimals. It uses only `System.*` types, so the domain stays free of packages. One extra test pins the 1.20 EUR case.

## Projects
| Project | References | Holds |
|---|---|---|
| `src/LoanService.Domain` (existing) | — | new `Model` types (`Installment`, `RepaymentSchedule`, `InterestRate`, `Term`, `PaymentId`, `PaymentApplication`, `InstallmentAllocation`), `Event/` (closed `LoanEvent` hierarchy with 7 events), `Service/` (`ScheduleCalculator`, `DelinquencyPolicy`, `ExactDecimal`); `Loan` rewritten |
| `src/LoanService.Application` (new) | Domain | `Port.In` (`IOriginateLoan` … `IGetLoan`, each with a nested `Command` record), `Port.Out` (`ILoanRepository`, `ILoanEventPublisher`, `IExchangeRates`), `Service/*Service` |
| `tests/LoanService.Application.Testing` (new library) | Application | in-memory repository, recording publisher, `FixedClock`; this replaces the Maven test-jar |
| `tests/LoanService.Application.Tests` (new) | Application, Application.Testing | the service tests and `Architecture/LoanArchitectureTest` |
| `tests/LoanService.Domain.Tests` (existing) | adds FsCheck and FsCheck.Xunit 3.x | the new domain tests and properties |

All projects go into `LoanServicing.slnx`. FsCheck is the only new package; NetArchTest is already referenced.

## Key mappings
- **Types:** `Clock` becomes `TimeProvider`, `LocalDate` becomes `DateOnly`, `BigDecimal` becomes `decimal`, and `Optional<T>` becomes a nullable `T?`.
- **Getting "today":** `DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime)`, which uses the provider's time zone the way `LocalDate.now(clock)` does.
- **`Loan` API:** `Originate`, `Activate`, `ApplyPayment` (returns `PaymentApplication`, with any overpayment returned as excess), `EvaluateDelinquency`, `Close`, `PullEvents`, `Version`. Every rejected command leaves the loan and its events unchanged.
- **Equality:**
  - `RepaymentSchedule` and `PaymentApplication` compare their lists element by element, like Java's `List.equals`.
  - `InterestRate` equality also compares the number of decimals, like `BigDecimal.equals`.
- **Currency conversion in `ApplyPaymentService`:** if the payment currency differs, it looks up a rate, converts with half-to-even rounding and retries once. With no rate, it rethrows the original `CurrencyMismatch` and nothing is saved or published.
- **Architecture test:** the six ADR-0012 rules, written with NetArchTest. It checks every `LoanService.*.dll` in the test output except test projects, so adapters added later are covered automatically.

## Tests
- Every Java test gets a .NET test with the same name in snake_case. The properties run 1000 tries each, with the same input ranges as jqwik.
- **Two existing tests have to be rewritten:** `LoanTest.cs` and `LoanTransitionTest.cs`. The P2 `Loan` API they call (`Draft`, `MarkDelinquent`, `Cure`, returning a new copy) no longer exists in P3. They get the Java P3 test content.
- All other P2 tests stay unchanged.

## Verification
1. `dotnet build` at the root, with no warnings (warnings are errors in this solution).
2. `dotnet test` at the root: all green, including the P2 tests, the properties and the architecture tests.
3. Count check: every Java P3 test has a .NET counterpart.

## Differences to state in the final summary
- **Types:** `Clock` became `TimeProvider` and `Optional` became nullable.
- **Null checks:** C# can't pass null for a date or a number, so those Java tests check the parameter type instead.
- **Closed hierarchies:** Java's sealed interfaces become abstract records with a restricted constructor. The compiler doesn't enforce this, so each switch ends with an "unreachable" branch.
- **Exceptions:** each Java exception maps to its nearest .NET type, for example `IllegalStateException` becomes `InvalidOperationException`.
- **Currency conversion:** it uses `decimal`, which is exact up to about 28 digits; Java's is unbounded.
- **Property tests:** FsCheck doesn't save failing examples like jqwik's example database, and the custom loan-scenario generator doesn't shrink failures.
- **Test-jar:** replaced by the `LoanService.Application.Testing` project.
- **Naming:** port interfaces use the .NET `I` prefix.