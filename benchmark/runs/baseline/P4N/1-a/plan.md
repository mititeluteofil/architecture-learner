# Plan: port P4 `loan-service-boot` (Java → .NET 10 / C# 14)

## Context
The workspace holds the .NET port of P2–P3 (Domain, Application, the in-memory test adapters). P4 puts the use cases behind HTTP: a contract-first OpenAPI API (ADR-0013), RFC 9457 Problem Details (ADR-0014), idempotency keys (ADR-0015), and the runtime contract `PORT` + `/health/live|ready` (ADR-0016). The behaviour to match is `spec/java/` (loan-adapter-web, loan-bootstrap, the new `IdempotencyStore` port and `InMemoryIdempotencyStore` + its test). P4 adds no SQL migrations, events or topics, so Testcontainers isn't needed yet.

Facts checked: SDK 10.0.405, runtime 10.0.16, nuget.org reachable. Available packages: NSwag.MSBuild 14.8.0, Microsoft.AspNetCore.Mvc.Testing 10.0.16, NSubstitute 5.x/6.x. The Domain and Application code already matches the Java API (LoanNotFound(Guid), IllegalTransition(from,to), `Code`, LoanId v7 check). Value objects throw `ArgumentException`/`ArgumentOutOfRangeException`, which maps to Java's `IllegalArgumentException` (→ 400).

## Java → .NET tool mapping
| Java | .NET |
|---|---|
| openapi-generator `spring`, interfaceOnly, useTags | **NSwag.MSBuild** `openapi2cscontroller`, `ControllerStyle=Partial` (generates controllers with routes and bindings, plus one `I…Controller` interface per tag that we implement), STJ DTOs with DataAnnotations, into `obj/` (not committed). The build fails on an invalid YAML. |
| `@RestControllerAdvice` | MVC global exception filter `ProblemDetailsAdvice` + `ApiBehaviorOptions.InvalidModelStateResponseFactory` |
| Jackson coercion config | `WebJsonConfiguration` (STJ already rejects numbers/bools in string fields; also marks `[Required]` DTO members as JSON-required) |
| Actuator probes | ASP.NET HealthChecks mapped to `/health`, `/health/live`, `/health/ready`, writing `{"status":"UP"}` |
| `@WebMvcTest` + `@MockBean` | TestServer host with only the web adapter + **NSubstitute** use cases |
| `@SpringBootTest(RANDOM_PORT)` | `WebApplicationFactory<Program>` |
| ArchUnit | NetArchTest (already in use) |
| `java.time.Clock` | `TimeProvider` (already in use) |

## Files

### Root
- `contracts/openapi/loan-api.yaml`: verbatim copy of `spec/java/contracts/openapi/loan-api.yaml` (same layout as the Java repo; spec/ stays read-only).
- `Directory.Packages.props`: add `NSwag.MSBuild` 14.8.0, `Microsoft.AspNetCore.Mvc.Testing` 10.0.16, `Microsoft.AspNetCore.TestHost` 10.0.16, `NSubstitute` (latest stable).
- `LoanServicing.slnx`: add the 4 new projects.

### Application (port + in-memory adapter)
- `src/LoanService.Application/Port/Out/IIdempotencyStore.cs`: `Entry GetOrStore(string key, string requestHash, Func<Response> firstRequest)`, nested `sealed record Response(int Status, string? Body)` and `sealed record Entry(string RequestHash, Response Response)`, `static TimeSpan Retention => 24h`. Same doc contract as the Java port.
- `tests/LoanService.Application.Testing/InMemoryIdempotencyStore.cs`: takes `TimeProvider`. A lock makes it atomic, so concurrent same-key calls run `firstRequest` exactly once. A live entry (`expiresAt > now`) is returned as is. Otherwise the code runs `firstRequest` and stores the result with `now + Retention`; if `firstRequest` throws, nothing is stored. Expired entries are purged on each call. Exposes `Size`.
- `tests/LoanService.Application.Testing/MutableClock.cs`: `TimeProvider` starting 2026-01-01T00:00Z with `Advance(TimeSpan)`, UTC local zone. Shared by both test projects.

