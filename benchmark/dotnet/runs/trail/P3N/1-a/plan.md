# Plan: port P3 `loan-domain-hex` to .NET 10 / C# 14

## Context
The workspace holds the .NET port of P2 (`LoanServicing.Loans.Domain` + tests, `LoanServicing.slnx`). In P3 the Java code (`spec/java/loan-service/{loan-domain,loan-application}`) does three things:
- `Loan` becomes a mutable aggregate. It owns an annuity `RepaymentSchedule`, applies payments with the ADR-0026 waterfall, evaluates delinquency and records `LoanEvent`s.
- Use cases sit behind driving and driven ports in a new application layer.
- ArchUnit rules and jqwik properties (1000 tries) enforce the layering and the maths.

P3 has no HTTP, DB or Kafka (those come in P4 and P5). So this port needs no Testcontainers, OpenAPI, migrations or topics, and CONTRACT.md has nothing to enforce yet.

Learning `.trail/learnings/2026-12-18-p2-domain-port-closed-hierarchy-and-bench.md` still applies:
- `LoanState` stays an abstract record with nested sealed records.
- Each switch lists all 5 states and ends with an `UnreachableException` arm.
- `RoundingMode.HALF_EVEN` maps to `MidpointRounding.ToEven`.

## Layout (ADR-0008: one project per hexagon layer)
```
loan-service/src/LoanServicing.Loans.Domain/          (existing; extended)
  Model/  Event/  Service/  Error/
loan-service/src/LoanServicing.Loans.Application/     (NEW, refs Domain only)
  Port/In/  Port/Out/  Service/
loan-service/tests/LoanServicing.Loans.Domain.Tests/  (existing; + FsCheck)
loan-service/tests/LoanServicing.Loans.Application.Tests/ (NEW, refs Domain + Application)
  Fixture/  Service/  Architecture/
```
- Add both new csproj files to `LoanServicing.slnx` with `dotnet sln add`.
- `Directory.Packages.props`: add `FsCheck` 3.x, the stack's `property_lib`. Use the plain `FsCheck` package (`Prop.ForAll` + `Check.One(Config.QuickThrowOnFailure.WithMaxTest(1000), …)` inside `[Fact]`), not FsCheck.Xunit, so it doesn't depend on the xunit version.
- Domain csproj: add `<InternalsVisibleTo Include="LoanServicing.Loans.Domain.Tests" />`. In Java, `markDelinquent` and `cure` are package-private and the domain tests call them, so in C# they become `internal`.

