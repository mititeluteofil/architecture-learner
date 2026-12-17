# Plan: port P4 `loan-service-boot` to .NET 10

P4 adds the HTTP API on top of the existing use cases, so this is two new projects, two new test projects and small edits to the existing ones. I have only read code so far: nothing has been built or run.

**What changed from P3 to P4**
- **Domain:** no Java changes. Every Java domain test already has a .NET counterpart, and the rounding vectors are identical.
- **Application:** one new port, `IdempotencyStore`. Nothing was removed.
- **Not needed yet:** P4 has no SQL, Kafka, JSON Schemas or Pact. I won't add DbUp, Npgsql, Confluent.Kafka, PactNet or Testcontainers.

## Files

```
contracts/openapi/loan-api.yaml                      byte copy of the Java file
loan-service/src/LoanServicing.LoanAdapterWeb/       controllers, mapping, errors
loan-service/src/LoanServicing.LoanBootstrap/        the runnable app, wiring only
loan-service/tests/LoanServicing.LoanAdapterWeb.Tests/
loan-service/tests/LoanServicing.LoanBootstrap.Tests/
```

I'll also edit `LoanServicing.slnx`, `Directory.Packages.props`, `DomainException` and its four subtypes, `Money.cs`, and `LoanArchitectureTests.cs`.

New packages:
- `NSwag.MSBuild` 14.8.0 (build only)
- `NSubstitute` 5.3.0 (replaces Mockito)
- `Microsoft.AspNetCore.TestHost` and `Microsoft.AspNetCore.Mvc.Testing` 10.0.16

## Steps

**1. Contract and code generation.** This comes first because it is the main tooling risk.
- ADR-0013 requires generated server interfaces. NSwag generates abstract controller bases and DTOs from the YAML into `obj/`, and an invalid YAML fails the build.
- I override NSwag's DTO template, because its defaults would break parity:
  - A missing `borrowerId` or `firstDueDate` would become an empty value instead of a 400.
  - Unknown fields would change the idempotency hash.
  - An empty string would pass the pattern checks.

**2. Application and domain**
- Add `IIdempotencyStore`.
- Add `Match` to `DomainException`, as `LoanState` already has. A new domain error then won't compile until it is mapped (ADR-0014).
- Print very small amounts as Java does (`1E-7`), because that text now appears in error responses.

**3. `LoanAdapterWeb`**
- **Controllers:** three, with the same idempotency scopes as Java.
- **Errors:** an exception filter produces the Problem Details, with the same statuses, types, codes, `instance` and Spring texts. 404, 405, 406 and 415 are covered too.
- **Large amounts:** the contract allows 33 digits but `decimal` holds about 28. The mapper never rounds silently; it returns the same 422 as Java.
- **Input parsing:** UUID, header and JSON rules follow Java's, not ASP.NET's looser or stricter defaults.

**4. `LoanBootstrap`**
- **Port:** `PORT`, default 8080.
- **Health:** `/health/live` and `/health/ready`, plus Actuator's other health paths.
- **Clock:** UTC. `TimeProvider.System` would use the machine's time zone for "today".
- **Idempotency store:** one lock per key with a 24-hour expiry, because `ConcurrentDictionary.GetOrAdd` can run the action twice.

**5. Tests: 46 ported Java cases**

| Java class | Cases |
|---|---|
| `LoansControllerTest` | 8 |
| `PaymentsControllerTest` | 4 |
| `DelinquencyRunsControllerTest` | 3 |
| `ProblemDetailsAdviceTest` | 16 |
| `LoanServiceArchitectureTest` | 7 |
| `LoanServiceEndToEndTest` (real random port) | 3 |
| `InMemoryIdempotencyStoreTest` | 5 |

- I'll add a few .NET-only tests for the risks above.
- One existing test changes: `the_port_rules_cover_all_nine_ports` becomes ten ports.

**6. Finish.** Run `graphify update .`. I won't commit unless you ask.

## Tests to run
1. `dotnet build --nologo -v q`, then check the generated code and confirm that a broken copy of the YAML fails the build.
2. `dotnet test --nologo -v q` and `dotnet test --logger trx` from the root, expecting 0 failed and 0 skipped. I'll also run the `Architecture`, `Vector` and `Idempoten` filters.
3. Start the app with `PORT=5081` and `curl` every row of the API and error tables, a replay, a key conflict and both health URLs.
4. Confirm that the YAML is byte-identical, `spec/` is untouched, and no stubs or markers remain.

## Differences I already expect to report
- **Extreme dates:** Java accepts years after 9999 or before 1. `DateOnly` cannot, so these return 400.
- **Bad idempotency key length:** the `detail` text will name the parameter, where Java's text appears to depend on compiler flags. Status, type and code are the same.
- **HEAD and OPTIONS:** Spring answers these automatically. They are not in the OpenAPI file, so I won't add them.
- **Health content type:** `application/json` instead of Actuator's vendor type.
- **Tooling:** NSwag abstract base classes replace the generated interfaces, and `Match` replaces Java's sealed `switch`.

The final summary will also list anything else I find along the way.