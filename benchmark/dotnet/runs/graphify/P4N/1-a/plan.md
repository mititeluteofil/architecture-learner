# Port P4 `loan-service-boot` to .NET 10

## Context

The workspace holds the .NET port of P2–P3 (domain, application, tests). P4 puts those use cases behind HTTP:
OpenAPI contract-first (ADR-0013), RFC 9457 Problem Details (ADR-0014), idempotency keys (ADR-0015), and the
`PORT` + health contract (ADR-0016). Persistence and messaging stay out; the adapters are still in memory.
The result must behave like `spec/java` on the wire, with every Java test ported.

**P3 → P4 delta in existing modules** (checked file by file):
- Domain: no Java change. All Java domain tests already have .NET counterparts, and the rounding vectors are identical.
- Application: one new out-port, `IdempotencyStore`. Nothing was removed.

P4 has no SQL, Kafka, JSON Schema or Pact, so DbUp, Npgsql, Confluent.Kafka, PactNet and Testcontainers are **not** added.

## Target layout

```
contracts/openapi/loan-api.yaml                      byte copy of spec/java/contracts/...
loan-service/src/LoanServicing.LoanAdapterWeb/       class library, FrameworkReference Microsoft.AspNetCore.App -> LoanApplication
loan-service/src/LoanServicing.LoanBootstrap/        Microsoft.NET.Sdk.Web exe -> LoanAdapterWeb
loan-service/tests/LoanServicing.LoanAdapterWeb.Tests/
loan-service/tests/LoanServicing.LoanBootstrap.Tests/
```
The names match the namespaces the existing `LoanArchitectureTests` already lists. Add all four to `LoanServicing.slnx`.

`Directory.Packages.props` additions: `NSwag.MSBuild` 14.8.0 (build only, `PrivateAssets=all`), `NSubstitute` 5.3.0
(for Mockito), `Microsoft.AspNetCore.TestHost` and `Microsoft.AspNetCore.Mvc.Testing` 10.0.16 (matches the installed runtime).

## Steps

### 1. Contract and code generation (do first: the only tooling risk)
- Copy the YAML with `cp`; check with `cmp`.
- `LoanAdapterWeb/nswag.json`: `runtime: Net100`, `fromDocument.url` = the YAML, `openApiToCSharpController` with
  `controllerStyle: Abstract`, `controllerTarget: AspNetCore`, `useActionResultType`, `generateModelValidationAttributes`,
  `operationGenerationMode: MultipleClientsFromFirstTagAndOperationId`, `jsonLibrary: SystemTextJson`,
  `dateType: System.DateOnly`, nullable reference types, `templateDirectory: CodeGen`.
- An MSBuild target runs `$(NSwagExe_Net100) run nswag.json` before compile, with Inputs/Outputs, writing to `obj/`.
  Generated code is not committed, and an invalid YAML fails the build (as in Java).
- Override one template, `CodeGen/Class.liquid`, because the default DTOs differ from the Java ones:
  - every property is nullable + `[Required]`. By default a missing `borrowerId` or `firstDueDate` silently becomes zero / 0001-01-01;
  - no `AdditionalProperties` bag: unknown fields must not change the idempotency hash;
  - own `[ContractPattern]` attribute: .NET's `RegularExpression` accepts `""`, Java's `@Pattern` does not.
- DTOs keep their schema names; use `using Dto = LoanServicing.LoanAdapterWeb.Generated;` to separate `Dto.Loan` from the domain `Loan`.

### 2. Application and domain
- New `Port/Out/IIdempotencyStore.cs`: `StoredResponse ComputeIfAbsent(string key, Func<StoredResponse> action)` and a
  nested record `StoredResponse(RequestHash, Status, Location?, Body)`.
- `DomainException`: add abstract `Match<T>` (same idiom as `LoanState.Match`), implemented by the four subtypes. This keeps
  ADR-0014's "a new domain exception doesn't compile until it's mapped".
- `Money.Text`: print very small values like `BigDecimal.toString()` (`1E-7`), as the text now reaches clients in `detail`.

