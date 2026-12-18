# Plan: port P4 `loan-service-boot` to .NET 10

## Context
The workspace already holds the .NET port of P2–P3: Domain and Application projects plus their tests, under `loan-service/`, listed in `LoanServicing.slnx`. P4 puts those use cases behind HTTP, following `spec/java/` (the Java code at the end of P4):
- an OpenAPI 3.0.3 contract;
- a web adapter whose interfaces and DTOs are generated from that contract;
- RFC 9457 Problem Details;
- in-memory `Idempotency-Key` handling;
- a host that wires the in-memory adapters, honours `PORT`, and serves `/health/live` and `/health/ready`.

P4 has no database and no Kafka, so it needs no Testcontainers yet.

Learnings applied (from `.trail/learnings/`):
- Java `Clock` becomes `TimeProvider`, and a test clock overrides `LocalTimeZone`.
- There is no exhaustive switch over closed hierarchies, so every switch ends with an `UnreachableException` arm, backed by a reflection test.
- Write C# files with the Write tool, not with bash heredocs.

## Decisions (each is the .NET equivalent of a fixed Java/ADR choice)
| Java | .NET |
|---|---|
| openapi-generator `spring`, `interfaceOnly`, `useTags` (ADR-0013) | **NSwag.MSBuild** (latest 14.x, 14.8.0 seen) `openapi2cscontroller` run at build time into `obj/`, not committed. `ControllerStyle=Partial` gives one generated controller per tag that delegates to a generated **interface**, and our class implements that interface, like `implements LoansApi`. Settings: `operationGenerationMode=MultipleClientsFromFirstTagAndOperationId`, `className={controller}Api` (gives `LoansApi`/`ILoansApi` and `DelinquencyRunsApi`/`IDelinquencyRunsApi`), `jsonLibrary=SystemTextJson`, `useActionResultType=true`, `generateModelValidationAttributes=true`, `numberType=decimal`, `dateType=System.DateOnly`, `useCancellationToken=false`, namespace `LoanServicing.Loans.Adapter.Web.Api`. An invalid YAML fails generation and so fails the build, which is the "spec check". |
| `@RestControllerAdvice ProblemDetailsAdvice` (ADR-0014) | `ProblemDetailsExceptionHandler : IExceptionHandler`, plus `AddProblemDetails` and `ApiBehaviorOptions.InvalidModelStateResponseFactory` |
| `ResponseEntityExceptionHandler` making every framework 400 `/problems/validation` | the model-state factory, plus `CustomizeProblemDetails` that sets `type`/`code` on any 400 |
| `ObjectMapper` hashing | `System.Text.Json` with the MVC `JsonOptions` |
| `synchronized` lock stripes | 64 `System.Threading.Lock` stripes, `(uint)key.GetHashCode() % 64` |
| Actuator probe groups | ASP.NET Core HealthChecks with `live`/`ready` tags and a JSON writer that returns `{"status":"UP"}` (200) or `{"status":"DOWN"}` (503) |
| `@WebMvcTest` + `@MockBean` | an in-test `WebApplication` on `TestServer` (`Microsoft.AspNetCore.TestHost`, via Mvc.Testing) with the web adapter only, and **NSubstitute** for the use cases |
| `@SpringBootTest(RANDOM_PORT)` + `TestRestTemplate` | `WebApplicationFactory<Program>` with .NET 10 `UseKestrel()` and `StartServer()`, a real random port. If that API misbehaves, fall back to TestServer and report the difference. |

## Files

### Root
- `contracts/openapi/loan-api.yaml`: a byte-for-byte copy of `spec/java/contracts/openapi/loan-api.yaml`. `spec/` is read-only and outside the build, so it gets its own copy.
- `Directory.Packages.props`: add `NSwag.MSBuild` (14.8.0), `Microsoft.AspNetCore.Mvc.Testing` (10.0.16, not 11.x), `NSubstitute` (latest stable).
- `LoanServicing.slnx`: add the four new projects.

### `loan-service/src/LoanServicing.Loans.Adapter.Web/` (Sdk `Microsoft.NET.Sdk` + `FrameworkReference Microsoft.AspNetCore.App`; refs Application)
- `.csproj`: `NSwag.MSBuild` (PrivateAssets=all), and a `GenerateLoanApi` target (BeforeTargets=`CoreCompile;BeforeBuild`, with Inputs = yaml + nswag file and Outputs = `$(IntermediateOutputPath)Generated/LoanApi.g.cs`). It runs `$(NSwagExe_Net100) run loan-api.nswag` (if only Net80/Net90 exists, use it with `EnvironmentVariables="DOTNET_ROLL_FORWARD=Major"`) and adds the output to `Compile`. Disable warnings in the generated file only (NSwag emits its own `#pragma`s; add `NoWarn` scoped to that file if TreatWarningsAsErrors still trips).
- `loan-api.nswag`: the settings from the table above.
- `Api/LoansApi.cs` and `Api/DelinquencyRunsApi.cs`: `[ApiController] public partial class LoansApi;` (and the same for `DelinquencyRunsApi`), which adds automatic model validation to the generated controllers.
- `LoansController.cs` (`[NonController]`, `: ILoansApi`): a port of `LoansController.java`.
  - The operation strings are `originateLoan`, `activateLoan:{id}`, `applyPayment:{id}`, `closeLoan:{id}`.
  - It returns `Created("/v1/loans/{id}", dto)` / `Ok`.
  - If NSwag does not enforce the required `Idempotency-Key` (missing → 400) and the 1..255 length, do that check here and throw a validation `ArgumentException`.
