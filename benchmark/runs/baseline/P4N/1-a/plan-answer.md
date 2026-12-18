This is the plan for porting P4. I read the Java P4 code, the PLAN, ADRs 0013–0016, the stack pack and the current .NET solution. I made no edits apart from the plan file at `.bench/plans/port-project-p4-p4-loan-service-boot-precious-liskov.md`.

## Context
The workspace has the .NET port of P2–P3: Domain, Application, and the in-memory adapters under `tests/LoanService.Application.Testing`. P4 adds:
- an HTTP API generated from the OpenAPI file (ADR-0013)
- errors as RFC 9457 Problem Details (ADR-0014)
- idempotency keys (ADR-0015)
- the runtime contract: `PORT` and `/health/live|ready` (ADR-0016)

P4 has no SQL migrations, events or Kafka, so Testcontainers isn't needed yet.

What I checked:
- SDK 10.0.405 and runtime 10.0.16 are installed, and nuget.org is reachable.
- NSwag.MSBuild 14.8.0, Microsoft.AspNetCore.Mvc.Testing 10.0.16 and NSubstitute are available.
- The existing Domain and Application API already match the Java code. Value objects throw `ArgumentException`, which plays the role of Java's `IllegalArgumentException` (→ 400).

## Java → .NET tools
| Java | .NET |
|---|---|
| openapi-generator (`spring`, `interfaceOnly`, `useTags`) | **NSwag.MSBuild** `openapi2cscontroller` with `ControllerStyle=Partial`. It writes the controllers (routes and parameter binding) and one interface per tag into `obj/`, and we implement the interfaces. An invalid YAML fails the build. |
| `@RestControllerAdvice` | A global MVC exception filter `ProblemDetailsAdvice`, plus a factory for the 400s from failed model binding |
| Jackson coercion config | `WebJsonConfiguration`. System.Text.Json already rejects numbers in string fields; this also makes `[Required]` fields required in JSON. |
| Actuator probes | HealthChecks at `/health`, `/health/live` and `/health/ready`, answering `{"status":"UP"}` |
| `@WebMvcTest` + `@MockBean` | An in-memory test server with only the web adapter, and NSubstitute fakes for the use cases |
| `@SpringBootTest` | `WebApplicationFactory<Program>` |
| ArchUnit, `Clock` | NetArchTest and `TimeProvider` (both already used) |

## Files

**Root**
- `contracts/openapi/loan-api.yaml`: an exact copy of the Java contract.
- `Directory.Packages.props`: add the packages above.
- `LoanServicing.slnx`: add the 4 new projects.

**Application**
- New `Port/Out/IIdempotencyStore.cs`. It has `GetOrStore(key, hash, Func<Response>)`, nested `Response` and `Entry` records, and a 24 h `Retention`.
- `Application.Testing` gets:
  - `InMemoryIdempotencyStore`: locked, so the first request runs once per key. Nothing is stored if it throws, and expired entries are purged.
  - `MutableClock`, shared by both test projects.

**`src/LoanService.Adapter.Web`** (new)
- **NSwag build target and `nswag.json`.** Key settings:
  - numbers become `decimal`, never `double`
  - dates become `DateOnly`
  - System.Text.Json DTOs with validation attributes
  - a base class marked `[ApiController]`
- **`LoansController`, `PaymentsController`, `DelinquencyRunsController`.** They implement the generated interfaces with the same logic as Java. The `Location` header is rebuilt from the response body, so a replay carries it too.
- **`LoanDtoMapper`.** It turns DTOs into commands and domain objects into DTOs. Amounts keep their scale on output, so zero is `"0.00"`.
- **`IdempotentRequests`.** The request hash is SHA-256 over `METHOD\npath\nJSON(body)`. Only successful responses are stored. A different hash for the same key gives a 422 conflict.
- **`IdempotencyConflict` and `ProblemDetailsAdvice`:**
  - 404 `loan-not-found`
  - 409 `illegal-transition`
  - 422 `/problems/unprocessable-amount`, with `code` `currency-mismatch` or `invalid-amount`
  - 422 `idempotency-conflict`
  - 400 `validation`, for `ArgumentException` (logged at WARN) and for invalid input
  - Bodies are `application/problem+json` with a `code` field.
