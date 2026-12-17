# Plan — Port P2 `loan-core-modern` (Java 21 → .NET 10 / C# 14)

## Context
The workspace has no .NET code yet. P2 is the first project to port. The behaviour to keep is `spec/java/loan-service/loan-domain`: a framework-free domain with `Money`, `LoanId`, `BorrowerId`, a sealed `LoanState` hierarchy, the `Loan` aggregate, and a sealed `DomainException` hierarchy, plus 8 JUnit test classes. P2 has **no HTTP, events, SQL or Docker**, so OpenAPI, topics, migrations and Testcontainers do not apply yet.

The goal: one solution at the root, `dotnet build` and `dotnet test` green, every Java test mirrored, the vectors test matched by the filter `~Vector`, and the architecture test matched by `~Architecture` (`spec/stack/verify.yaml`).

## Layout (new files only; spec/ and curriculum/ untouched)
```
LoanServicing.slnx                 # the only solution file (dotnet new sln → .slnx on SDK 10.0.405)
global.json                        # sdk 10.0.100, rollForward latestFeature
Directory.Build.props              # net10.0, LangVersion 14, Nullable+ImplicitUsings enable, TreatWarningsAsErrors
Directory.Packages.props           # central package versions
.gitignore                         # bin/ obj/ TestResults/ .vs/
nuget.config                       # kept as is
src/LoanService.Domain/LoanService.Domain.csproj      # no PackageReference / ProjectReference
  Model/  Money.cs Currency.cs LoanId.cs BorrowerId.cs LoanState.cs Draft.cs Active.cs Delinquent.cs PaidInFull.cs Closed.cs Loan.cs
  Error/  DomainException.cs CurrencyMismatch.cs IllegalTransition.cs InvalidAmount.cs LoanNotFound.cs
tests/LoanService.Domain.Tests/LoanService.Domain.Tests.csproj
  Model/  MoneyTest.cs MoneyRoundingVectorsTest.cs LoanIdTest.cs BorrowerIdTest.cs LoanStateTest.cs LoanTest.cs LoanTransitionTest.cs CurrencyTest.cs
  Error/  DomainExceptionTest.cs
  Architecture/ LoanArchitectureTest.cs
```
Namespaces: `LoanServicing.LoanService.Domain.Model` and `LoanServicing.LoanService.Domain.Error`. These map Java's `...loanservicing.loan.domain.*`. The segment is `LoanService` rather than `Loan` so that the namespace does not clash with the `Loan` type.

