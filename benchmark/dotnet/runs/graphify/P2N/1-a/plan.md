# Port P2 (`loan-core-modern`) to .NET 10 / C# 14

## Context

The workspace has only `nuget.config` and `spec/`. The finished Java P2 (`spec/java/`) must become a working .NET solution with the same behaviour.

P2 in Java is **one module**, `loan-service/loan-domain`: pure domain, no dependencies, 15 main classes, 6 test classes, 87 test cases. It has no HTTP, database, Kafka, OpenAPI, JSON Schema, SQL, env vars, health endpoints, ArchUnit or jqwik; those start in P3 to P6. So there is nothing to copy into `contracts/` or `infra/`, and those folders are not created. Npgsql, DbUp, Confluent.Kafka, PactNet, Testcontainers, FsCheck and ASP.NET Core are not needed.

## Files to create

```text
LoanServicing.slnx
Directory.Build.props        net10.0, LangVersion 14, Nullable, ImplicitUsings, TreatWarningsAsErrors, Version 0.2.0-SNAPSHOT
Directory.Packages.props     central versions (the parent POM's dependencyManagement)
.gitignore                   bin/ obj/ TestResults/
curriculum/vectors/money-rounding.json        byte copy of spec/java/curriculum/vectors/money-rounding.json
loan-service/src/LoanServicing.LoanDomain/
  LoanServicing.LoanDomain.csproj             no packages; InternalsVisibleTo the test project
  Error/  DomainException, CurrencyMismatch, IllegalTransition, InvalidAmount, LoanNotFound
  Model/  Loan, LoanId, BorrowerId, Money, LoanState, Draft, Active, Delinquent, PaidInFull, Closed
          Currency, RoundingMode, ExactDecimal (internal)      <- replace JDK types
loan-service/tests/LoanServicing.LoanDomain.Tests/
  LoanServicing.LoanDomain.Tests.csproj       copies the vector files to the output folder
  Error/DomainExceptionTests, Model/{Loan,LoanId,LoanTransition,Money,MoneyRoundingVectors,Currency,ExactDecimal}Tests
  LoanArchitectureTests
  Vectors/money-rounding-spec.json            byte copy of spec/vectors/money-rounding.json
```

`LoanServicing.LoanDomain` is used rather than `LoanServicing.Loan.Domain`, because a `Loan` namespace would hide the `Loan` class.

Packages (tests only): xunit 2.9.3, xunit.runner.visualstudio 3.1.5, Microsoft.NET.Test.Sdk 18.13.0, FluentAssertions 7.2.2 (Apache-2.0), NetArchTest.Rules 1.3.2.

## Design

| Java | .NET |
|---|---|
| `record Money/LoanId` with checks | `sealed record` class with explicit constructor and get-only properties, so neither `with` nor `default` can skip the checks |
| `BigDecimal` | `decimal`, always stored at the currency's scale |
| `java.util.Currency` | own `Currency.GetInstance(code)`, backed by the JDK 21 table |
| `RoundingMode` | own enum with all 8 modes; `MidpointRounding` lacks UP, HALF_DOWN and UNNECESSARY, and the vectors use all three |
| `LocalDate`, `UUID` | `DateOnly`, `Guid` |
| `NullPointerException` | `ArgumentNullException` |
| `IllegalArgumentException` | `ArgumentException` with no `paramName`, so the message text is unchanged |
| `ArithmeticException` (UNNECESSARY, inexact) | `ArithmeticException` |

1. **Exact rounding (`ExactDecimal`).** `decimal` multiplication silently rounds past 28 digits, which would round twice: `0.05 * 0.5000000000000000000000000001` HALF_EVEN must give `0.03`, not `0.02`. So `Times` multiplies the unscaled values as `BigInteger` and rounds once. `SetScale` uses the same code. A result over 96 bits throws `OverflowException`, never a rounded value.
2. **Currency table.** From OpenJDK 21u `src/java.base/share/data/currency/CurrencyData.properties` (`all=`).
   - 0 digits: ADP BEF BIF BYB BYR CLP DJF ESP GNF GRD ISK ITL JPY KMF KRW LUF MGF PYG PTE ROL RWF TPE TRL UGX UYI VND VUV XAF XOF XPF
   - 3 digits: BHD IQD JOD KWD LYD OMR TND
   - 4 digits: CLF
   - undefined (-1, which `Money` treats as 0): XAG XAU XBA XBB XBC XBD XDR XFO XFU XPD XPT XSU XTS XUA XXX
   - all others 2; unknown code gives `ArgumentException` with Java's message