- `DelinquencyRunsController.cs` (`: IDelinquencyRunsApi`): maps ids to `LoanId` **before** idempotency, like Java, so a non-v7 id is a 400. Returns `StatusCode(202, new DelinquencyRunResult{Evaluated=n})`.
- `LoanWebMapper.cs`: a port of `LoanWebMapper.java`, using the alias `using Api = ...Web.Api;` because the DTO names (Loan, Money, Installment) clash with domain names.
  - `ToMoney`: `decimal.TryParse(Invariant, AllowLeadingSign|AllowDecimalPoint)`. A failure throws `ArgumentException`; Java's `NumberFormatException` is an `IllegalArgumentException`.
  - `ToDto(Money)`: `amount.ToString("F"+digits, Invariant)`, so `1250` → `"1250.00"`. For digits = -1 (pseudo-currencies), use the plain string.
  - State: a switch over the 5 `LoanState` records, with an `UnreachableException` arm, giving `DRAFT/ACTIVE/DELINQUENT/PAID_IN_FULL/CLOSED`.
  - `NewPaymentId()` returns `new PaymentId(Guid.NewGuid())`.
- `ProblemDetailsExceptionHandler.cs`:
  - `DomainException` switch: `LoanNotFound`→404 `loan-not-found`/"Loan not found"; `IllegalTransition`→409 `illegal-transition`/"Illegal transition"; `CurrencyMismatch`, `InvalidAmount`→422 `unprocessable-amount`/"Unprocessable amount"; `_`→`UnreachableException`. `code` = `ex.Code`.
  - `IdempotencyConflict`→422 `idempotency-conflict`/"Idempotency key reused", `code` = `idempotency-conflict`.
  - `ArgumentException` (covers `ArgumentOutOfRangeException` from `Term`/`InterestRate`, and the `Currency.GetInstance`/`LoanId` failures)→400 `/problems/validation`/"Validation failed", `code` = `validation`.
  - Anything else is unhandled (500, as in Spring).
  - `detail` = message, `instance` = request path (Spring sets it), written through `IProblemDetailsService` as `application/problem+json`, with ASP.NET's added `traceId` removed so the body matches Spring.
- `Idempotency/IIdempotencyStore.cs` (+ nested `record Entry(string RequestHash, IActionResult Response)`), `IdempotencyConflict.cs` (same message as Java), `IdempotentExecutor.cs`, and `InMemoryIdempotencyStore.cs` (TimeProvider, `internal static readonly TimeSpan Ttl = 24h`, expires when `now >= savedAt + Ttl` and removes the entry).
  - `Execute<T>(string? key, string operation, object? request, Func<ActionResult<T>> action)`.
  - A null key runs the action directly.
  - The hash is SHA-256 hex (lowercase) of `operation + "\n" + json(request)`, with an empty string for a null request.
  - Only 2xx results are stored.
  - If NSwag emits `[JsonExtensionData] AdditionalProperties`, leave it out of the hash through a type-info modifier. Jackson ignores unknown fields, so they must not change the hash.
- `WebAdapterServiceCollectionExtensions.cs`: `AddLoanWebAdapter()` registers:
  - `AddControllers().AddApplicationPart(thisAssembly)`;
  - `ILoansApi`→`LoansController` and `IDelinquencyRunsApi`→`DelinquencyRunsController` (scoped);
  - `LoanWebMapper` and `IdempotentExecutor` (singletons);
  - `AddProblemDetails`, `AddExceptionHandler<ProblemDetailsExceptionHandler>`, and the model-state factory.
  
  It does **not** register `IIdempotencyStore`; the host does, as in Java's `UseCaseConfiguration`.

### `loan-service/src/LoanServicing.Loans.Host/` (Sdk `Microsoft.NET.Sdk.Web`; refs Adapter.Web, Application)
- `Program.cs`:
  - reads `PORT` (default 8080) into `ConfigureKestrel(o => o.ListenAnyIP(port))`;
  - calls `AddLoanUseCases()` and `AddLoanWebAdapter()`;
  - sets up health checks: a `self` check tagged `live`, and a `ready` check that is Healthy only between `ApplicationStarted` and `ApplicationStopping`, mirroring Spring's readinessState;
  - maps `/health` (all checks), `/health/live` and `/health/ready` with the Spring-shaped JSON writer;
  - calls `UseExceptionHandler()` and `MapControllers()`;
  - ends with `public partial class Program;`.