Packages (Directory.Packages.props). The xunit stack is already in the local NuGet cache. nuget.org is reachable for the rest.
- xunit 2.9.3, xunit.runner.visualstudio 3.1.4, Microsoft.NET.Test.Sdk 17.14.1, coverlet.collector 6.0.4
- FluentAssertions **7.2.2**: the stack pack names FluentAssertions, and 7.x is the last Apache-2.0 line (8.x is commercial).
- NetArchTest.Rules 1.3.2 (the stack's `arch` tool)
- JSON for the vectors: System.Text.Json from the BCL, so no package is needed.

The test csproj links the shared vectors file without copying it into the repo, the same way the Java pom does:
`<None Include="..\..\curriculum\vectors\money-rounding.json" Link="vectors\money-rounding.json" CopyToOutputDirectory="PreserveNewest" />`

## Domain mapping (Java → C#)
| Java | C# |
|---|---|
| `record Money(BigDecimal, Currency)` | `sealed record Money : IComparable<Money>` with **get-only** `decimal Amount`, `Currency Currency` and an explicit ctor. It is not positional, so `with` cannot bypass validation. |
| `java.util.Currency` | New domain `sealed class Currency` (`Code`, `DefaultFractionDigits`, `Of(string)`, `ToString()=>Code`) with cached instances. The ISO-4217 table is embedded and uses JDK 21 minor units: JPY/KRW/CLP/ISK… 0, BHD/KWD/JOD/OMR/TND/IQD/LYD 3, CLF/UYW 4, pseudo codes XAU/XAG/XPT/XPD/XDR/XXX/XTS/XBA–XBD/XSU/XUA = **-1**. Codes are case-sensitive. An unknown code throws `ArgumentException`, null throws `ArgumentNullException`. The BCL has no equivalent type. |
| `RoundingMode` | `MidpointRounding` (idioms.md): HALF_UP→AwayFromZero, HALF_EVEN→ToEven, DOWN→ToZero, FLOOR→ToNegativeInfinity, CEILING→ToPositiveInfinity |
| `record LoanId(UUID)` v7 only | `sealed record LoanId` with get-only `Guid Value`. The check is `value.Version != 7` → `ArgumentException("LoanId must be a UUID v7 but was version N")`. `NewId()` => `new(Guid.CreateVersion7())`. `ToString()` => `Value.ToString()` (canonical lowercase, as in Java). |
| `record BorrowerId(UUID)` | `sealed record BorrowerId(Guid Value)`, any version, `ToString()` => the Guid string |
| `sealed interface LoanState permits …` | `abstract record LoanState` with a `private protected` ctor (subtypes only inside the domain assembly) and `string StateName => GetType().Name` |
| `record Draft()`, `Active(LocalDate since)`, `PaidInFull(on)`, `Closed(on)` | `sealed record`s that derive from `LoanState`, with `DateOnly` |
| `record Delinquent(since, int daysPastDue)` | `sealed record` with an explicit ctor: `daysPastDue < 1` → `ArgumentOutOfRangeException` (an `ArgumentException`) with the Java message |
| `sealed class DomainException extends RuntimeException` | `abstract class DomainException : Exception` with a `private protected` ctor and `abstract string Code { get; }` |
| `CODE` constants + `code()` | `public const string ErrorCode = "currency-mismatch"` etc., with `override string Code => ErrorCode`. The codes are unchanged: `currency-mismatch`, `illegal-transition`, `invalid-amount`, `loan-not-found`. |
| `CurrencyMismatch(expected, actual)`, `IllegalTransition(from,to)`, `InvalidAmount(msg)`, `LoanNotFound(UUID)` | `sealed class`es with the same properties (`Expected`, `Actual`, `From`, `To`, `LoanId`) and the same messages |
| `NullPointerException` (requireNonNull) | `ArgumentNullException.ThrowIfNull(x)` (ParamName = Java's message string) |
| `IllegalArgumentException` | `ArgumentException` |
| `LocalDate` | `DateOnly`. Dates in messages use the `yyyy-MM-dd` invariant format. |

### Money details (rounding must match the vectors)
- Ctor: `fractionDigits(currency)` (<0 → `InvalidAmount("Currency X has no default fraction digits")`). If `decimal.Round(amount, d, ToZero) != amount` → `InvalidAmount("Amount {amount} has more than {d} decimals for {code}")`, never rounded. Otherwise normalise the scale to exactly `d` with a private `SetScale(value, d)`: `decimal.Round(value, d)` drops extra trailing zeros, then `+ new decimal(0,0,0,false,(byte)d)` pads (addition keeps the larger scale). Then `Amount.Scale == d`, so `10.1` → `10.10` and `10.100` → `10.10`. Equality and hash are by value, which matches Java because the scale is normalised.
- `Plus`/`Minus` check the currency (`CurrencyMismatch`) and run through the ctor. `Times(decimal factor, MidpointRounding mode)` => `new Money(SetScale(decimal.Round(Amount*factor, d, mode), d), Currency)`.
- `IsPositive`, `IsZero`, `Zero(Currency)`, `CompareTo` (throws `CurrencyMismatch`; null → `ArgumentNullException`), `ToString()` => `"EUR 10.12"` in the invariant culture.

### Loan
- `sealed class Loan : IEquatable<Loan>`, immutable, private ctor. Properties: `Id`, `Borrower`, `Principal`, `Outstanding`, `State`. Equality and hash are by `Id` only. `ToString` => `Loan[{id}, {StateName}, outstanding={outstanding}]`.
- `static Loan Draft(LoanId id, BorrowerId borrower, Money principal)`. The static method `Draft` hides the `Draft` type inside `Loan`, so Loan.cs uses `using DraftState = LoanServicing.LoanService.Domain.Model.Draft;`.
- `Activate`, `ApplyPayment`, `MarkDelinquent`, `Cure` and `Close` each port the Java code arm for arm as **one switch expression** over `State`. The checks run in the same order: null/positive check, then the state switch, then `RequireNotBefore`, then the balance check through `CompareTo`, which also raises `CurrencyMismatch`. The same `IllegalTransition(State.StateName, "<target>")` targets are kept (for example, ApplyPayment from Draft gives `to = "PaidInFull"`). Block arms become private helpers (`ReduceBalance(amount, on, since)`, `NotBefore(on, since)` returning `this`).
- Each switch ends with `_ => throw new UnreachableException()`. See the first deviation below.

## Tests (one .NET test per Java test; snake_case `[Fact]`/`[Theory]` names, FluentAssertions)
- **MoneyTest**: all 13 cases. The null-amount half becomes a check that `Amount` is a non-nullable `decimal`. The null-currency half → `ArgumentNullException`.
- **MoneyRoundingVectorsTest** (`~Vector`): reads `vectors/money-rounding.json` with `System.Text.Json` from `AppContext.BaseDirectory`. It asserts 15 cases, picks JPY for scale 0 and EUR for scale 2, and asserts `DefaultFractionDigits == scale`. The mode string maps to `MidpointRounding`, and an unknown mode fails. It asserts `Amount == decimal.Parse(expected, Invariant)` and `Amount.Scale == scale`. `[Theory]` + `TheoryData` with the case id first, so each case shows by id.
- **LoanIdTest**: all 7 cases. The null case becomes "`default(Guid)` is rejected and the parameter is a value type". Version 7 and the RFC variant check: `(Value.Variant & 0xC) == 0x8`, which is Java `variant()==2`. The timestamp is the first 6 bytes of `ToByteArray(bigEndian: true)`. `Thread.Sleep(2)` is kept.
- **BorrowerIdTest**, **LoanStateTest**, **DomainExceptionTest**:
  - "sealed / permits exactly N" becomes reflection over the domain assembly. The subtypes of `LoanState` are exactly the 5 records, and those of `DomainException` exactly the 4 classes. All are sealed, and the base has no public or protected ctor.
  - The "null date" cases become "the date properties are non-nullable `DateOnly`".
  - Codes, `From`/`To`, and messages are checked. `BeAssignableTo<Exception>()` stands in for Java's `RuntimeException`.
- **LoanTest**: nested public classes `Construction`, `Activate`, `ApplyPayment`, `MarkDelinquent`, `Cure`, `Close`, plus `illegal_transition_reports_from_and_to`. These are all 28 Java tests, with `WithParameterName("id"|"borrower"|"principal")` where Java checked `hasMessageContaining`.
- **LoanTransitionTest**: the 25-row table (`[Theory]` over `TheoryData<S,S,bool>`), plus `table_has_25_rows`. `Classify` uses a switch expression.
- **CurrencyTest** (new, small): EUR=2, JPY=0, BHD=3, XAU=-1, and an unknown code or lower-case code → `ArgumentException`. Also `Money` in XAU → `InvalidAmount`. This covers the Java behaviour that came from `java.util.Currency`.
- **LoanArchitectureTest** (`~Architecture`, NetArchTest plus reflection):
  1. The domain assembly's `GetReferencedAssemblies()` are all BCL assemblies (`System.*`, `netstandard`, `mscorlib`), so the domain has no package or project references.
  2. Domain types `ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.Extensions", "Microsoft.EntityFrameworkCore", "System.Data", "Npgsql", "Dapper", "Confluent.Kafka", "LoanServicing.LoanService.Application", "LoanServicing.LoanService.Adapter")`.
  3. All public domain types live under `LoanServicing.LoanService.Domain`.
  4. Value objects (`Money`, `LoanId`, `BorrowerId`, the states) are sealed records, and `Loan` is a sealed non-record class (ADR-0005).

  P3 adds the rules for the application and adapter layers when those layers exist.

## Steps
1. `dotnet new sln -n LoanServicing` (→ .slnx). Add global.json, Directory.Build.props, Directory.Packages.props and .gitignore.
2. `dotnet new classlib` → src/LoanService.Domain. Remove Class1, write the Error and Model types above.
3. `dotnet new xunit` → tests/LoanService.Domain.Tests. Switch it to central versions, add FluentAssertions and NetArchTest, add a ProjectReference to Domain, and link the vectors JSON.
4. `dotnet sln add` both projects. Write the tests.
5. Verify (below), fix warnings (TreatWarningsAsErrors), and commit only if asked.

## Verification
- `dotnet build` and `dotnet test` from the root: all green, 0 warnings.
- `dotnet test --filter "FullyQualifiedName~Vector"` → 15 passing cases.
- `dotnet test --filter "FullyQualifiedName~Architecture"` → passes. Sanity check: temporarily add a `Microsoft.Extensions` reference to Domain and confirm the test fails, then revert.
- Check that the test count is ≥ the Java count. Java has 8 classes, and LoanTransitionTest alone has 25 + 1 cases.
- `git status`: spec/ and curriculum/ are unchanged.

## Deviations to report in the final summary
1. **Exhaustiveness.** C# 14 has no closed or sealed hierarchies, so a switch over `LoanState` cannot be proven exhaustive by the compiler. A discard arm `_ => throw new UnreachableException()` is needed, or CS8509 fires.
   - The hierarchy is closed as far as C# allows: a `private protected` ctor and sealed records.
   - Reflection tests turn "adding a sixth state" or a fifth exception into a failing `dotnet test`, not a compile error.
   - One gap remains: the compiler-generated protected copy ctor of an abstract record means another assembly could still derive a record.
2. **Null arguments of value types.** `DateOnly`, `Guid` and `decimal` cannot be null, so the Java null-date, null-UUID and null-amount tests become type-level checks. Reference-type nulls (`Money`, `Currency`, `LoanId`, `BorrowerId`, strings) still throw `ArgumentNullException`, which stands in for NPE.
3. **Rounding modes.** `MidpointRounding` replaces `RoundingMode`, as idioms.md says. Java's UP, HALF_DOWN and UNNECESSARY have no .NET equivalent. HALF_UP, HALF_EVEN and DOWN (all the vectors) plus FLOOR and CEILING map exactly.
4. **Decimal range.** `decimal` gives 28–29 significant digits, where BigDecimal is unbounded. Overflow throws `OverflowException`.
5. **Currency.** The domain `Currency` type is embedded because the BCL has no ISO-4217 minor-unit table.
6. **Exception types.** `ArgumentException` and `ArgumentNullException` replace `IllegalArgumentException` and `NullPointerException`.