3. **Closed `LoanState` (ADR-0006).** C# 14 cannot check a `switch` over a class hierarchy for exhaustiveness: it always needs a default arm. Instead, `LoanState` is an abstract record with one `Match<T>(draft, active, delinquent, paidInFull, closed)`, used once per `Loan` command. A sixth state then breaks the build, which is the plan's "done when". A `private protected` constructor plus an `internal abstract` member (the state name, e.g. `PAID_IN_FULL`) stops other assemblies adding states.
4. **Closed `DomainException` (ADR-0007).** Abstract, `private protected` constructor, abstract `Code`; four sealed subtypes with the same codes and messages.
5. **`Loan`.** Sealed class, private constructor, immutable, equality by id. Keep Java's order of checks: nulls, `daysPastDue`, state, date, amount. Keep every message and every `to` label (`PAYMENT`, `ACTIVE`, ...).
6. **`LoanId`.** Check `Guid.Version == 7` only, as Java does; `NewId()` uses `Guid.CreateVersion7()`.
7. **Text.** `ToString` returns the Java form (`Money[amount=10.10, currency=EUR]`, `Active[since=2025-01-10]`). Everything is formatted with the invariant culture: default record output would follow the machine's culture.

## Tests

Every Java test method gets one .NET test with the same name in snake_case.

| Java class | Cases | .NET form |
|---|---|---|
| `DomainExceptionTest` | 3 | facts; "sealed with 4 subtypes" by reflection on constructor access and subtypes |
| `LoanIdTest` | 6 | facts |
| `LoanTest` | 16 | facts |
| `LoanTransitionTest` | 25 | theory over from/to names, states found by reflection |
| `MoneyTest` | 13 | facts; scale checked through `decimal.Scale` |
| `MoneyRoundingVectorsTest` | 24 | theory, one case per JSON row, also comparing the plain string |

Extra .NET-only tests:
- the 15 cases of `spec/vectors/money-rounding.json`. Its format differs and it has negative inputs `Money` refuses, so they run against `ExactDecimal`;
- exact multiplication, UNNECESSARY, overflow, currency lookup, culture-independent text, five states;
- `LoanArchitectureTests`: the domain depends only on `System` and itself (ADR-0012 rule 1). Java P2 has no ArchUnit test to port.

## Steps

1. Solution, props, `.gitignore`, both projects, vector copies. Build.
2. `Error/`, then `RoundingMode`, `ExactDecimal`, `Currency`, `Money`, with their tests. Run the vectors.
3. `LoanId`, `BorrowerId`, states, `Loan`, with their tests.
4. Architecture test, full verification, then `graphify update .`.

## Verification

- `dotnet build --nologo -v q`: no warnings.
- `dotnet test --nologo -v q` and `dotnet test --nologo --logger trx`: all pass, none skipped, and the trx holds the 87 ported cases plus the extras.
- `dotnet test --filter "FullyQualifiedName~Vector"` and `"FullyQualifiedName~Architecture"` each select tests.
- Temporarily add a sixth state and confirm the build fails; revert.
- Compare hashes of both vector copies with their sources; `git status -- spec` is clean; no `TODO`, `LEARNER` or `NotImplementedException` outside `spec/`.

## Differences from Java to report

1. **Null for value types.** `decimal`, `Guid` and `DateOnly` cannot be null, so `new Money(null, EUR)` and `new LoanId(null)` do not compile. `rejects_nulls` keeps the null-currency half; `LoanId`'s `rejects_null` checks `default(Guid)`, which gives `ArgumentException`.
2. **Range.** `decimal` holds 96 bits (about 7.9e26 for EUR) and `DateOnly` ends at year 9999; Java has no such practical limits. Larger amounts throw `OverflowException`.
3. **Exhaustiveness.** By `Match`, not `switch`. For `DomainException` the set is closed, but the C# compiler cannot check a `switch` over it.
4. **Exception types.** The .NET equivalents above. `ArgumentNullException` is also an `ArgumentException`, while Java's two types are unrelated.
5. **Message text.** For rejected amounts below 0.000001, Java prints `1E-7` and .NET prints `0.0000001`.