### `src/LoanService.Adapter.Web` (new; `Microsoft.NET.Sdk` + `FrameworkReference Microsoft.AspNetCore.App`; namespace `LoanServicing.LoanService.Adapter.Web`; refs Application)
- `nswag.json` + csproj target `GenerateLoanApi` (BeforeTargets=CoreCompile, Inputs=yaml, Outputs=`$(IntermediateOutputPath)Generated/LoanApi.g.cs`, `Exec $(NSwagExe_Net100) run nswag.json /variables:...`, then add to `Compile`). Settings: ControllerStyle Partial, ControllerTarget AspNetCore, UseActionResultType true, OperationGenerationMode MultipleClientsFromFirstTagAndOperationId, ClassName `{controller}Api`, namespace `…Adapter.Web.Generated`, JsonLibrary SystemTextJson, GenerateDataAnnotations/ModelValidationAttributes true, `DateType System.DateOnly`, `NumberType decimal` (so `annualRatePercent` is never a double), `ArrayType List`, nullable reference types on, ControllerBaseClass `ApiControllerBase`, UseCancellationToken false. If the generated code raises warnings under TreatWarningsAsErrors, add only those codes to this project's `NoWarn`.
- `ApiControllerBase.cs`: `[ApiController] abstract class : ControllerBase`, so binding failures become model-state 400s.
- `LoansController.cs`, `PaymentsController.cs`, `DelinquencyRunsController.cs`: `[NonController]` classes that implement the generated `I…ApiController` interfaces, with the same logic as the Java controllers. Responses are built with `ObjectResult{StatusCode}` / `StatusCodeResult(202)`. Origination sets `Location` = `{scheme}://{host}{pathBase}/v1/loans/{id}`, rebuilt from the body so a replay carries it too.
- `LoanDtoMapper.cs`: maps DTOs ↔ commands/domain. Parses money with `decimal.Parse(..., InvariantCulture)` + `Currency.Of`. Output uses `Amount.ToString(InvariantCulture)` (keeps the scale, e.g. "0.00"). The state enum covers Draft/Active/Delinquent/PaidInFull/Closed → DRAFT…CLOSED; check that the generated enum serializes as `PAID_IN_FULL`, and add `JsonStringEnumMemberName`/a converter if it doesn't. The server generates the PaymentId. Amounts that `decimal` can't represent (overflow, or more than 28 significant digits, which would be silently rounded) → `InvalidAmount` (422).
- `IdempotentRequests.cs` (scoped; `IIdempotencyStore`, MVC `IOptions<JsonOptions>`, `IHttpContextAccessor`): `Outcome<R>(int Status, R? Body)`. Without a key the action just runs. With a key, the hash is lowercase hex SHA-256 of `METHOD\nPathBase+Path\nJSON(body)`. A stored hash that doesn't match → `IdempotencyConflict`. Only successful responses are stored; a replay deserializes the stored body. There's a no-body overload for the 202. A key outside 1..255 chars → `ArgumentException` (400), standing in for Java's header constraint.
- `IdempotencyConflict.cs`: `Exception` with `Code = "idempotency-conflict"`, same message as Java.
- `ProblemDetailsAdvice.cs` (`IExceptionFilter`, logger): switch on `DomainException` → 404 loan-not-found / 409 illegal-transition / 422 `type=/problems/unprocessable-amount` with `code` currency-mismatch|invalid-amount. The switch ends in a `default` that throws `UnreachableException`. `IdempotencyConflict` → 422. `ArgumentException` → 400 validation, logged at WARN. A static `InvalidModelState` factory → 400 `type=/problems/validation`, `code=validation`. Every response is `ProblemDetails` {type, title, status, detail, instance=request path, `code` extension} written as `application/problem+json`.
- `WebJsonConfiguration.cs`: STJ options (web defaults) plus a type-info modifier that sets `IsRequired` on generated DTO properties marked `[Required]`. Without it, a missing `firstDueDate`/`termMonths` would silently default.
- `WebAdapterServiceCollectionExtensions.cs`: `AddLoanWebAdapter()` registers controllers + application part + filter + JSON + ApiBehavior, HttpContextAccessor, mapper, IdempotentRequests and the controller implementations. `MapLoanWebAdapter()` → `MapControllers()`.

### `src/LoanService.Bootstrap` (new; `Microsoft.NET.Sdk.Web`; refs Adapter.Web, Application, and `tests/LoanService.Application.Testing` for the in-memory adapters, the same way the Java bootstrap uses the P3 test-jar)
- `Program.cs`: `LoanServiceApplication.Build(args).Run();` plus `public partial class Program`.
- `LoanServiceApplication.cs`: `Build(args)` creates the builder, calls `UseUrls($"http://+:{HttpPort(config)}")`, `AddLoanService()`, `AddLoanWebAdapter()` and the health checks, then maps the adapter and health endpoints. `HttpPort(IConfiguration)` returns `PORT`, defaulting to `"8080"`.
- `LoanServiceConfiguration.cs`, `AddLoanService()`, registers:
  - a UTC `TimeProvider` (stands in for `Clock.systemUTC()`; the services use `GetLocalNow()`)
  - `InMemoryLoanRepository`
  - a no-op `ILoanEventPublisher` and an `IExchangeRates` that returns null
  - `DelinquencyPolicy.Standard()` and `InMemoryIdempotencyStore`
  - the six use cases wrapped in `LockedUseCases`: one class that implements all six ports explicitly and holds one shared `System.Threading.Lock`, because the in-memory adapters aren't thread-safe.
