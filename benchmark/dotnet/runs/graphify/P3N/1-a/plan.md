# Port P3 (loan-domain-hex) to .NET 10 / C# 14

## Context

The workspace holds the .NET port of P2: one project (`LoanServicing.LoanDomain`) with an immutable `Loan`.
Java P3 turns `Loan` into a mutable aggregate that owns an annuity schedule and records events, and adds a
`loan-application` module with use cases behind ports. The .NET code must reach the same behaviour, with every
Java P3 test ported.

P3 has no HTTP, SQL, Kafka, containers, `contracts/` or `infra/` in Java, so none is added. No ASP.NET, Npgsql,
DbUp, Confluent, PactNet or Testcontainers. `curriculum/vectors/money-rounding.json` already equals the Java copy.

## Decisions

1. **34-digit maths.** Java uses `MathContext.DECIMAL128`; `decimal` has 28-29 digits. Add an internal
   `BigDecimal` struct (BigInteger unscaled + scale) in `Model/`, next to `ExactDecimal`, reusing its
   `Rescale` / `Compose` / `Decompose`. Public API stays `decimal`.
   - `Add`, `Subtract`, `Multiply`: exact. `Divide(other, precision)`: guard digits plus a sticky digit, then one HALF_EVEN rounding.
   - `Pow(n, precision)`: the JDK algorithm (X3.274): left-to-right square and multiply, each step rounded to
     `precision + digits(n) + 1`, then a final rounding to `precision`.
   - Already prototyped: equal to JDK 21 on all digits for the 8 golden cases below.
2. **Ports** keep Java names with the C# `I` prefix (`IOriginateLoan`, `ILoanRepository`), with the command as a
   nested `Command` record. Synchronous, as in Java. `Optional<T>` becomes `T?`.
3. **`java.time.Clock` -> `TimeProvider`** (BCL, so no custom port). Today = date part of `GetLocalNow()`, because Java uses the clock's zone.
4. **Test-jar -> public `Testing/` folder** in `LoanServicing.LoanApplication.Tests`; later test projects can reference it.
5. **Closed event set:** `abstract record LoanEvent` with a `private protected` constructor, same pattern as `LoanState`.
6. **Java value semantics:** schedule and payment lists are copied, read-only and compared element by element;
   `InterestRate` equality includes the scale (12 != 12.0); domain types print in the Java record form, as P2 does.
   Use `Array.AsReadOnly`, not `[.. x]` on an `IReadOnlyList` (it generates a non-System type that fails the architecture rule).

## Changes

### Root
- `Directory.Packages.props`: add `FsCheck.Xunit` 3.6.0 (supports xunit 2.x).
- `LoanServicing.slnx`: add the two application projects. Version stays `0.2.0-SNAPSHOT`, as in the Java pom.

### `loan-service/src/LoanServicing.LoanDomain`
- **New `Model/`:** `BigDecimal` (internal), `InterestRate`, `Term`, `PaymentId`, `Installment`, `InstallmentAllocation`, `PaymentApplication`, `RepaymentSchedule`, plus a small internal list-copy/equality helper.
- **New `Event/`:** `LoanEvent`, `LoanOriginated`, `LoanActivated`, `PaymentApplied`, `LoanDelinquent`, `LoanCured`, `LoanPaidInFull`, `LoanClosed`.
- **New `Service/`:** `ScheduleCalculator`, `DelinquencyPolicy`.
- **`Model/Money.cs`:** add `ConvertTo` (rate <= 0 -> `InvalidAmount`) and an internal `Times(BigDecimal, RoundingMode)`.
- **`Model/Loan.cs`:** rewrite.
  - Add `Originate`, `Restore`, `Activate`, `ApplyPayment`, `EvaluateDelinquency`, `Close`, `PullEvents`, `Rate`, `Term`, `Schedule`, `Version`.
  - Remove `Draft(...)`, `MarkDelinquent`, `Cure` and the "exceeds outstanding" error: overpayment is now `Excess`.
  - `ApplyPayment` check order: nulls, state, date, currency, positive. Nothing mutates before all checks pass.
  - Version: +1 per recorded event, and +1 when only the days past due change (no event).

### `loan-service/src/LoanServicing.LoanApplication` (new; references LoanDomain only)
- `Port/In/`: `IOriginateLoan`, `IActivateLoan`, `IApplyPayment`, `IEvaluateDelinquency`, `ICloseLoan`, `IGetLoan`.
- `Port/Out/`: `ILoanRepository`, `ILoanEventPublisher`, `IExchangeRates`.
- `Service/`: one sealed service per port, plus internal `LoanLookup` ("Loan {id} not found") and a `Today()` extension on `TimeProvider`.
- Order in each command: load, command, save, publish. `ApplyPaymentService` catches `CurrencyMismatch`, converts HALF_EVEN, retries once; with no rate it rethrows the original.

