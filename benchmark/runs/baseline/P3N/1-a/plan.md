# Plan: port P3 `loan-domain-hex` to .NET 10 / C# 14

## Context
The workspace root holds the .NET port of P2: `LoanService.Domain` plus its tests, with an immutable `Loan`. P3 (spec/java, spec/p3-loan-domain-hex/PLAN.md, ADR-0008…0012) turns `Loan` into a **mutable aggregate**. The aggregate owns an annuity `RepaymentSchedule`, allocates payments with the ADR-0026 waterfall, evaluates delinquency, records `LoanEvent`s and adds `Version`. P3 also adds the **application layer**: driving ports, driven ports and one service per use case. There are in-memory test adapters, ArchUnit-style rules and jqwik-style properties. P3 has no HTTP, SQL, event schemas or topics; those come in P4 and P5.

Stack mapping (from spec/stack): xUnit + FluentAssertions, **FsCheck** for properties (`property_lib: FsCheck`) and **NetArchTest** (already referenced, 1.3.2) for architecture rules. `java.time.Clock` maps to `System.TimeProvider`, `LocalDate` to `DateOnly`, `BigDecimal` to `decimal`, and `Optional<T>` to a nullable `T?`. The Maven test-jar becomes a plain class-library project.

## Key decision: the schedule maths must match Java digit for digit
Java's `ScheduleCalculator` works at `MathContext.DECIMAL128`, which keeps 34 significant digits. It multiplies `Money` by the 34-digit factor **exactly** and only then rounds HALF_EVEN. .NET `decimal` holds only 28–29 digits, so results can differ when a value lands on a midpoint. Checked example: principal 1.20 EUR at 5%. Java computes 5/1200 = 0.004166…667 (34 digits) and 1.20 × that = 0.0050…04, which rounds to **0.01**. With `decimal` the tiny tail is lost, the product becomes exactly 0.005, and HALF_EVEN rounds it to **0.00**.
→ Add an **internal** helper `src/LoanService.Domain/Service/ExactDecimal.cs`: a readonly struct holding a `System.Numerics.BigInteger` unscaled value and an `int` scale. It needs only these operations:
- `FromDecimal` (exact);
- `Add` (exact);
- `Multiply` (exact);
- `Multiply(o, 34)`: exact product, then round to 34 significant digits HALF_EVEN;
- `Divide(o, 34)`: quotient rounded HALF_EVEN to 34 significant digits. Use `N = |u1|·10^s2`, `D = |u2|·10^s1`, `k = 34 − digits(N) + digits(D)` (add 1 if `q` comes out with 33 digits), `q = N·10^k / D`, then round on `2r` against `D`;
- `ToDecimal(scale)`, rounding HALF_EVEN.

`ScheduleCalculator` uses it for `monthly = rate/1200`, `q`, `power`, `sum` (exact add), `ratio = power/sum`, `payment = round(principal × ratio)` and `interest = round(balance × monthly)`. `Money.Times` (P2 API) stays unchanged. Only System.* is used, so the domain stays BCL-only.

## Projects / solution (add to `LoanServicing.slnx`)
| Project | Refs | Holds |
|---|---|---|
| `src/LoanService.Domain` (existing) | — | + Event, Service, new Model types |
| `src/LoanService.Application` (new, RootNamespace `LoanServicing.LoanService.Application`) | Domain | `Port.In`, `Port.Out`, `Service` |
| `tests/LoanService.Application.Testing` (new class lib, `IsPackable=false`, not a test project) | Application | `InMemoryLoanRepository`, `RecordingLoanEventPublisher`, `FixedClock` (the test-jar equivalent) |
| `tests/LoanService.Application.Tests` (new xUnit) | Application, Application.Testing | service tests, `Architecture/LoanArchitectureTest` |
| `tests/LoanService.Domain.Tests` (existing) | + FsCheck, FsCheck.Xunit | new domain tests and properties |

`Directory.Packages.props`: add `FsCheck` and `FsCheck.Xunit` at the latest 3.x version (3.6.0 is on nuget.org; FsCheck.Xunit 3.x is the xunit v2 package). No other packages are needed. Keep `nuget.config`.

## Domain changes (`src/LoanService.Domain`)
Follow the P2 conventions:
- `sealed record`s with explicit constructors where they validate;
- `ArgumentNullException.ThrowIfNull` in place of `requireNonNull`;
- `ArgumentException` / `ArgumentOutOfRangeException` in place of `IllegalArgumentException`;
- closed hierarchies as an abstract record with a `private protected` constructor;
- a `default: throw new UnreachableException()` arm in place of Java's exhaustive switch.