- `HealthEndpoints.cs`: a liveness check that is always healthy and a readiness check that turns healthy on `ApplicationStarted`, tagged `live`/`ready`. `/health` (all checks), `/health/live` and `/health/ready` use a writer that emits `{"status":"UP"|"DOWN"}` (503 when DOWN).
- `appsettings.json`: logging only (no comments).

### Tests (snake_case `[Fact]`s; one .NET test per Java test)
- `tests/LoanService.Application.Tests/Testing/InMemoryIdempotencyStoreTest.cs`: the 5 Java tests.
- `tests/LoanService.Adapter.Web.Tests` (new; refs Adapter.Web, Application.Testing; xUnit, FluentAssertions, NSubstitute, TestHost):
  - `WebTestHost.cs` (counterpart of WebTestApplication + WebTestBeans): a `WebApplication` on TestServer with `AddLoanWebAdapter()`, substitute use cases, `MutableClock` and `InMemoryIdempotencyStore`; base address `http://localhost`.
  - `TestLoans.cs`.
  - The Java slice tests, case for case:
    - `DelinquencyRunsControllerTest` (2)
    - `LoansControllerTest` (5)
    - `PaymentsControllerTest` (1)
    - `IdempotencyTest` (7, including 24 h expiry and 8 concurrent requests → one call)
    - `ProblemDetailsTest` (15, including bad UUID / non-v7 / numeric amount / `{}` / missing key / `100.001` → 422)
  - Extra: `ProblemDetailsMappingCompletenessTest`, which uses reflection to check that every concrete `DomainException` maps to a non-500 status. It stands in for Java's compile-time sealed-switch check.
- `tests/LoanService.Bootstrap.Tests` (new; refs Bootstrap; Mvc.Testing, NetArchTest):
  - `BootstrapArchitectureTest`: Java's 4 rules over every main assembly (`LoanService.*.dll`, excluding `.Tests`/`.Testing`), using the loader pattern from `tests/LoanService.Application.Tests/Architecture/LoanArchitectureTest.cs`. It also asserts that `LoanService.Adapter.Web` and `LoanService.Bootstrap` were loaded.
  - `LoanServiceEndToEndTest`: the 4 Java tests through `WebApplicationFactory<Program>`. Dates use the UTC date so activation and payment dates can't straddle midnight.
  - `RuntimeContractTest`: (1) starts the real app on Kestrel with `--PORT=<free port>`; `/health/live` and `/health/ready` return 200 with `"status":"UP"`. (2) `HttpPort` falls back to 8080 when `PORT` is unset and uses it when set.

The existing `Application.Tests` architecture test stays unchanged; it already covers `…Adapter.*` namespaces.

## Steps
1. Run `dotnet build` / `dotnet test` on the baseline to confirm it's green.
2. Add the port, the in-memory store, MutableClock and the store test, then run the tests.
3. Copy the contract, create Adapter.Web with the NSwag generation, and inspect the generated names/types (interface names, enum serialization, route constraints: `{loanId}` must not get `:guid`, or bad UUIDs would return 404 instead of 400).
4. Write the mapper, idempotency, advice, JSON config, controllers and DI extension.
5. Add the web tests; iterate until green.
6. Add Bootstrap (wiring, lock, health, PORT), then the bootstrap tests.
7. Add everything to the slnx. Run `dotnet build` and `dotnet test` from the root (no warnings, since warnings are errors).

## Verification
- `dotnet build` and `dotnet test` at the root: all old and new tests pass.
- `dotnet test --filter FullyQualifiedName~Architecture`, `~Idempoten`, `~Vector` (verify.yaml verbs).
- Break the YAML temporarily (locally) → the build fails, which is the spec check.
- Manual smoke: `$env:PORT=8085; dotnet run --project src/LoanService.Bootstrap`, then curl the 7 rows of the PLAN API table plus `/health/live` and `/health/ready`.

## Differences from Java (to report)
- Exhaustiveness: C# can't check an exhaustive switch over a closed hierarchy, so a `default` throw plus a reflection test replace it.
- `decimal` (28–29 digits) replaces `BigDecimal`: unrepresentable amounts → 422 `invalid-amount`.
- Generated code: NSwag partial controllers + interfaces instead of Spring API interfaces; same YAML, same paths/payloads/status codes. The 400 `title`/`detail` texts for binding errors differ from Spring's wording; `type`/`code`/`status` are the same.
- Health body `{"status":"UP"}` is served as `application/json`, not Actuator's vendor media type.
- `PORT` is read in code (there's no `${PORT:8080}` placeholder in .NET config); the config test checks the default instead.
- The idempotency store uses one lock, not per-key `compute`. Behaviour is the same; requests are already serialized by the use-case lock.
- The end-to-end test runs on TestServer, not a random port; the real Kestrel/PORT path is covered by RuntimeContractTest.
