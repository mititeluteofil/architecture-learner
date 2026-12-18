# Plan: port P3 (loan-domain-hex) to .NET 10 / C# 14

## Context
The workspace holds the .NET port of P2: one domain project with an immutable `Loan`. Java P3 makes `Loan` a mutable aggregate that owns its repayment schedule and records events. It also adds a `loan-application` module with use cases behind ports.

Java P3 has no HTTP, SQL, Kafka, `contracts/` or `infra/`, so I will add none of those, nor their packages. The rounding vectors file is already identical to the Java copy.

## Decisions
1. **34-digit maths:** Java computes the schedule with `DECIMAL128` (34 digits), but `decimal` holds only 28–29. I will add an internal `BigDecimal` struct that reuses the existing `ExactDecimal` helpers; the public API stays `decimal`. I prototyped the algorithm, and it matches JDK 21 on every digit for 8 test loans.
2. **Ports:** they keep their Java names with an `I` prefix (`IOriginateLoan`, `ILoanRepository`) and a nested `Command` record. They stay synchronous, and `Optional<T>` becomes `T?`.
3. **Clock:** `java.time.Clock` becomes `TimeProvider`, using the clock's own time zone as Java does.
4. **Test adapters:** the Java test-jar becomes a public `Testing/` folder in the application test project.
5. **Events:** `LoanEvent` is a closed abstract record, the same pattern as `LoanState`.
6. **Value semantics:**
   - Lists are copied, read-only and compared element by element.
   - `InterestRate` equality includes the scale (12 ≠ 12.0).
   - Domain types print in the Java record form, as in P2.

## Files to change

**Root**
- `Directory.Packages.props`: add `FsCheck.Xunit` 3.6.0.
- `LoanServicing.slnx`: add the two application projects.

**`loan-service/src/LoanServicing.LoanDomain`**
- **`Model/` (new):** `BigDecimal` (internal), `InterestRate`, `Term`, `PaymentId`, `Installment`, `InstallmentAllocation`, `PaymentApplication`, `RepaymentSchedule` and a small list helper.
- **`Event/` (new):** `LoanEvent` and its seven events.
- **`Service/` (new):** `ScheduleCalculator` and `DelinquencyPolicy`.
- **`Model/Money.cs`:** add `ConvertTo` and an internal 34-digit `Times`.
- **`Model/Loan.cs` (rewrite):**
  - Add `Originate`, `Restore`, `Activate`, `ApplyPayment`, `EvaluateDelinquency`, `Close`, `PullEvents` and `Version`.
  - Remove `Draft(...)`, `MarkDelinquent`, `Cure` and the "exceeds outstanding" error, because an overpayment is now returned as excess.
  - `ApplyPayment` checks nulls, state, date, currency, then amount, and changes nothing until all pass.

**`loan-service/src/LoanServicing.LoanApplication` (new, references only the domain)**
- **`Port/In/`:** six use-case interfaces.
- **`Port/Out/`:** `ILoanRepository`, `ILoanEventPublisher` and `IExchangeRates`.
- **`Service/`:** one service per use case. Each runs load, command, save, publish.
- **Foreign-currency payments:** convert with `HALF_EVEN` and retry once. With no rate, the original error is rethrown.

## Tests

| Java test | .NET test | Cases |
|---|---|---|
| `DomainExceptionTest`, `LoanIdTest`, `MoneyTest`, vectors | already there, unchanged | 3, 6, 13, 24 |
| `LoanTest` | `LoanTests` (rewrite) | 24 |
| `LoanTransitionTest` | `LoanTransitionTests` (rewrite) | 25 pairs |
| `MoneyConvertTest` | `MoneyConvertTests` | 2 |
| `LoanEventsTest` | `LoanEventsTests` | 5 |
| `ScheduleCalculatorTest` | `ScheduleCalculatorTests` | 10 |
| `LoanPropertiesTest` | `LoanPropertyTests` (FsCheck, 1000 tries) | 4 |
| `LoanUseCasesTest` | `LoanUseCasesTests` | 14 |
| `LoanArchitectureTest` | `LoanArchitectureTests` (NetArchTest) | 8 |

- **Extra .NET tests:** `BigDecimal` results and eight full schedules checked against JDK values (recorded in the plan file), value equality, text forms, and a check that the port rules really match all nine ports.
- **Kept from P2:** the .NET-only currency, exact-decimal and domain architecture tests.
- **Adapter rules:** they have nothing to check until P4, as in Java.

## Steps
1. Add the package, then `BigDecimal` and its tests.
2. Add the value objects, `Money.ConvertTo`, the schedule and delinquency policy, with tests.
3. Add events and rewrite `Loan`, with the loan, event, transition and property tests.
4. Add the application project, test adapters, use-case tests and architecture tests.
5. Run `graphify update .`, verify everything and write the summary.

## Verification
- `dotnet build --nologo -v q` gives no warnings (they are errors here).
- `dotnet test --nologo -v q` and `dotnet test --logger trx` are green with nothing skipped.
- The filters `~Vector`, `~Architecture` and `~Property` each select tests.
- A default method added to a port on purpose makes its rule fail; I then revert it.
- I time the property tests. If they are slow, the `Money` constructor can skip rescaling when the scale is already right.
- Nothing under `spec/` has changed, and no TODOs, stubs or `LEARNER` markers remain.

## Differences from Java to report
- **Number limits:** amounts above about 7.9e26 (at 2 decimals) overflow, and inputs keep at most 28–29 digits. This was already true in P2.
- **Dates:** `DateOnly` stops at year 9999.
- **Nulls:** a null first due date, amount or UUID can't be expressed in C#, so those single assertions have no exact counterpart. The rest of each test is ported.
- **Exception types:** the closest .NET ones are used, for example `ArgumentNullException` for `NullPointerException`.
- **`InterestRate.Monthly`:** it is internal, because it returns the 34-digit type.
- **Property tests:** FsCheck generates and shrinks cases differently from jqwik. The properties, ranges and number of tries are the same.
- **Naming and text:** ports have the `I` prefix, and command records print in C# form.

I have no open questions. The plan is also saved in `.bench/plans/port-project-p3-p3-loan-domain-hex-parallel-toucan.md`.