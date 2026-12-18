# Plan: port P2 `loan-core-modern` (loan-domain) to .NET 10 / C# 14

## Context
P2 is the first project ported from Java. The behaviour to keep is `spec/java/loan-service/loan-domain` (read-only): a pure
domain module with no framework dependencies. It contains `Money`, `LoanId`, `BorrowerId`, a sealed `LoanState` hierarchy
(Draft/Active/Delinquent/PaidInFull/Closed), the `Loan` aggregate with five transition commands, and a sealed `DomainException`
hierarchy. It has 5 test classes: `MoneyTest`, `LoanIdTest`, `LoanTest`, `LoanTransitionTableTest` and `MoneyRoundingVectorsTest`.
The decisions come from ADR-0001…0007 and PLAN.md.
**P2 has no HTTP API, OpenAPI, Kafka, DB migrations or runtime surface**, so CONTRACT.md and Testcontainers do not apply yet:
no Postgres/Kafka tests are needed. The plan creates the solution skeleton at the workspace root so P3+ can add layers later.
`.trail/learnings/` is empty, so there are no prior decisions to follow.

## Layout (new files only; spec/ and curriculum/ untouched; nuget.config kept)
```
LoanServicing.slnx                     (dotnet new sln → .slnx on SDK 10; only solution at root)
global.json                            sdk 10.0.100, rollForward latestFeature (SDK 10.0.402 installed)
Directory.Build.props                  net10.0, LangVersion 14, Nullable+ImplicitUsings enable, TreatWarningsAsErrors
Directory.Packages.props               central package versions
.gitignore                             bin/ obj/ *.user TestResults/
loan-service/src/LoanServicing.Loans.Domain/LoanServicing.Loans.Domain.csproj   (NO package/project refs)
  Model/  Money.cs Currency.cs LoanId.cs BorrowerId.cs LoanState.cs Loan.cs
  Error/  DomainException.cs CurrencyMismatch.cs IllegalTransition.cs InvalidAmount.cs LoanNotFound.cs
loan-service/tests/LoanServicing.Loans.Domain.Tests/LoanServicing.Loans.Domain.Tests.csproj
  Model/  MoneyTest.cs LoanIdTest.cs LoanTest.cs LoanTransitionTableTest.cs MoneyRoundingVectorsTest.cs
  LoanDomainArchitectureTest.cs
```
Namespaces: `LoanServicing.Loans.Domain.Model` / `.Error`. I use `Loans`, not `Loan`, so the namespace doesn't clash with the `Loan` class.
Test packages (stack pack: xUnit + FluentAssertions + NetArchTest): xunit 2.9.3, xunit.runner.visualstudio 3.1.x,
Microsoft.NET.Test.Sdk 17.14.x, **FluentAssertions 7.2.0** (the last Apache-2.0 line; 8.x needs a commercial licence), NetArchTest.Rules 1.3.2.

## Domain mapping (Java → C#)
- **Currency** (`java.util.Currency` has no BCL equivalent): `sealed record Currency(string Code, int DefaultFractionDigits)`
  with a private ctor and `static Currency GetInstance(string code)`, backed by a static ISO 4217 table that matches JDK 21's
  currency data. Default is 2 digits. 0 digits: BIF CLP DJF GNF ISK JPY KMF KRW PYG RWF UGX UYI VND VUV XAF XOF XPF. 3 digits: BHD IQD JOD KWD LYD OMR TND.
  4 digits: CLF UYW. −1: XAG XAU XBA–XBD XDR XPD XPT XSU XTS XUA XXX. Case-sensitive. An unknown code throws `ArgumentException`
  (Java: IllegalArgumentException) and a null code throws `ArgumentNullException`.
