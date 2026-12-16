# PLAN — P4 `loan-service-boot` (days 11–13)

**Goal:** Expose the P3 use cases over HTTP. The API is defined first in OpenAPI; the server interfaces are generated from it. Errors are returned as RFC 9457 Problem Details.

## Scope

- **In:**
  - `contracts/openapi/loan-api.yaml`;
  - `loan-adapter-web`;
  - `loan-bootstrap` (Spring Boot app);
  - idempotency keys (stored in memory until P5);
  - health endpoints.
- **Out:** database (still the in-memory adapters, wired as beans), messaging.

## Modules

| Module | Holds |
|---|---|
| `loan-adapter-web` | generated API interfaces (openapi-generator `spring`, `interfaceOnly=true`), controllers implementing them, DTO ↔ domain mappers, `ProblemDetailsAdvice` |
| `loan-bootstrap` | `LoanServiceApplication`, `@Configuration` wiring of use-case services, `application.yml` |

## API (v1)

| Method | Path | Use case | Success |
|---|---|---|---|
| POST | `/v1/loans` | OriginateLoan | 201 + `Location` |
| GET | `/v1/loans/{loanId}` | GetLoan | 200 |
| GET | `/v1/loans/{loanId}/schedule` | GetLoan | 200 |
| POST | `/v1/loans/{loanId}/activation` | ActivateLoan | 200 |
| POST | `/v1/loans/{loanId}/payments` | ApplyPayment | 200 (P6 moves payments to payments-service) |
| POST | `/v1/loans/{loanId}/closure` | CloseLoan | 200 |
| POST | `/v1/delinquency-runs` | EvaluateDelinquency | 202 |

- **Idempotency (ADR-0015):** every POST takes an `Idempotency-Key` header, required on the money-moving endpoints (origination and payments).
- **Money on the wire:** `{ "amount": "1250.00", "currency": "EUR" }`. The amount is a string, never a JSON number.

## Error mapping (ADR-0014)

| Domain error | HTTP | `type` |
|---|---|---|
| validation (bean validation, bad UUID) | 400 | `/problems/validation` |
| loan not found | 404 | `/problems/loan-not-found` |
| `IllegalTransition` | 409 | `/problems/illegal-transition` |
| `CurrencyMismatch`, `InvalidAmount` | 422 | `/problems/unprocessable-amount` |
| idempotency key reused with a different body | 422 | `/problems/idempotency-conflict` |

## Runtime contract (ADR-0016)

- **Port:** the `PORT` env var.
- **Health:** Actuator exposes the liveness and readiness groups at `/health/live` and `/health/ready`, using `management.endpoints.web.base-path=/` and path mapping.
- **Dependencies:** no Spring Data or Kafka starters yet.

## Tests

- **Web slice:** `@WebMvcTest` per controller, with the use cases mocked.
- **Spec check:** the generated API matches the spec on every build, because the build fails if the YAML is invalid.
- **End to end:** one `@SpringBootTest(webEnvironment=RANDOM_PORT)` run of originate → activate → pay → get.
- **Problem Details:** a test per mapping row.

## Done when

- **API:** `curl` against the running app follows the table above.
- **Release:** the `subject-p4` tag is pushed.

## ADRs

- 0013 Contract-first OpenAPI with generated interfaces
- 0014 RFC 9457 Problem Details and the error mapping table
- 0015 Idempotency keys on POST
- 0016 Health and configuration follow `infra/CONTRACT.md`
