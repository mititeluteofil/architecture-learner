I've written the plan to `.bench/plans/port-project-p2-p2-loan-core-modern-lazy-thompson.md`; nothing has been built or run yet. P2 is only the pure `loan-domain` module: there is no HTTP API, OpenAPI, Kafka, DB migrations or runtime surface in P2. So CONTRACT.md and Testcontainers don't apply to this port.

**What I'll create**
- **Root files:** `LoanServicing.slnx`, `global.json` (SDK 10.0.x is installed), `Directory.Build.props` (net10.0, C# 14, nullable on, warnings as errors), `Directory.Packages.props` and `.gitignore`. `nuget.config` stays as it is.
- **Domain project** at `loan-service/src/LoanServicing.Loans.Domain/`, with no package or project references:
  - `Model/`: `Money`, `Currency`, `LoanId`, `BorrowerId`, `LoanState`, `Loan`.
  - `Error/`: `DomainException` plus `CurrencyMismatch`, `IllegalTransition`, `InvalidAmount`, `LoanNotFound`, with the same codes and messages as Java.
- **Test project** at `loan-service/tests/LoanServicing.Loans.Domain.Tests/`, using xUnit, FluentAssertions 7.2.0 (the last Apache-licensed version) and NetArchTest. Five ported test classes and one new one:
  - `MoneyTest`, `LoanIdTest`, `LoanTest`: every Java test has a matching test with the same display name.
  - `LoanTransitionTableTest`: all 25 (state, command) rows.
  - `MoneyRoundingVectorsTest`: reads `curriculum/vectors/money-rounding.json`, linked into the test output.
  - `LoanDomainArchitectureTest` (new): the domain may depend only on `System` and itself, and must reference no framework assemblies.

**How the Java types map**
- **`Money`:** a `sealed record` holding a `decimal` and a `Currency`. It strips trailing zeros and rejects an amount with too many decimals for the currency; it never rounds. `Times(decimal, MidpointRounding)` is the only method that rounds. In the vectors, HALF_UP becomes AwayFromZero, HALF_EVEN becomes ToEven and DOWN becomes ToZero.
- **`Currency`:** a domain record backed by a hard-coded ISO 4217 table that matches Java's, because .NET has no equivalent.
- **`LoanId`:** a `sealed record` around a `Guid` that accepts only version 7. `NewId()` uses `Guid.CreateVersion7()`.
- **`LoanState`:** an abstract record with a private constructor and the five states nested inside it, so no other state can be added from outside. Each `Loan` command is one switch over all five states.
- **`Loan`:** a sealed class, equal by id only, that checks inputs in the same order as Java.

**Differences from Java to report at the end**
1. `decimal` has 28–29 significant digits and can overflow; Java's BigDecimal has no limit.
2. .NET's rounding enum has no equivalent of Java's UP, HALF_DOWN or UNNECESSARY. No test or vector uses them.
3. Java's null-uuid and null-amount tests can't be written, because `Guid` and `decimal` can't be null. The ported test checks that an empty or default id is rejected instead.
4. C# can't check at compile time that a switch covers every state. Each switch needs a fallback arm that throws, and a reflection test fails when a sixth state appears. So adding a state breaks the test run rather than the build.
5. Java's null-pointer and illegal-argument exceptions become `ArgumentNullException` and `ArgumentException`.

**Steps and verification**
1. Create the solution and projects.
2. Write the domain code, then the tests.
3. From the root, run `dotnet build` (zero warnings) and `dotnet test` (about 60 cases). Then run the `Vector` and `Architecture` filters separately.
4. Save a learning about the state-hierarchy and rounding-mode choices with `trail note`, then run `trail check`.

🌱 trail saved ~6,100 tokens this turn (1 call)