### 3. `LoanAdapterWeb`
| File | Content |
|---|---|
| `LoansController`, `PaymentsController`, `DelinquencyRunsController` | derive from the generated bases; same scopes as Java (`originate`, `activate:<id>`, `close:<id>`, `payment:<id>`, `delinquency-run`); map the command **before** entering the idempotent section |
| `LoanMapper` | DTO ↔ domain. Contract amounts can have 33 digits, `decimal` holds 28: strip trailing fraction zeros, and if it still does not fit throw `InvalidAmount` with the Java text. Never round silently. Unknown currency → 400 with no `detail` (Java's message is null) |
| `IdempotentExecution`, `IdempotencyConflict` | SHA-256 hex of the request DTO's JSON; a null key bypasses the store; compare hash → conflict; replay status, `Location` and body |
| `ProblemDetailsAdvice` (`IExceptionFilter`) | `DomainException.Match` → 404 / 409 / 422 / 422; conflict 422; `ArgumentException` → 400; `ArgumentNullException` and anything else → logged 500 with the fixed text |
| `Problem` writer | `application/problem+json`; member order type, title, status, detail, instance, code; `instance` = request path |
| `RequestBinding` | binders for the UUID path value (Java `UUID.fromString` rules, not `Guid`'s braces / N format) and for `Idempotency-Key` (empty is *present* and fails the 1–255 size rule); a body formatter; an invalid-model response using Spring's texts (`Failed to read request`, `Invalid request content.`, `Required header '…' is not present.`) |
| `JacksonConverters` | JSON case-sensitive, nulls omitted, no number→string; keep Jackson's accepted coercions for int, UUID and date fields |
| `ContractFilter` (`IResourceFilter`) | exact path (case and trailing slash), 415, 406. Unmatched 404/405 get `about:blank` problems through status-code pages |
| `WebAdapterExtensions` | `AddLoanWebAdapter()` / `UseLoanWebAdapter()`, replacing `WebAdapterConfiguration` and `StrictStringsConfig` |

JSON responses use `application/json` without a charset, and relaxed escaping, as Jackson writes them.

### 4. `LoanBootstrap`
- `LoanServiceApplication` (explicit `Main`), `UseCaseConfiguration.AddLoanUseCases()` (singletons, 24 h TTL), `appsettings.json` (log levels only).
- `PORT`, default 8080, through `UseUrls`; `Server` header off.
- `UtcClock : TimeProvider` with `LocalTimeZone = Utc`. `TimeProvider.System` would use the machine's zone in `Today()`; Java uses `Clock.systemUTC()`.
- `Memory/`: `InMemoryLoanRepository` (concurrent, stores copies), `LoggingEventPublisher`, `NoExchangeRates`, and
  `InMemoryIdempotencyStore`: one lock per key, because `ConcurrentDictionary.GetOrAdd` can run the factory twice; failures are not stored; expiry at exactly TTL.
- Health checks: `/health/live`, `/health/ready`, plus Actuator's `/health`, `/health/liveness`, `/health/readiness`; body `{"status":"UP"}` (`/health` also lists its groups).

### 5. Tests (snake_case names, as in the repo)
| Java class | Cases | .NET |
|---|---|---|
| `LoansControllerTest` | 8 | `LoansControllerTests` |
| `PaymentsControllerTest` | 4 | `PaymentsControllerTests` |
| `DelinquencyRunsControllerTest` | 3 | `DelinquencyRunsControllerTests` |
| `ProblemDetailsAdviceTest` | 16 | `ProblemDetailsAdviceTests` |
| `LoanServiceArchitectureTest` | 7 rules | `LoanServiceArchitectureTests` (NetArchTest over all four assemblies) |
| `LoanServiceEndToEndTest` | 3 | `LoanServiceEndToEndTests` (`WebApplicationFactory` + `UseKestrel(0)`: a real random port) |
| `InMemoryIdempotencyStoreTest` | 5 | `InMemoryIdempotencyStoreTests` |

- 46 ported cases. `WebTestSupport` becomes a TestServer fixture with NSubstitute ports and a map-backed store.
- Edit `LoanArchitectureTests.the_port_rules_cover_all_nine_ports` → ten ports, adding `IIdempotencyStore`. No other existing test changes.
- A few .NET-only tests for porting risks: missing/null UUID and date; 33-digit amount; unknown field on replay; empty key over
  Kestrel; 404/405/406/415 problems; exact content types; UTC clock; `PORT`; architecture rules not vacuous.

### 6. Finish
Run `graphify update .` (CLAUDE.md asks for it after adding many files). No commit unless asked.

## Verification
1. After step 1: `dotnet build --nologo -v q`; inspect the generated file in `obj/`; break a copy of the YAML to confirm that the build fails.
2. `dotnet build` and `dotnet test --nologo -v q` from the root, then `dotnet test --logger trx`: 0 failed, 0 skipped. Also the `Architecture`, `Vector` and `Idempoten` filters.
3. Run the app with `PORT=5081` and `curl` every row of the PLAN's API and error tables, replay and conflict, and both health URLs.
4. `cmp` the YAML; `git status spec/` is clean; no `TODO`, `LEARNER` or `NotImplementedException`.

## Differences to report in the final summary
- **Dates after year 9999 or before year 1:** Java's `LocalDate` accepts them, `DateOnly` cannot → 400.
- **`detail` for a bad key length:** names the parameter; Java's text depends on compiler flags (`arg0` / `arg1`). Status, type and code are the same.
- **HEAD and OPTIONS:** Spring answers them implicitly; they are not in the OpenAPI file and are not added.
- **Health content type:** `application/json` instead of Actuator's vendor type.
- **Tools:** NSwag abstract base classes instead of openapi-generator interfaces; `Match` instead of a sealed `switch`.
- Anything else found during the work.