- **`WebJsonConfiguration` and `AddLoanWebAdapter()` / `MapLoanWebAdapter()`.**

**`src/LoanService.Bootstrap`** (new, ASP.NET Core web app)
- It references `Application.Testing` for the in-memory adapters, the same way the Java bootstrap uses the P3 test-jar.
- `Program` reads `PORT` (default 8080) through `LoanServiceApplication.Build(args)`.
- `LoanServiceConfiguration` wires:
  - a UTC `TimeProvider`
  - the in-memory repository
  - an event publisher that does nothing and exchange rates that never find a rate
  - `DelinquencyPolicy.Standard()` and the in-memory idempotency store
  - the six use cases behind one shared lock (`LockedUseCases`), because the in-memory adapters aren't thread-safe
- `HealthEndpoints`: liveness and readiness checks.

**Tests: every Java test gets a .NET test**
- `Application.Tests/Testing/InMemoryIdempotencyStoreTest`: 5 tests.
- `tests/LoanService.Adapter.Web.Tests` (new), with a `WebTestHost` and `TestLoans` helper:

  | Test class | Tests |
  |---|---|
  | `DelinquencyRunsControllerTest` | 2 |
  | `LoansControllerTest` | 5 |
  | `PaymentsControllerTest` | 1 |
  | `IdempotencyTest` | 7, incl. 24 h expiry and 8 concurrent requests → one call |
  | `ProblemDetailsTest` | 15 |

  One extra test checks by reflection that every domain exception is mapped.
- `tests/LoanService.Bootstrap.Tests` (new):
  - `BootstrapArchitectureTest`: the 4 Java layering rules over every main assembly.
  - `LoanServiceEndToEndTest`: 4 tests.
  - `RuntimeContractTest`: 2 tests. One starts the real server with `--PORT`; the other checks the 8080 default.

## Steps
1. Confirm the current solution builds and its tests pass.
2. Add the idempotency port, the in-memory store and its tests.
3. Copy the contract, set up NSwag generation, and inspect the generated code. Three things to check:
   - the names of the generated interfaces
   - whether `PAID_IN_FULL` serializes correctly
   - that `{loanId}` gets no `:guid` route constraint, which would turn a bad UUID into a 404 instead of a 400
4. Write the web adapter, then its tests.
5. Write the bootstrap, then its tests.
6. Run `dotnet build` and `dotnet test` from the root. Warnings count as errors.

## Verification
- Run `dotnet build` and `dotnet test` at the root, plus the filters `~Architecture`, `~Idempoten` and `~Vector`.
- Break the YAML temporarily to confirm the build fails.
- Start the app with `PORT=8085` and run `dotnet run` on the bootstrap project. Then curl the 7 routes in the PLAN table, `/health/live` and `/health/ready`.

## Differences from Java (to repeat in the final summary)
- **Missing-mapping check:** C# can't force a switch to cover every domain exception at compile time. A fallback branch that throws, plus the reflection test, replace that check.
- **Number precision:** `decimal` holds 28–29 digits, unlike `BigDecimal`. Amounts it can't represent get a 422 `invalid-amount`.
- **400 messages:** for input errors, the `title` and `detail` text differ from Spring's wording. `type`, `code` and `status` are the same.
- **Health:** the response is served as `application/json`, not Actuator's vendor media type. The body `{"status":"UP"}` is the same.
- **`PORT`:** it is read in code rather than through a `${PORT:8080}` config placeholder, which .NET doesn't support. The config test checks the default instead.
- **Idempotency store:** it uses one lock rather than Java's per-key locking. Behaviour is the same, since the use cases already run one at a time.
- **End-to-end test:** it runs on the in-memory test server rather than a random port. The real server and `PORT` are covered by `RuntimeContractTest`.