### Tests
| Java | .NET | Cases |
|---|---|---|
| `DomainExceptionTest`, `LoanIdTest`, `MoneyTest`, `MoneyRoundingVectorsTest` | already there, unchanged | 3, 6, 13, 24 |
| `LoanTest` | rewrite `Model/LoanTests.cs` | 24 |
| `LoanTransitionTest` | rewrite `Model/LoanTransitionTests.cs` | 25 pairs |
| `MoneyConvertTest` | `Model/MoneyConvertTests.cs` | 2 |
| `LoanEventsTest` | `Event/LoanEventsTests.cs` | 5 |
| `ScheduleCalculatorTest` | `Service/ScheduleCalculatorTests.cs` | 10 |
| `LoanPropertiesTest` | `Model/LoanPropertyTests.cs` (matches the `~Property` filter in `verify.yaml`) | 4, MaxTest 1000 |
| `LoanUseCasesTest`, `UseCaseTest`, `testing/*` | `LoanApplication.Tests`: `Service/`, `Testing/` | 14 |
| `LoanArchitectureTest` | `LoanApplication.Tests/Architecture/LoanArchitectureTests.cs` | 8 |

- **.NET-only tests:** `BigDecimalTests` and schedule golden values (below), value equality and text forms, a check that the port rules match 9 ports. Keep the P2 extras (`CurrencyTests`, `ExactDecimalTests`, domain `LoanArchitectureTests`).
- **Generators:** same ranges as jqwik, with the bounds mixed in, and a shrinker. `Gen.Choose` is int only, so the `Money` property builds its 0..10^12-1 range from two ints.
- **Architecture:** NetArchTest; Spring -> `Microsoft.AspNetCore` / `Microsoft.Extensions`, Spring JDBC -> `Npgsql`; "no default methods" by reflection. Adapter rules name `LoanServicing.LoanAdapterWeb`, `...Persistence`, `...Messaging` and have no subjects yet, as in Java.

Golden values from the JDK (level; first principal/interest; last principal/interest; total interest):

| Loan | Level | First | Last | Interest |
|---|---|---|---|---|
| EUR 1000.00, 12%, 3 | 340.02 | 330.02/10.00 | 336.66/3.37 | 20.07 |
| EUR 250000.00, 5%, 360 | 1342.05 | 300.38/1041.67 | 1339.75/5.58 | 233141.28 |
| EUR 123456.78, 7.35%, 347 | 859.45 | 103.28/756.17 | 851.69/5.22 | 174769.83 |
| EUR 10000000.00, 100%, 360 | 833333.33 | 0.00/833333.33 | 10000000.00/833333.33 | 299999998.80 |
| EUR 0.01, 100%, 360 | 0.00 | 0.00/0.00 | 0.01/0.00 | 0.00 |
| JPY 1000, 6%, 12 | 86 | 81/5 | 87/0 | 33 |
| EUR 9999999.99, 0.01%, 359 | 27896.96 | 27813.63/83.33 | 27895.53/0.23 | 15007.45 |
| KWD 1234.567, 3.333%, 7 | 178.332 | 174.903/3.429 | 177.836/0.494 | 13.755 |

`BigDecimalTests`: 5/1200 = 0.004166666666666666666666666666666667; (1 + that)^360 = 4.467744314006132212428070110413016;
1.0041666666666666666666666666666667^360 = 4.467744314006132212428070110413069; 2/3 = 0.6666666666666666666666666666666667.

## Steps
1. Packages, `BigDecimal`, its tests.
2. Value objects, `Money.ConvertTo`, schedule, policy, their tests.
3. Events, `Loan` rewrite, loan, event, transition and property tests.
4. Application project, test adapters, use-case and architecture tests.
5. `graphify update .`, full verification, summary.

## Verification
- `dotnet build --nologo -v q`: no warnings (warnings are errors).
- `dotnet test --nologo -v q`, then `dotnet test --logger trx`: all green, 0 skipped.
- Filters `~Vector`, `~Architecture`, `~Property` each select tests.
- Break one rule on purpose (a default method on a port), see the rule fail, then revert.
- Time the property tests. If slow, let the `Money` constructor skip rescaling when the scale is already right.
- `git status`: nothing under `spec/` changed; no `TODO`, `LEARNER` or `NotImplementedException`.

## Differences to report
- `decimal` limits: amounts above about 7.9e26 (2 decimals) throw `OverflowException`; inputs keep at most 28-29 digits. Java has no limit. Already true in P2.
- `DateOnly` stops at year 9999.
- Null `Guid`, `decimal` and `DateOnly` cannot be expressed, so the null `firstDue`, `amount` and `LoanId` assertions have no exact counterpart (the rest of those tests is ported).
- Exception types: `NullPointerException` -> `ArgumentNullException`, `IllegalArgumentException` -> `ArgumentException`, `IllegalStateException` -> `InvalidOperationException`.
- `InterestRate.Monthly` is internal, because it returns the internal 34-digit type.
- FsCheck's random cases and shrinking differ from jqwik's; properties, ranges and 1000 tries are the same.
- Port names have the `I` prefix; command records print in the C# form.
