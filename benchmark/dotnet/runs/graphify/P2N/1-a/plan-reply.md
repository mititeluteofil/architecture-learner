# Plan: port P2 (`loan-core-modern`) to .NET 10 / C# 14

**Scope:** P2 in Java is one pure domain module, `loan-service/loan-domain`, with 15 main classes and 87 test cases. It has no HTTP, Kafka, SQL, OpenAPI, environment variables, health endpoints, ArchUnit or jqwik; those arrive in P3–P6.

That leaves nothing to put in `contracts/` or `infra/`, so I won't create them. I also won't add ASP.NET Core, Npgsql, DbUp, Confluent.Kafka, PactNet, Testcontainers or FsCheck.

Nothing has been built or restored yet. I only checked that the package versions exist on nuget.org.

## Files to create

```text
LoanServicing.slnx
Directory.Build.props        net10.0, C# 14, nullable, warnings as errors
Directory.Packages.props     central package versions
.gitignore                   bin/ obj/ TestResults/
curriculum/vectors/money-rounding.json        byte copy of the Java file
loan-service/src/LoanServicing.LoanDomain/    no packages
  Error/  DomainException, CurrencyMismatch, IllegalTransition, InvalidAmount, LoanNotFound
  Model/  Loan, LoanId, BorrowerId, Money, LoanState, Draft, Active, Delinquent, PaidInFull, Closed
          Currency, RoundingMode, ExactDecimal (internal)   ← replace JDK types
loan-service/tests/LoanServicing.LoanDomain.Tests/
  Error/DomainExceptionTests
  Model/{Loan,LoanId,LoanTransition,Money,MoneyRoundingVectors,Currency,ExactDecimal}Tests
  LoanArchitectureTests
  Vectors/money-rounding-spec.json            byte copy of spec/vectors/money-rounding.json
```

Test packages are xunit 2.9.3, xunit.runner.visualstudio 3.1.5, Microsoft.NET.Test.Sdk 18.13.0, FluentAssertions 7.2.2 and NetArchTest.Rules 1.3.2.

## Design decisions

1. **Exact rounding:** `decimal` silently rounds products past 28 digits, which would round twice and give a different result from Java. `Money.Times` therefore multiplies with `BigInteger` and rounds once. Results too large for `decimal` throw `OverflowException`.
2. **Rounding modes:** I'll write an enum with all 8 Java modes. .NET's `MidpointRounding` has no UP, HALF_DOWN or UNNECESSARY, and the vectors use all three.
3. **Currency:** .NET has no match for `java.util.Currency`, so I'll add a small type using the JDK 21 currency table from the OpenJDK source.
4. **Loan state:** C# 14 can't check that a `switch` covers every subtype. `LoanState` gets a `Match` method with one argument per state, so adding a sixth state still breaks the build, as the P2 plan requires. Other assemblies can't add states.
5. **Domain errors:** there is a closed base class and four sealed subtypes, with the same codes and messages as Java.
6. **`Loan`:** it stays an immutable sealed class with equality by id. The order of checks, the messages and the `from`/`to` labels match Java.
7. **Value objects:** these are sealed records. `Money` and `LoanId` have get-only properties, so `with` can't bypass their checks.
8. **Text output:** `ToString` returns the Java form, such as `Money[amount=10.10, currency=EUR]`, and ignores the machine's culture.

## Tests

| Java class | Cases | .NET form |
|---|---|---|
| `DomainExceptionTest` | 3 | facts |
| `LoanIdTest` | 6 | facts |
| `LoanTest` | 16 | facts |
| `LoanTransitionTest` | 25 | theory over every from/to pair |
| `MoneyTest` | 13 | facts |
| `MoneyRoundingVectorsTest` | 24 | theory, one case per vector |

I'll also add some .NET-only tests:
- **Spec vectors:** the 15 cases in `spec/vectors/` use a different format and include negative values that `Money` refuses. They run against the rounding helper directly.
- **Replacement types:** these cover exact multiplication, UNNECESSARY, overflow, currency lookup, culture-independent text and the five-state check.
- **Layering:** `LoanArchitectureTests` checks that the domain depends only on `System` and itself. Java P2 has no such test to port.

## Steps

1. Create the solution, props, `.gitignore`, both projects and the vector copies, then build.
2. Write the errors, `RoundingMode`, `ExactDecimal`, `Currency` and `Money` with their tests, then run the vectors.
3. Write `LoanId`, `BorrowerId`, the states and `Loan` with their tests.
4. Add the architecture test, run the full verification, then run `graphify update .`.

## Verification

- `dotnet build --nologo -v q` gives no warnings.
- `dotnet test --nologo -v q` and `dotnet test --nologo --logger trx` both pass with nothing skipped, and all 87 ported cases appear in the trx file.
- The filters `FullyQualifiedName~Vector` and `FullyQualifiedName~Architecture` each select tests.
- Temporarily adding a sixth state breaks the build; I then revert it.
- The vector copies match their sources by hash, `spec/` is unchanged, and no `TODO`, `LEARNER` or stub remains outside it.

## Differences from Java I expect to report

1. **Nulls:** `decimal`, `Guid` and `DateOnly` can't be null, so `new Money(null, EUR)` and `new LoanId(null)` don't compile. The `Money` test keeps its null-currency half, and the `LoanId` test checks that an empty `Guid` is rejected.
2. **Range:** `decimal` tops out at about 7.9 × 10²⁶ for EUR, and dates end at year 9999.
3. **Exhaustiveness:** states are checked through `Match` instead of `switch`. The set of domain errors is closed, but the compiler can't check a `switch` over it.
4. **Exception types:** .NET equivalents replace the Java ones. `ArgumentNullException` is also an `ArgumentException`, whereas Java's two types are unrelated.
5. **Message text:** for rejected amounts below 0.000001, Java prints `1E-7` and .NET prints `0.0000001`.

The plan is also saved in `.bench/plans/port-project-p2-p2-loan-core-modern-hazy-cherny.md`.