- **Money**: `sealed record Money` (a reference type, so null checks stay meaningful) with `decimal Amount` and `Currency Currency`.
  - Ctor: `ThrowIfNull(currency)`. Normalise: strip trailing zeros and map −0 to 0. Then if the scale is greater than
    `DefaultFractionDigits`, throw `InvalidAmount($"Amount {amount} has more than {fd} decimals for {code}")` (format with InvariantCulture). It never rounds.
  - `Zero(Currency)`, `Plus`, `Minus` (`ThrowIfNull(other)`; a different currency throws `CurrencyMismatch(left, right)`), `IsPositive => Amount > 0`.
  - `Times(decimal factor, MidpointRounding mode)` uses `decimal.Round(Amount*factor, max(fd,0), mode)` and then the ctor.
    Java's HALF_UP maps to AwayFromZero, HALF_EVEN to ToEven, DOWN to ToZero, CEILING to ToPositiveInfinity and FLOOR to ToNegativeInfinity.
    I use MidpointRounding as the "RoundingMode" parameter (ADR-0004), as the stack idioms say: "decimal plus explicit MidpointRounding".
- **LoanId**: `sealed record LoanId(Guid Value)`. The ctor rejects `Value.Version != 7` with
  `ArgumentException("LoanId must be a UUID v7, got version N")`. `NewId()` uses `Guid.CreateVersion7()`, which has the same layout
  as the Java code: a 48-bit ms timestamp, version 7 and the RFC variant. `ToString() => Value.ToString()`, which gives the same canonical lowercase string.
- **BorrowerId**: `sealed record BorrowerId(Guid Value)`.
- **LoanState** (closed hierarchy): `abstract record LoanState { private LoanState() {} }` with nested sealed records
  `Draft()`, `Active(DateOnly Since)`, `Delinquent(DateOnly Since, int DaysPastDue)`, `PaidInFull(DateOnly On)`, `Closed(DateOnly On)`.
  The private ctor means no subtype can exist outside it. `GetType().Name` returns "Draft" and so on, the same as `getSimpleName()`.
- **Loan**: a `sealed class`. Private ctor with `ThrowIfNull` for id, borrower, principal, outstandingBalance and state.
  `static Draft(id, borrower, principal)` checks in the Java order: principal null first, then `!IsPositive` throws
  `InvalidAmount("Principal must be positive")`, then the ctor checks id and borrower.
  Properties: `Id`, `Borrower`, `Principal`, `OutstandingBalance`, `State`. Commands `Activate`, `MarkDelinquent`, `Cure`, `ApplyPayment` and `Close`
  are each one switch expression that lists all 5 states, with the same refused target names as Java: "Active", "Delinquent", "Active", "PaidInFull" and "Closed".
  `Pay` checks null, then that the amount is positive, then `Minus`. A negative remainder throws "Payment exceeds the outstanding balance", and a remainder of 0 moves the loan to `PaidInFull(on)`.
  If the remainder is above 0, the state is unchanged. `Refuse(to)` throws `IllegalTransition(State.GetType().Name, to)`.
  `Equals`/`GetHashCode` compare by `Id` only.
- **Errors**: `abstract class DomainException : Exception` with a `private protected` ctor (closed to the domain assembly) and a
  `string Code`. Sealed subtypes keep the Java codes and messages: `currency-mismatch` "Currency mismatch: A vs B",
  `illegal-transition` "Illegal transition: F -> T" (with `From`/`To`), `invalid-amount`, and `loan-not-found` "Loan not found: id".

## Tests (one .NET test per Java test; `[Fact(DisplayName=…)]` keeps the Java @DisplayName; @Nested becomes nested public classes)
- **MoneyTest**: all 9 tests. A null currency throws `ArgumentNullException`. Too many decimals (10.125 EUR, 1.5 JPY) throws InvalidAmount, and 10.100 equals 10.1.
  Also normalised equality and hash, plus/minus, cross-currency, `Times` (0.125 ToEven gives 1.25; 2.345 AwayFromZero gives 2.35; 2.345 ToEven gives 2.34), zero/IsPositive, and different currencies not being equal.