**Model/**
- `Money`: add `IsNegative`.
- `InterestRate(decimal AnnualPercent)`: 0..100 inclusive, else `ArgumentOutOfRangeException`. Equality is scale-sensitive, like `BigDecimal.equals`: compare value and `Scale`, and hash both.
- `Term(int Months)`: 1..360. Add `const int MaxMonths = 360`.
- `Installment(int Number, DateOnly DueDate, Money PrincipalDue, Money InterestDue, Money PrincipalPaid, Money InterestPaid)`.
  - Keep the Java check order exactly: number ≥ 1; null checks; `RequireWithin(paid, due)`, where `CompareTo` throws `CurrencyMismatch`; then dues not negative.
  - Members: `static Due(...)`, `IsSettled`, `PrincipalOutstanding`, `InterestOutstanding`, `internal WithPayment(interest, principal)`.
- `InstallmentAllocation(int InstallmentNumber, Money Interest, Money Principal)`.
- `PaymentId(Guid Value)`: `ToString` returns the GUID.
- `PaymentApplication(PaymentId, Money Applied, Money Excess, IReadOnlyList<InstallmentAllocation> Lines)`: copy the lines, and override `Equals`/`GetHashCode` to compare the lines with `SequenceEqual`, like Java's `List.equals`.
- `RepaymentSchedule(IReadOnlyList<Installment> Installments)`.
  - Copy the list. An empty list → `ArgumentException`; a mixed principal currency → `CurrencyMismatch`. Use sequence equality.
  - Members: `static Annuity(...)`, `OutstandingPrincipal`, `Installment? OldestUnsettled()`, `int DaysPastDue(DateOnly today)` (`max(0, today.DayNumber − due.DayNumber)`), `Currency`.
  - `internal Allocated Allocate(Money)` with a nested `internal sealed record Allocated(schedule, lines, excess)` implements the waterfall line for line (currency check first, `Min` helper).
- `Loan`: a rewrite of the Java P3 class.
  - `static Originate(id, borrower, principal, rate, term, firstDue)`, with null checks named `id`/`borrower`/`principal`/`rate`/`term` and `InvalidAmount` for a non-positive principal.
  - Properties: `Id`, `Borrower`, `Principal`, `Rate`, `Term`, `Schedule`, `Outstanding` (from the schedule), `State`, `Version` (long, 0).
  - `PullEvents()` returns a read-only snapshot (`ReadOnlyCollection`, so `ICollection.Add` throws `NotSupportedException`) and clears the list.
  - Commands: `Activate(on)`, `ApplyPayment(paymentId, amount, on) : PaymentApplication`, `EvaluateDelinquency(today, policy)`, `Close(on)`. Each is a switch statement exactly as in Java. Everything is computed before any field is assigned, so a rejected command changes nothing.
  - Remove the P2 `Draft`/`MarkDelinquent`/`Cure` and the immutable-copy API (ADR-0009). Keep `RequireNotBefore` (`yyyy-MM-dd` message), equality by id and `ToString`.

**Event/** (new):
- `abstract record LoanEvent` with a `private protected LoanEvent(LoanId loanId)` constructor and a `LoanId` property.
- Sealed positional records, each passing `LoanId` to the base:
  - `LoanOriginated(LoanId, BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term)`
  - `LoanActivated(LoanId, DateOnly On)`
  - `PaymentApplied(LoanId, PaymentId, Money Applied, Money Excess, DateOnly On)`
  - `LoanDelinquent(LoanId, int DaysPastDue, DateOnly On)`
  - `LoanCured(LoanId, DateOnly On)`
  - `LoanPaidInFull(LoanId, DateOnly On)`
  - `LoanClosed(LoanId, DateOnly On)`

**Service/** (new):
- `DelinquencyPolicy(int ThresholdDays)`: must be ≥ 1. `DefaultThresholdDays = 30`, `Standard()`, `IsDelinquent(days) => days >= ThresholdDays`.
- `static class ScheduleCalculator.Annuity(...)`: port the Java body, using `ExactDecimal` as described above. Due dates are `firstDue.AddMonths(n-1)`, which clamps to month end like `plusMonths`.
- `ExactDecimal` (internal).

## Application (`src/LoanService.Application`)
- **Port.In** (interfaces, each with a nested `sealed record Command`; C# allows nested types in interfaces):
  - `IOriginateLoan` (`Command(BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term, DateOnly FirstDue)` → `Loan`)
  - `IActivateLoan`, `ICloseLoan`, `IEvaluateDelinquency`, `IGetLoan` (`Command(LoanId LoanId)` → `Loan`)
  - `IApplyPayment` (`Command(LoanId, PaymentId, Money Amount, DateOnly On)` → `PaymentApplication`)
- **Port.Out**:
  - `ILoanRepository { Loan? FindById(LoanId); void Save(Loan); }`
  - `ILoanEventPublisher { void Publish(IReadOnlyList<LoanEvent>); }`
  - `IExchangeRates { decimal? Rate(Currency from, Currency to); }`
  - No default interface methods.
- **Service**: one `sealed class XxxService : IXxx` per use case, constructor-injected with null checks.
  - Flow: find, or throw `LoanNotFound(id.Value)`; run the command; `Save`; `Publish(loan.PullEvents())`.
  - "Today" is `DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime)`, which uses the provider's zone like `LocalDate.now(clock)`.
  - `EvaluateDelinquencyService` also takes a `DelinquencyPolicy`.
  - `ApplyPaymentService`: try `ApplyPayment`; on `CurrencyMismatch`, look up the rate from `amount.Currency` to `mismatch.Expected`.
    - With no rate, rethrow the original exception with `ExceptionDispatchInfo.Throw(mismatch)`.
    - Otherwise convert with `decimal.Round(amount × rate, target digits, ToEven)` and retry once.

## Test support (`tests/LoanService.Application.Testing`, namespace `…Application.Testing`)
- `InMemoryLoanRepository`: a `Dictionary` with `FailOnSave(Exception)` and `Size`.
- `RecordingLoanEventPublisher`: `Published` returns a copy.
- `FixedClock.At(DateOnly)`: returns a private `TimeProvider` subclass with `GetUtcNow` = midnight UTC and `LocalTimeZone` = UTC.

## Tests: one .NET test per Java test, same names in snake_case
**Domain.Tests:**
- **New:** `Service/ScheduleCalculatorTest`, `Service/DelinquencyPolicyTest`, `Event/LoanEventsTest`, `Model/InstallmentTest`, `Model/InterestRateTest`, `Model/TermTest`, `Model/LoanPaymentTest`, `Model/LoanDelinquencyTest`.
  - Add one parity test to `ScheduleCalculatorTest`: 1.20 EUR at 5% → interest 0.01.
- **Properties with FsCheck** (`[Property(MaxTest = 1000, Arbitrary = [typeof(…Arbs)])]`):
  - `Model/LoanPropertiesTest` covers 3 properties and uses the same generator ranges as jqwik: EUR 0.01..10,000,000.00 or JPY 1..100,000,000; rate 0.00..100.00; term 1..360; ≤ 15 payments of 1..300,000,000 units.
  - `Model/MoneyPropertiesTest`: associativity over ±1e12 cents. Build the long values from two `Gen.Choose` ints if no `long` range generator exists.
- **Rewrite** (the Java P3 tests replaced the P2 ones because `Loan`'s API changed; the task asks for this):
  - `Model/LoanTest.cs` and `Model/LoanTransitionTest.cs` get the P3 Java content: the 5 commands, with strict and lenient policies.
  - Wherever Java tests a null passed for a value-type parameter (`DateOnly`, `decimal`), the .NET test checks the parameter type instead, as P2 did.
- **Unchanged:** `MoneyTest`, `CurrencyTest`, `LoanIdTest`, `BorrowerIdTest`, `LoanStateTest`, `DomainExceptionTest`, `MoneyRoundingVectorsTest`, and the P2 `Architecture/LoanArchitectureTest`.

**Application.Tests:**
- `Service/*ServiceTest` (6 files) plus an internal `Fixtures` class.
  - `ExchangeRates` lambdas become a small stub class that counts lookups.
  - `IllegalStateException` becomes `InvalidOperationException`.
- `Architecture/LoanArchitectureTest`: the six ADR-0012 rules over the main assemblies.
  - Find them by loading every `LoanService.*.dll` in the test output directory except `*.Tests` and `*.Testing`. Assert that Domain and Application are among them.
  - Rules:
    1. Types in `…Domain*` `OnlyHaveDependenciesOn("System", "LoanServicing.LoanService.Domain")`. Filter by namespace so compiler-embedded attributes are skipped.
    2. `…Application*` must not depend on `LoanServicing.LoanService.Adapter`.
    3. Adapter slices `…Adapter.<X>` must not depend on each other. There are no adapters yet, so this passes empty, as `allowEmptyShould(true)` does in Java.
    4. Domain and Application must not depend on `Microsoft.AspNetCore`, `Microsoft.Extensions` or `Microsoft.EntityFrameworkCore`.
    5. Nothing outside `…Adapter.Persistence` depends on `System.Data` or `Npgsql`.
    6. In `…Port.In` and `…Port.Out`, `AreNotNested()` types `BeInterfaces()`.

## Verification
1. `dotnet build` at the root: 0 warnings (TreatWarningsAsErrors).
2. `dotnet test` at the root: all green, including the existing P2 tests, the 1000-try properties and the architecture tests.
3. Check the counts: every Java `@Test`/`@Property`/`@ParameterizedTest` in spec/java P3 has a .NET counterpart.
4. Optional sanity check: break a rule temporarily (for example, reference `Microsoft.Extensions` in Domain) and watch the architecture test fail, then revert.

## Differences to report in the final summary
- `Clock` → `TimeProvider`; `Optional` → nullable.
- Null checks on value-type parameters (`DateOnly`, `decimal`, `int`) can't happen in C#, so those tests check the parameter type instead.
- Sealed interfaces → closed abstract records; this is not compiler-enforced, hence the `UnreachableException` arms.
- Exception mapping: NPE → `ArgumentNullException`, IAE → `ArgumentException`, `IllegalStateException` → `InvalidOperationException`, `UnsupportedOperationException` → `NotSupportedException`.
- The FX conversion uses `decimal` multiplication, which is exact up to 28 digits; Java's is unbounded.
- FsCheck has no jqwik example database and no shrinking for the custom scenario generator.
- The test-jar becomes the `LoanService.Application.Testing` project.
- Ports follow .NET `I`-prefix naming.
