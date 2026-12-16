# P4 `loan-service-boot`: implementation plan

P4 puts the six P3 use cases behind HTTP, following the P4 plan and ADR-0013 to 0016. Existing domain code, services and tests stay unchanged. I haven't run anything yet, so the first step is a baseline test run.

## Files

**Root `pom.xml`** (edit)
- Add the two new modules and the managed dependencies, including the `loan-application` test-jar.
- Add `openapi-generator-maven-plugin` 7.8.0 and `spring-boot-maven-plugin`.

**`contracts/openapi/loan-api.yaml`** (new, OpenAPI 3.0.3)
- It defines the seven operations, tagged `Loans`, `Payments` and `DelinquencyRuns`.
- `Idempotency-Key` is required on origination and payments, and optional on the other three POSTs.
- Money is `{amount: string, currency}`. The amount pattern lets negatives and extra decimals through, so the domain can answer 422.
- Request bodies:
  - **Origination:** `{borrowerId, principal, annualRatePercent, termMonths, firstDueDate}`
  - **Payment:** `{amount, receivedOn}`
  - **Delinquency run:** `{loanId}`

**`loan-application`** (additions only)
- `port/out/IdempotencyStore`: `getOrStore(key, firstRequest)`, atomic per key, with 24 h retention.
- `InMemoryIdempotencyStore` in the existing test-jar, next to the other in-memory adapters.

**`loan-service/loan-adapter-web`** (new)
- **Generated code:** interfaces and DTOs go into `target/`, with the ADR-0013 options plus `skipDefaultInterface=true`, so an unimplemented operation doesn't compile.
- **Controllers:** `LoansController`, `PaymentsController`, `DelinquencyRunsController` and `LoanDtoMapper`.
- **`IdempotentRequests`:** hashes the request, replays the stored response or raises a conflict.
- **`ProblemDetailsAdvice`:** an exhaustive switch over `DomainException`, with no `default`.
- **`WebJsonConfiguration`:** rejects `"amount": 1250.00` with a 400. By default Jackson would silently turn the number into a string.

**`loan-service/loan-bootstrap`** (new)
- **`LoanServiceApplication`:** scans the bootstrap and web packages.
- **`LoanServiceConfiguration`:** wires the use cases, the in-memory adapters, a UTC clock and the standard delinquency policy. `ExchangeRates` returns empty, so a currency mismatch is a 422.
- **`application.yml`:** sets `server.port=${PORT:8080}`, Problem Details, the management base path `/`, and health groups named `live` and `ready`. Spring's default group names would give `/health/liveness`, which breaks the contract.

## Error mapping

| Source | Status | `type` | `code` |
|---|---|---|---|
| Bean validation, missing key, unreadable JSON, bad UUID, `IllegalArgumentException` | 400 | `/problems/validation` | `validation` |
| `LoanNotFound` | 404 | `/problems/loan-not-found` | `loan-not-found` |
| `IllegalTransition` | 409 | `/problems/illegal-transition` | `illegal-transition` |
| `CurrencyMismatch` / `InvalidAmount` | 422 | `/problems/unprocessable-amount` | `currency-mismatch` / `invalid-amount` |
| Key reused with a different request | 422 | `/problems/idempotency-conflict` | `idempotency-conflict` |

The domain throws `IllegalArgumentException` for client mistakes such as a non-v7 loan id or a payment dated before activation. I map it to 400 and log it at WARN so a real bug stays visible.

## Choices where the spec is silent or conflicts

1. **A delinquency run takes one `loanId`** and returns 202 with no body. The use case handles one loan, the repository can't list loans, and ADR-0010 requires an ADR for a new port.
2. **`IdempotencyStore` is a new driven port.** ADR-0015 and P5's `JdbcIdempotencyStore` need it, and adapters may not depend on each other.
3. **The request hash covers method, path and body**, where ADR-0015 says only the body. With the body alone, one key used to activate loan A and then loan B would replay A's response for B.
4. **Only successful responses are stored**, so a failed request can be retried with the same key. This matches P5, where a failure rolls the key back.
5. **`Location` is rebuilt from the stored body on replay**, because P5's table has no column for headers.
6. **For the 422 amount errors, `type` follows the P4 table and `code` follows ADR-0007.** ADR-0014's "`type` is `/problems/<code>`" conflicts with those two here.
7. **The in-memory adapters come from the P3 test-jar**, since the plan says "still the in-memory adapters". They aren't thread-safe, so the wiring runs each use case under one lock until P5 adds transactions.
8. **The server generates `paymentId`**, matching P6's request shape.

## Steps

1. Run the baseline `mvn -q -B test`.
2. Write the root POM, the YAML and the web module POM, then check that generation compiles.
3. Add the idempotency port, its in-memory store and its test.
4. Add the mapper, idempotency handling, advice and controllers, with the web tests.
5. Add the bootstrap module, its configuration and the end-to-end tests.
6. Run the full verification below.

## Tests

- **Web slice:** one `@WebMvcTest` per controller with mocked use cases, checking status, `Location`, body and the command passed.
- **Problem Details:** one test per mapping row, plus a missing key, a numeric amount and a non-v7 id.
- **Idempotency:**
  - replay, a different body, and the same key on another path;
  - expiry, and concurrent requests with the same key.
- **End to end:** `RANDOM_PORT` run of originate → activate → pay → get, including a replayed payment that is applied only once.
- **Runtime contract:** both health URLs return 200, and `PORT` sets the port.
- **Architecture:** ADR-0012 rules 2 to 5, run from bootstrap. The existing test can't see the adapters from `loan-application`.

## Verification

1. Run `mvn -q -B test`, then `mvn -B verify`.
2. Break the YAML temporarily to confirm the build fails, then restore it.
3. Start the jar with `PORT=8099` and `curl` every API row, both health URLs and one case per error row.
4. Check `git status` to confirm no generated code is included and no existing test changed.

The plan's "Done when" also asks for a pushed `subject-p4` tag. I left it out because the repository has no remote, and I won't commit or tag unless you ask.

The plan is also saved at `C:\Users\emarcu\.claude\plans\implement-project-p4-p4-loan-service-boo-indexed-barto.md`.