## Domain changes (mirror the Java P3 sources exactly)
**Model/**
- `InterestRate(decimal AnnualPercent)`: a value from 0 to 100 inclusive, otherwise `ArgumentOutOfRangeException` with the Java message.
- `Term(int Months)`: 1..360, otherwise `ArgumentOutOfRangeException`.
- `PaymentId(Guid Value)`.
- `Installment(Number, DueDate, PrincipalDue, InterestDue, PrincipalPaid, InterestPaid)`:
  - null checks;
  - `static Due(...)`;
  - `IsSettled`, `PrincipalOutstanding`, `InterestOutstanding`;
  - `internal WithPayment(interest, principal)`.
- `InstallmentAllocation(int InstallmentNumber, Money Interest, Money Principal)`.
- `PaymentApplication(PaymentId, Money Applied, Money Excess, IReadOnlyList<InstallmentAllocation> Lines)`:
  - copies the list;
  - overrides `Equals`/`GetHashCode` to compare the lines as a sequence, as Java's record equality does.
- `RepaymentSchedule(IReadOnlyList<Installment> Installments)`:
  - copies the list, and throws `ArgumentException` when it is empty;
  - `static Annuity(...)` delegates to `ScheduleCalculator`;
  - `OutstandingPrincipal()`;
  - `OldestUnsettled()` returns `Installment?`, where Java returns `Optional`;
  - sequence equality, as for `PaymentApplication`.
- `Loan`: rewrite to match Java P3.
  - Private ctor. Fields: id, borrower, principal, rate, term, mutable `Schedule`, mutable `State`, `List<LoanEvent>`, and `long Version` = 0.
  - `static Originate(id, borrower, principal, rate, term, DateOnly firstDue)`:
    - `ArgumentNullException` with param names `id`/`borrower`/`principal`/`rate`/`term`;
    - `InvalidAmount("Principal must be positive")`;
    - builds the annuity schedule, starts in `Draft`, records `LoanOriginated`.
  - `OutstandingBalance => Schedule.OutstandingPrincipal()`. `PullEvents()` copies the event list, clears it and returns the copy.
  - `void Activate`, `internal void MarkDelinquent`, `internal void Cure`, `void Close`, `PaymentApplication ApplyPayment(PaymentId, Money, DateOnly)`, `void EvaluateDelinquency(DateOnly, DelinquencyPolicy)`:
    - each is a switch over all 5 states plus an `UnreachableException` default;
    - refusals keep the Java `to` names ("Active", "Delinquent", "PaidInFull", "Closed");
    - `Refuse<T>` throws `IllegalTransition(State.GetType().Name, to)`.
  - `Pay`:
    - null checks;
    - `CurrencyMismatch` is checked before `InvalidAmount("Payment must be positive")`;
    - waterfall: oldest unsettled installment first, interest then principal, using `Min` (≤ picks the left operand);
    - records `PaymentApplied(id, paymentId, applied, excess, on)`;
    - if nothing is left unsettled, moves to `PaidInFull(on)` and records `LoanPaidInFull`.
  - `DaysPastDue = today.DayNumber - oldest.DueDate.DayNumber`. It is 0 when no installment is unsettled or when the oldest due date is not before today.
  - Equality by `Id` only, as in P2.
  - Remove the P2 immutable API (`Loan.Draft`, `WithState`, the old `Pay`), as Java did.
- `LoanState`, `Money`, `LoanId`, `BorrowerId`, `Currency`: unchanged.

**Event/** (new):
- `LoanEvent` is an abstract record with a `private protected` ctor taking `LoanId`, so the hierarchy is closed to the domain assembly (the same idiom as `DomainException`). It exposes `LoanId`.
- Sealed records: `LoanOriginated(LoanId, BorrowerId Borrower, Money Principal, InterestRate Rate, Term Term, DateOnly FirstDue)`, `LoanActivated(LoanId, On)`, `PaymentApplied(LoanId, PaymentId, Applied, Excess, On)`, `LoanDelinquent(LoanId, On, int DaysPastDue)`, `LoanCured`, `LoanPaidInFull`, `LoanClosed` (each `(LoanId, On)`).

**Service/** (new):
- `DelinquencyPolicy(int ThresholdDays)`:
  - fewer than 1 day throws `ArgumentOutOfRangeException`;
  - `static Standard = new(30)`;
  - `IsDelinquent(long d) => d >= ThresholdDays`.
- `ScheduleCalculator` (static class) follows the Java code line for line:
  - `monthlyRate = annual / 1200m`;
  - the payment is `P·r·g/(g−1)` with `g = (1+r)^n`, computed by exponentiation by squaring in `decimal`; when r = 0 it is `P/n`;
  - the payment is rounded `ToEven` to the currency digits;
  - interest per installment is `balance.Times(r, ToEven)`;
  - the last installment takes the remaining balance;
  - principal is floored at 0 and capped at the balance;
  - due dates are `firstDue.AddMonths(n-1)`. `AddMonths` clamps to month-end like Java's `plusMonths`.

## Application layer (new project, namespaces `LoanServicing.Loans.Application.Port.In|Port.Out|Service`)
**Driving ports:** each interface has a nested `sealed record Command` (or `Query`), like the Java interfaces:
- `IOriginateLoan.Originate(Command(BorrowerId, Money, InterestRate, Term, DateOnly FirstDue)) : LoanId`
- `IActivateLoan.Activate`
- `IApplyPayment.Apply : PaymentApplication`
- `IEvaluateDelinquency.Evaluate`
- `ICloseLoan.Close`
- `IGetLoan.Get(Query) : Loan`

**Driven ports:**
- `ILoanRepository { Loan? FindById(LoanId); void Save(Loan); }`
- `ILoanEventPublisher { void Publish(IReadOnlyList<LoanEvent>); }`
- `IExchangeRates { decimal Rate(Currency from, Currency to); }`

**Clock:** `java.time.Clock` (ADR-0010) becomes the BCL `System.TimeProvider`. Every use case gets today the way Java's `LocalDate.now(clock)` does: `DateOnly.FromDateTime(clock.GetLocalNow().DateTime)`, which respects the clock's zone. A small internal extension `Today(this TimeProvider)` in `Service/` holds this one line.

**Services:** one per use case, constructor-injected, same flow as Java:
1. Load the loan, or throw `LoanNotFound(id.ToString())`.
2. Call the domain.
3. `Save`.
4. `Publish(loan.PullEvents())`.

`ApplyPaymentService` catches `CurrencyMismatch` and retries once. The conversion is `amount.Times(rate, ToEven)`, then `decimal.Round(…, targetDigits, ToEven)` into a new target `Money`.

## Tests (every Java test gets a .NET counterpart)
These Java P3 tests replace their P2 versions. The task requires porting them, so `LoanTest` and `LoanTransitionTableTest` are rewritten:

| Java | .NET |
|---|---|
| `LoanTest` (nested Construction/Activate/ApplyPayment/MarkDelinquent/Close) | `Domain.Tests/Model/LoanTest.cs` (rewrite on `Originate` and the mutable API) |
| `LoanTransitionTableTest` | rewrite: commands become `Func<Loan,Loan>` that mutate and return. Keep the P2 reflection test "every LoanState subtype is covered" |
| `LoanPaymentAllocationTest` (10 tests) | `Domain.Tests/Model/LoanPaymentAllocationTest.cs` (new) |
| `RepaymentScheduleTest` (7 tests, e.g. 10000 at 6% over 12 months → 860.66, the 1.81/360 cap, 31 Jan with no drift) | `Domain.Tests/Model/RepaymentScheduleTest.cs` (new) |
| `LoanPropertiesTest` (4 properties, 1000 tries) | `Domain.Tests/Model/LoanPropertyTest.cs`, named so verify.yaml's `FullyQualifiedName~Property` filter matches. The generators match jqwik: principal 1..1e9 cents, rate 0..100 at scale 2 (`Gen.Choose(0,10000)/100m`), term 1..360, payments a list of 0..12 values of 1..5e8 cents, associativity over the full `long` range /4, including `long.MinValue`/`MaxValue` edges |
| `MoneyTest`, `LoanIdTest`, `MoneyRoundingVectorsTest` | unchanged (identical in P3; vectors identical) |
| `UseCaseTest` (10 tests) | `Application.Tests/Service/UseCaseTest.cs`, wired by hand |
| fixtures `FixedClock`, `InMemoryLoanRepository`, `RecordingLoanEventPublisher`, `StubExchangeRates` | `Application.Tests/Fixture/*`. `FixedClock : TimeProvider` has a UTC `LocalTimeZone` and `SetDay(DateOnly)` |
| `LoanArchitectureTest` (6 ADR-0012 rules) | `Application.Tests/Architecture/LoanArchitectureTest.cs` (NetArchTest), described below |

`LoanArchitectureTest` scans `Types.InAssemblies([Domain, Application])`. In the rules, "adapter" means a `LoanServicing.Loans.Adapter*` namespace.
1. The domain depends only on `System`, itself and `Microsoft.CodeAnalysis` (compiler attributes).
2. The application does not depend on adapters. This passes vacuously for now.
3. Adapter slices don't depend on each other. Implement it as a loop over the distinct `Adapter.<X>` namespaces, so it passes vacuously.
4. The domain and application have no `Microsoft.AspNetCore` or `Microsoft.Extensions` dependency. This is .NET's equivalent of "no Spring".
5. Only `Adapter.Persistence` uses `Npgsql`/`Dapper`. This is .NET's equivalent of spring-jdbc, and passes vacuously for now.
6. Top-level types in `*.Port.In` and `*.Port.Out` are interfaces. Nested `Command`/`Query` records are excluded by filtering `!t.IsNested`.

Keep the existing `LoanDomainArchitectureTest` and add "LoanEvent subtypes are sealed".

## Steps
1. Create `src/LoanServicing.Loans.Application` and `tests/LoanServicing.Loans.Application.Tests` csproj files (same shape as the existing ones). Add them to the slnx and add the FsCheck PackageVersion.
2. Add the domain value objects, events and services, then rewrite `Loan.cs`.
3. Add the application ports and services.
4. Port the tests. Rewrite `LoanTest`/`LoanTransitionTableTest`, and add the new domain tests, the property tests, the fixtures, `UseCaseTest` and `LoanArchitectureTest`.
5. Save a trail learning on the non-obvious choices (TimeProvider for Clock, `private protected` closed events, the property-test class name for the verify filter, decimal vs DECIMAL128). Run `trail check`.

## Verification
- `dotnet build` (TreatWarningsAsErrors) and `dotnet test` from the root: everything must be green.
- `dotnet test --filter "FullyQualifiedName~Architecture"`, `"FullyQualifiedName~Property"` and `"FullyQualifiedName~Vector"`, matching verify.yaml's `arch`, `property` and `vectors` checks.
- Check the anchors: 860.66 for the known annuity, first installment interest 12.00 on 1200 at 12%, 30-day threshold.

## Known differences to report
- Java's `BigDecimal` with `DECIMAL128` (34 digits) becomes `decimal` (28 to 29 digits) in the schedule maths. Results are rounded to 2 decimals, so values only differ at a sub-1e-20 half-cent knife-edge, and the property tests cover the invariants.
- `Optional<Installment>` becomes `Installment?`.
- `java.time.Clock` becomes `TimeProvider`.
- Events are top-level records closed with a `private protected` ctor, not a sealed interface.
- Package-private becomes `internal` plus `InternalsVisibleTo`.
- The property test class is `LoanPropertyTest`, not `LoanPropertiesTest`.
