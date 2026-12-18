I've written the plan to port P2 to .NET 10. Nothing is built yet: this is the plan phase, and the plan file is saved at `.bench/plans/port-project-p2-p2-loan-core-modern-recursive-metcalfe.md`.

## What P2 covers
The Java code in `spec/java/loan-service/loan-domain` is only the domain:
- `Money`, `LoanId`, `BorrowerId`
- the sealed `LoanState` with its five states, and the `Loan` aggregate
- the sealed `DomainException` with four subtypes
- 8 test classes, including the rounding-vector test

P2 has no HTTP, OpenAPI, events, SQL or Docker, so those parts of the brief only start at P3–P5.

## Layout (all new files at the root)
- **Solution and shared settings:** `LoanServicing.slnx`, `global.json`, `Directory.Build.props` (net10.0, C# 14, nullable on, warnings as errors), `Directory.Packages.props`, `.gitignore`. `nuget.config` stays as it is.
- **`src/LoanService.Domain`:** no package or project references. Namespaces are `LoanServicing.LoanService.Domain.Model` and `...Domain.Error`; I used `LoanService` rather than `Loan` so the namespace doesn't clash with the `Loan` class.
- **`tests/LoanService.Domain.Tests`:** test folders `Model/`, `Error/` and `Architecture/`.
- **Vectors file:** the test project links `curriculum/vectors/money-rounding.json` in place, as the Java pom does, so `curriculum/` is never copied or modified.
- **Packages:**
  - xunit 2.9.3, its runner, Microsoft.NET.Test.Sdk and coverlet: already in the local NuGet cache.
  - FluentAssertions 7.2.2: the stack pack names FluentAssertions, and 7.x is the last Apache-licensed line (8.x is commercial).
  - NetArchTest.Rules 1.3.2.
  - JSON for the vectors comes from System.Text.Json.

nuget.org is reachable from this machine.

## How the Java maps to C#
- **Value objects:** `Money`, `LoanId` and `BorrowerId` become sealed records with read-only properties. Their constructors do the validation, so `with` can't get around it.
- **States:** `LoanState` becomes an abstract record whose constructor only the domain assembly can call. `Draft`, `Active`, `Delinquent`, `PaidInFull` and `Closed` are sealed records, and dates become `DateOnly`.
- **Errors:** `DomainException` is abstract with the same restricted constructor. The four subtypes are sealed and keep the same codes (`currency-mismatch`, `illegal-transition`, `invalid-amount`, `loan-not-found`) and messages.
- **Money:**
  - The constructor rejects amounts with too many decimals and never rounds them.
  - It sets the decimal scale to exactly the currency's digits, so `10.1` becomes `10.10`.
  - `Times(decimal, MidpointRounding)` rounds; this matches the 15 vectors and their scales.
- **Currency:** .NET has no ISO-4217 table with minor units, so the domain gets its own `Currency` type using the same digits as Java 21: JPY 0, BHD 3, XAU −1, and so on.
- **IDs:** `LoanId.NewId()` uses `Guid.CreateVersion7()`, and the constructor rejects anything that isn't version 7.
- **Loan:**
  - `Loan` stays a sealed class, equal by id only.
  - Each command is one switch expression and keeps the Java order of checks.
  - The `IllegalTransition` targets stay the same: a payment on a Draft loan reports "Draft → PaidInFull".
- **Java exceptions:** `NullPointerException` becomes `ArgumentNullException` (same parameter names), and `IllegalArgumentException` becomes `ArgumentException`.

## Tests
- **Ported 1:1:** every Java test gets a matching .NET test with the same snake_case name: `MoneyTest`, `MoneyRoundingVectorsTest`, `LoanIdTest`, `BorrowerIdTest`, `LoanStateTest`, `LoanTest` (all 28 cases, in nested classes) and `LoanTransitionTest` (the 25-row table plus the row-count check).
- **Java "sealed" checks:** these become reflection checks: exactly five `LoanState` subtypes and four exception subtypes, all sealed.
- **New `CurrencyTest`:** covers the behaviour Java got for free from `java.util.Currency`.
- **New `LoanArchitectureTest`:** uses NetArchTest and reflection to check four things:
  - the domain references only .NET's own assemblies;
  - it doesn't depend on ASP.NET, EF, Kafka or the future application/adapter namespaces;
  - all its types sit in the domain namespace;
  - value objects are sealed records and `Loan` is a sealed class.

## Verification
- `dotnet build` and `dotnet test` from the root, with no warnings.
- `--filter "FullyQualifiedName~Vector"` should run 15 cases.
- `--filter "FullyQualifiedName~Architecture"` should pass. As a sanity check, add a forbidden reference, confirm the test fails, then revert it.
- `git status` should show `spec/` and `curriculum/` unchanged.

## Where .NET can't match the Java (to repeat in the final summary)
1. **Exhaustiveness:** C# 14 can't prove that a switch over a class hierarchy covers every case. Each switch therefore needs a final `_ => throw new UnreachableException()` arm. Adding a sixth state then fails `dotnet test` rather than the build. Another assembly could also, in theory, derive a new state through the record's compiler-generated copy constructor.
2. **Null checks on dates, IDs and amounts:** `DateOnly`, `Guid` and `decimal` can never be null, so the Java null-date, null-UUID and null-amount tests become checks on the parameter types. Nulls for `Money`, `Currency`, `LoanId`, `BorrowerId` and strings still throw.
3. **Rounding modes:** `MidpointRounding` (required by the stack pack) has no equivalent of Java's UP, HALF_DOWN or UNNECESSARY. HALF_UP, HALF_EVEN and DOWN, which are all the vectors use, plus FLOOR and CEILING, map exactly.
4. **Number range:** `decimal` holds 28–29 significant digits, where `BigDecimal` is unbounded. Overflow throws `OverflowException`.
5. **Currency type:** the domain has its own `Currency`, because .NET has no equivalent.