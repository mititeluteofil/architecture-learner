The plan is ready and saved to `.bench/plans/port-project-p3-p3-loan-domain-hex-enumerated-cat.md`. Nothing has been edited or built yet.

P3 only covers the domain and application layers: no HTTP, database or Kafka. So this phase needs no Testcontainers, OpenAPI, migrations or event topics, and nothing in `spec/infra/CONTRACT.md` applies yet.

**Projects**
- **Existing domain project:** gets new folders `Model/`, `Event/` and `Service/`.
- **New `LoanServicing.Loans.Application`:** the use-case ports and services. It references only the domain.
- **New `LoanServicing.Loans.Application.Tests`:** the test fixtures, `UseCaseTest` and `LoanArchitectureTest`.
- Both new projects get added to `LoanServicing.slnx`.
- `Directory.Packages.props` gets FsCheck 3.x for the property tests.
- The domain project lets its test project see `internal` members. In Java, `markDelinquent` and `cure` are package-private and the tests call them directly.

**Domain**
- **New value types:** `InterestRate`, `Term`, `PaymentId`, `Installment`, `InstallmentAllocation`, `PaymentApplication` and `RepaymentSchedule`.
- **`Loan` is rewritten** to match Java P3:
  - it is now mutable and created with `Originate`;
  - it owns the repayment schedule and records events, which `PullEvents()` hands out and clears;
  - `Version` stays 0 until persistence arrives in P5;
  - payments go to the oldest unpaid installment first, interest before principal, and anything left over is returned as excess;
  - a loan becomes delinquent at 30+ days past due and is cured once back under the threshold;
  - the old P2 methods (`Loan.Draft` and the copy-returning commands) go away, as they did in Java.
- **Events:** `LoanEvent` plus seven event types. The hierarchy is closed to the domain assembly, the same way `DomainException` already is.
- **Schedule maths and policy:** `ScheduleCalculator` follows the Java code line for line. `DelinquencyPolicy` keeps the 30-day standard.

**Application layer**
- **Use cases:** six interfaces, each with a nested command (or query) record: originate, activate, apply payment, evaluate delinquency, close, get.
- **Outgoing ports:** `ILoanRepository`, `ILoanEventPublisher` and `IExchangeRates`.
- **Services:** load the loan (or throw `LoanNotFound`), call the domain, save, then publish the events.
- **Currency mismatch:** applying a payment converts it at the fetched rate and retries once.
- **Clock:** Java's injected `Clock` becomes .NET's built-in `TimeProvider`.

**Tests:** every Java test gets a .NET counterpart.
- `LoanTest` and `LoanTransitionTableTest` are rewritten for the new `Loan`. The task requires this, even though they are existing tests.
- New: `LoanPaymentAllocationTest`, `RepaymentScheduleTest`, the four property tests at 1000 tries each, and `UseCaseTest` with in-memory repository, recording publisher, stub exchange rates and a settable clock.
- `LoanArchitectureTest` covers the six ADR-0012 rules with NetArchTest. Spring maps to `Microsoft.AspNetCore`/`Microsoft.Extensions`, and spring-jdbc maps to `Npgsql`/`Dapper`.
- The adapter rules pass trivially until adapters exist in P4/P5, as they do in Java.
- `MoneyTest`, `LoanIdTest` and the rounding-vector test stay as they are: they and the vector files are identical in Java P3.

**Verification:** `dotnet build` and `dotnet test` from the root, plus the `Architecture`, `Property` and `Vector` test filters from `verify.yaml`. Specific values to check: 860.66 a month for 10,000 EUR at 6% over 12 months, 12.00 interest in the first month on 1,200 EUR at 12%, and delinquency at 30 days but not 29.

**Differences from Java I expect to report**
- **Precision:** Java computes the schedule with 34-digit decimals; .NET `decimal` has 28–29 digits. Results are rounded to cents, so in practice they should be identical.
- **Property test class name:** it becomes `LoanPropertyTest` rather than `LoanPropertiesTest`, so that the `FullyQualifiedName~Property` filter in `verify.yaml` actually finds it ("Properties" doesn't contain "Property").
- **Smaller idiom swaps:** `Optional` becomes a nullable result, and package-private becomes `internal`. The events and the clock also change form, as described above.

📝 Started from Bench's P2 learning: `LoanState` stays a closed record hierarchy where each command switch lists all five states, and the Java-to-.NET rounding-mode mapping is already settled.

🌱 trail saved ~480 tokens this turn (1 call)