- `UseCaseRegistration.cs`: a port of `UseCaseConfiguration`. It registers `TimeProvider.System`, `DelinquencyPolicy.Standard`, the three in-memory adapters, `InMemoryIdempotencyStore` and the six services, all as singletons.
- `Adapter/InMemoryLoanRepository.cs` (`ConcurrentDictionary`), `Adapter/LoggingLoanEventPublisher.cs` (`ILogger`, "Loan event: {Event}"), and `Adapter/RejectingExchangeRates.cs` (throws `InvalidAmount` with the Java message). The namespace is `LoanServicing.Loans.Host.Adapter`, mirroring Java `bootstrap.adapter`.
- `appsettings.json`: logging defaults and `"ApplicationName": "loan-service"` only.

### `loan-service/tests/LoanServicing.Loans.Adapter.Web.Tests/` (xunit, FluentAssertions, NSubstitute, Mvc.Testing)
- `WebTestHost.cs`: ports `WebTestApplication` + `WebTestSupport`. It builds a `WebApplication` on `UseTestServer()` with `AddLoanWebAdapter()`, NSubstitute use cases, and `InMemoryIdempotencyStore(TimeProvider.System)`. Helpers: `DraftLoan()`, `OriginateJson(amount)`, `PaymentJson(amount)`, and `Eur`.
- `LoansControllerTest.cs` (7 tests), `DelinquencyRunsControllerTest.cs` (5), `ProblemDetailsAdviceTest.cs` (10, one per mapping row, same names and assertions as Java), and `Idempotency/InMemoryIdempotencyStoreTest.cs` (2, with a nested `MutableClock : TimeProvider`).
- An extra test in `ProblemDetailsAdviceTest`: every concrete `DomainException` subtype in the domain assembly maps to a non-500 status. It replaces Java's compile-time exhaustiveness.

### `loan-service/tests/LoanServicing.Loans.Host.Tests/`
- `HealthEndpointsTest.cs` (2): 200, with a body that contains `"status":"UP"`.
- `LoanServiceEndToEndTest.cs` (1): originate → activate → pay → get, replay the payment, check the schedule has 12 installments. Same assertions as Java.
- `LoanServiceArchitectureTest.cs` (new, NetArchTest, runs over the Domain, Application, Adapter.Web and Host assemblies):
  - Domain and Application do not depend on `Microsoft.AspNetCore`, `Adapter` or `Host`;
  - Adapter.Web does not depend on `Host`;
  - the generated `...Adapter.Web.Api` DTOs are not used outside `...Adapter.Web` (ADR-0013);
  - adapter slices do not depend on each other.
  
  The existing `LoanArchitectureTest` stays unchanged.

## Steps
1. Copy the yaml, then add the package versions and the projects to the slnx.
2. Create the Adapter.Web project and its NSwag target. Run `dotnet build` and **read the generated `obj/.../LoanApi.g.cs`** to confirm these four things, and adjust the nswag settings or controller checks if needed:
   - the `[FromHeader(Name="Idempotency-Key")]` and `[Required]` attributes;
   - enum member names serialize as `PAID_IN_FULL`; if not, the mapper sets them explicitly and a test asserts all 5;
   - `DateOnly` works without NSwag's `DateFormatConverter`; otherwise use `DateTimeOffset` with the generated `yyyy-MM-dd` converter;
   - `[MinLength(1)]` on `loanIds` and `[RegularExpression]` on Money.
3. Write the mapper, controllers, idempotency, the exception handler and the DI extension.
4. Write the Host: Program, registrations, adapters and health.
5. Port the tests and add the architecture test.
6. Save a trail learning on the NSwag Partial-style choice, the runtime roll-forward, and the problem-details/`traceId` choice, then run `trail check`.

## Verification
- `dotnet build` then `dotnet test` from the root. All P2–P3 tests stay green, and the new tests pass.
- The `verify.yaml` filters: `dotnet test --filter FullyQualifiedName~Architecture`, `~Idempoten`, `~Vector`, `~Property`.
- Manual run: `PORT=8085 dotnet run --project loan-service/src/LoanServicing.Loans.Host`, then curl:
  - `POST /v1/loans` (with `Idempotency-Key`) → 201 + `Location`;
  - activation → 200;
  - payments → 200;
  - `GET` → 200;
  - `GET /v1/loans/not-a-uuid` → 400 problem+json;
  - `/health/live` and `/health/ready` → `{"status":"UP"}`.

## Expected differences to report
- Amounts past `decimal` range (28–29 digits) give a 400 validation error; Java's BigDecimal accepts them.
- The E2E test runs on Kestrel through `WebApplicationFactory` instead of an embedded Tomcat. The health content type is `application/json` instead of the Actuator vendor type.
- Domain-error exhaustiveness is enforced by a reflection test instead of the compiler.
