---
title: "P4 web adapter: NSwag Partial controllers, problem details without traceId, PORT from configuration"
author: Bench
date: 2026-12-18
branch: master
id: l-064946b3
scope: repo
status: active
src: agent
touches:
  - Directory.Packages.props
  - LoanServicing.slnx
  - contracts/openapi/loan-api.yaml
  - loan-service/src/LoanServicing.Loans.Adapter.Web/Api/DelinquencyRunsApi.cs
  - loan-service/src/LoanServicing.Loans.Adapter.Web/Api/LoansApi.cs
  - loan-service/src/LoanServicing.Loans.Adapter.Web/DelinquencyRunsController.cs
  - loan-service/src/LoanServicing.Loans.Adapter.Web/Idempotency/IIdempotencyStore.cs
  - loan-service/src/LoanServicing.Loans.Adapter.Web/Idempotency/IdempotencyConflict.cs
  - loan-service/src/LoanServicing.Loans.Adapter.Web/Idempotency/IdempotentExecutor.cs
  - loan-service/src/LoanServicing.Loans.Adapter.Web/Idempotency/InMemoryIdempotencyStore.cs
---

## Decided
- Generate the API from `contracts/openapi/loan-api.yaml` with NSwag.MSBuild at build time (`Partial` style, output under `obj/Generated`, not committed). NSwag names the generated classes `LoansApiController` / `ILoansApiController` (async `...Async` methods), not `LoansApi`; our `LoansController` implements the interface and is `[NonController]`, and an `[ApiController] partial` adds model validation. An invalid YAML fails the build.
- NSwag does not enforce the Idempotency-Key 1..255 length, and ignores `numberType`, so rates arrive as `double` and are cast to `decimal` in the mapper. The length check lives in `IdempotentExecutor.Execute`.
- Problem Details come from an `IExceptionHandler` plus the model-state factory; `CustomizeProblemDetails` strips ASP.NET's `traceId` and forces type/code on any framework 400, so bodies match Spring's.
- `PORT` is read from `builder.Configuration`, not `Environment`, so the test factory can override it with `UseSetting("PORT","0")`; otherwise `ListenAnyIP(8080)` clashes with `UseKestrel(0)`.
## Watch out
- `IdempotentExecutor` removes the generated `[JsonExtensionData]` property from the hash through a type-info modifier, so unknown JSON fields never change the hash.
- Write C# with the Write tool; bash heredocs broke on quotes.
In the code: loan-service/src/LoanServicing.Loans.Adapter.Web/loan-api.nswag, Idempotency/IdempotentExecutor.cs, loan-service/src/LoanServicing.Loans.Host/Program.cs