- **LoanIdTest**: all 6 tests. "null uuid rejected" becomes `new LoanId(Guid.Empty)`/`default` throwing ArgumentException.
  Non-v7: `Guid.NewGuid()` and `Guid.Empty`. Version is 7, and the RFC variant is `(Variant & 0xC) == 0x8`; Java's `variant()==2` is the same bits.
  100 distinct ids. The timestamp prefix is the first 6 bytes of `ToByteArray(bigEndian: true)`, read 3 times with `Thread.Sleep(2)`, checked sorted and first < last. Also equality/hash and ToString.
- **LoanTest**: all 16 tests across Construction/Activate/ApplyPayment/MarkDelinquent/Close. Null id/borrower/principal throw
  `ArgumentNullException` with `.WithParameterName("id"|"borrower"|"principal")` (Java: NPE whose message contains the name).
- **LoanTransitionTableTest**: a `[Theory]` over 25 (from, command) rows with the ALLOWED map. A refused row asserts `Code=="illegal-transition"` and
  `From==from`; an allowed row asserts `State.GetType().Name`. Plus `has_25_rows` and `allowed_pairs_match_adr`, both with the observed set.
  **Added test**: every nested subtype of `LoanState` (found by reflection) is a key of STATES, so adding a sixth state fails the suite.
- **MoneyRoundingVectorsTest**: the class name contains "Vector" (verify.yaml filter). The csproj links `../../../curriculum/vectors/*.json`
  into the output (`vectors/`), with an optional `VECTORS_DIR` env override. Parse with System.Text.Json and keep only `op=="round"` cases.
  `loads_all_cases` checks the count is 15, and a `[Theory]` per case (args id/mode/scale/input/expected) uses EUR for scale 2 and JPY otherwise, `One.Times(input, map(mode))`, then compares the decimal values.
- **LoanDomainArchitectureTest** (NetArchTest): domain types `OnlyHaveDependenciesOn("System", "LoanServicing.Loans.Domain",
  "Microsoft.CodeAnalysis")` (the compiler-embedded attributes). No dependency on `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore`,
  `Microsoft.Extensions`, `Npgsql` or `Confluent`. The domain assembly references only `System.*` assemblies. DomainException subtypes and LoanState subtypes are sealed.

## Differences from Java (to report in the final summary)
1. `decimal` (28–29 significant digits; throws OverflowException) instead of arbitrary-precision BigDecimal.
2. The rounding mode is `MidpointRounding`. Java's UP, HALF_DOWN and UNNECESSARY have no equivalent; no test or vector uses them.
3. Currency is a domain record with a hard-coded ISO 4217 table (there is no BCL equivalent).
4. `Guid`/`decimal` are value types, so "null uuid" and "null amount" cannot occur. The null-uuid test checks that empty/default is rejected instead.
5. C# 14 has no sealed interfaces or compiler-checked exhaustiveness over class hierarchies. I keep the closed hierarchy (private base ctor + nested
   records) and a switch that lists all 5 states per command. Each switch needs a trailing `_ => throw new UnreachableException()` arm (otherwise CS8509
   becomes an error under TreatWarningsAsErrors). "Adding a sixth state breaks the build" is enforced by the reflection test, not the compiler.
6. NPE becomes ArgumentNullException, and IllegalArgumentException becomes ArgumentException.

## Steps
1. `dotnet new sln -n LoanServicing`, the classlib and xunit projects, and `dotnet sln add` for both. Then write the props, global.json and .gitignore.
2. Write the domain files, then the tests.
3. `dotnet build` then `dotnet test` from the root. Then `dotnet test --filter FullyQualifiedName~Vector` and `~Architecture`.
4. Save a learning with `trail note`: the closed-hierarchy and exhaustiveness approach and the MidpointRounding mapping, with the reasons. Then run `trail check`.

## Verification
- `dotnet build` with zero warnings, and `dotnet test` with all tests passing (about 60 cases: 25 table rows and 15 vectors).
- Check that the domain csproj has no PackageReference/ProjectReference and that `grep record` matches in src (verify.yaml modern discipline).
