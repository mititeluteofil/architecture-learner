Nothing is built or run yet; this is the plan only. It's saved at `C:\Users\tmititelu\.claude\plans\implement-project-p4-p4-loan-service-boo-parallel-curry.md`. I couldn't hand it over through the usual approval step because that tool isn't available in this session.

## What gets built
1. **Parent `pom.xml`**
   - Add two modules: `loan-service/loan-adapter-web` and `loan-service/loan-bootstrap`.
   - Pin `openapi-generator-maven-plugin` 7.8.0 and `spring-boot-maven-plugin` 3.3.5. The parent only imports the Boot BOM, so plugin versions must be set by hand.

2. **`contracts/openapi/loan-api.yaml`** (OpenAPI 3.0.3), the source of truth under ADR-0013:
   - the seven endpoints from the plan's table;
   - the `Idempotency-Key` header on every POST, required on origination and payments;
   - money as `{amount: string, currency}`;
   - Problem Details responses as `application/problem+json`.

3. **`loan-adapter-web`**
   - The generator settings follow ADR-0013 (`spring`, `interfaceOnly`, `useSpringBoot3`, `useTags`). Generated model names get a `Dto` suffix so they don't clash with the domain's `Money` and `Installment`. The build fails if the YAML is invalid, which covers the plan's spec check.
   - `LoansController` and `DelinquencyRunsController` implement the generated interfaces.
   - `LoanWebMapper` converts DTOs to commands and back. Amounts are re-scaled on output so `Money` shows as `"1250.00"`.
   - **`ProblemDetailsAdvice`**:
     - any 400 raised by Spring → `/problems/validation`;
     - an exhaustive `switch` over the sealed `DomainException`: 404, 409, and 422 for `CurrencyMismatch`/`InvalidAmount`;
     - `IllegalArgumentException` → 400, which covers non-v7 UUIDs and bad term or rate;
     - `IdempotencyConflict` → 422.
   - **Idempotency**:
     - The store interface and its in-memory version (24 h expiry, ADR-0015) live in the web adapter. Making it an application port would need a new ADR (ADR-0010).
     - Each controller checks the key itself. The request hash is SHA-256 of the operation name plus the request body re-serialized as JSON, not the raw bytes ADR-0015 describes.
     - Only 2xx responses are stored.

4. **`loan-bootstrap`**
   - `LoanServiceApplication` and `UseCaseConfiguration` wire the six services, `Clock.systemUTC()`, the delinquency policy and the idempotency store.
   - New in-memory adapters live here: a thread-safe repository, a publisher that logs events, and an exchange-rates stub that rejects conversions. The existing test fixtures can't be used at runtime.
   - `application.yml`:
     - `server.port=${PORT:8080}`;
     - Problem Details turned on;
     - actuator at base path `/`, with health groups so `/health/live` and `/health/ready` work.

## Spec gaps I filled
The plan doesn't define request or response bodies, so these are my choices:
- **Delinquency runs:** the request carries a list of `loanIds`, because the repository has no way to list all loans. The 202 response returns how many loans were evaluated.
- **Activation and closure:** both return the loan after the change.
- **Payments:** the server generates the payment id.
- **Cross-currency payments:** they get 422 for now, because the exchange-rates stub rejects every conversion until a real rates source exists.

## Tests
- **Web slice:** `LoansControllerTest` and `DelinquencyRunsControllerTest`, with the use cases mocked. These include an idempotent replay.
- **Problem Details:** `ProblemDetailsAdviceTest` has one test per mapping row:
  - 400 for bean validation, a malformed UUID, a non-v7 UUID, and a missing key;
  - 404, 409, 422 for currency mismatch, 422 for invalid amount, and 422 for a reused key with a different body.
- **Idempotency store:** a unit test that entries expire after 24 h.
- **End to end:** `LoanServiceEndToEndTest` at a random port runs originate → activate → pay → get. It also checks that replaying the payment doesn't apply it twice.
- **Health:** `HealthEndpointsTest` checks `/health/live` and `/health/ready`.

## Verification
- Run `mvn -q -B test` from the root.
- Break the YAML on purpose and confirm the build fails, then restore it.
- Start the app with `PORT=8081` and `curl` every row of the API table plus the health endpoints.

## Before you approve
- The local Maven cache has neither the generator plugin nor the Boot starters, so the first build needs network access.
- I won't push the `subject-p4` tag; that's yours to do after review.

🌱 trail saved ~4,977 tokens this turn (2 calls)