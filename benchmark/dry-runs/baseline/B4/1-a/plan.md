# P4 `loan-service-boot`: implementation plan

**The baseline doesn't compile.** The package `loan.application.port.out` (`LoanRepository`, `LoanEventPublisher`, `ExchangeRates`) is imported by six services and three test files, but it isn't in the tree or git history. ADR-0010 and the call sites fix the signatures, so step 1 restores it. I found this by reading the code; I haven't run a build or changed any project files.

## Steps

### 1. Restore the driven ports
In `loan-application/.../port/out/`:
- `LoanRepository`: `Optional<Loan> findById(LoanId)`, `void save(Loan)`
- `LoanEventPublisher`: `void publish(List<LoanEvent>)`
- `ExchangeRates`: `Optional<BigDecimal> rate(Currency from, Currency to)`

The existing tests must pass unmodified before I continue.

### 2. Add the `IdempotencyStore` port (same package)
- **Method:** `StoredResponse executeOnce(String key, String requestHash, Supplier<StoredResponse> action)`, where `StoredResponse` holds hash, status and body.
- **Contract:** it returns the unexpired stored response, or runs the action and stores the result atomically. If the action throws, nothing is stored.
- **Location:** it sits in the application layer because P5 implements it in another adapter, and adapters can't depend on each other.

### 3. Write `contracts/openapi/loan-api.yaml` (3.0.3)
- The seven operations and success codes follow the spec table, under the tags `loans`, `payments` and `delinquency-runs`.
- `Idempotency-Key` is accepted on every POST and required on origination and payments.
- Errors are `application/problem+json` with a `code` field.
- The amount is a string. Its pattern allows a sign and extra decimals, so `-5.00` or `10.001` reaches the domain and returns 422, not 400.

| Schema | Fields |
|---|---|
| `OriginateLoanRequest` | `borrowerId`, `principal`, `annualRatePercent` (0–100), `termMonths` (1–360), `firstDueDate` |
| `ApplyPaymentRequest` | `amount`, `receivedOn` |
| `DelinquencyRunRequest` | `loanId` |
| `Loan` | `loanId`, `borrowerId`, `principal`, `outstanding`, `annualRatePercent`, `termMonths`, `status`, `daysPastDue` |
| `RepaymentSchedule` | `loanId`, `installments[]` |
| `PaymentApplication` | `paymentId`, `applied`, `excess`, `lines[]` |

### 4. Set up Maven
- **Root `pom.xml`:** add both modules, their managed dependencies, `openapi-generator-maven-plugin` 7.8.0 and `spring-boot-maven-plugin`.
- **`loan-adapter-web/pom.xml`:** web and validation starters. The generator uses the ADR-0013 options plus `skipDefaultInterface`, `openApiNullable=false`, no documentation annotations and the `Dto` suffix. Spec validation stays on, so invalid YAML fails the build.
- **`loan-bootstrap/pom.xml`:** actuator starter and an explicit `repackage` goal, because the Boot parent isn't inherited.

### 5. Build `loan-adapter-web` (`loan.adapter.web`)
- **Controllers:** `LoanController`, `PaymentController` and `DelinquencyRunController` implement the generated interfaces.
- **`LoanDtoMapper`:** maps DTOs to commands and back, with an exhaustive `switch` over `LoanState`.
- **`IdempotentRequests`:** hashes the request, calls `executeOnce`, and throws `IdempotencyConflict` if the hash differs. Replays of an origination also carry `Location`.
- **`ProblemDetailsAdvice`:** an exhaustive `switch` over `DomainException` with no `default`. It also handles:
  - `ConstraintViolationException` as 400; the generated `@Validated` interfaces raise it, and it would otherwise be a 500.
  - `IllegalArgumentException` as 400, logged at WARN; the domain uses it for bad ids, currencies and dates.
  - Anything else as a plain 500 Problem Detail.
- **`WebJsonConfiguration`:** makes Jackson reject numbers in string fields. By default it would accept `{"amount": 1250.00}`, which the spec forbids.

### 6. Build `loan-bootstrap` (`loan.bootstrap`)
- **Wiring:** `LoanServiceApplication` and `UseCaseConfiguration`, with a UTC clock, the standard delinquency policy and no exchange rates. A payment in another currency therefore returns 422.
- **In-memory adapters (`memory/`):**
  - `InMemoryLoanRepository`
  - `LoggingLoanEventPublisher`
  - `InMemoryIdempotencyStore`, with 24-hour expiry
  - `InMemoryTransaction`, one lock around each use case; `Loan` is mutable and shared, so two concurrent payments could otherwise lose one
- **`application.yml`:** `server.port: ${PORT:8080}`, `spring.mvc.problemdetails.enabled: true`, actuator base path `/`, and health groups `live` and `ready`.

## Error mapping

| Cause | HTTP | `type` | `code` |
|---|---|---|---|
| validation, bad UUID, malformed JSON, missing key | 400 | `/problems/validation` | `validation` |
| `LoanNotFound` | 404 | `/problems/loan-not-found` | `loan-not-found` |
| `IllegalTransition` | 409 | `/problems/illegal-transition` | `illegal-transition` |
| `CurrencyMismatch` / `InvalidAmount` | 422 | `/problems/unprocessable-amount` | `currency-mismatch` / `invalid-amount` |
| key reused with a different request | 422 | `/problems/idempotency-conflict` | `idempotency-conflict` |

## Choices to check
The spec is silent or inconsistent on these points:
1. **A delinquency run takes one `loanId`.** The use case evaluates one loan, and the repository can't list loans; adding that needs an ADR. The 202 body is the evaluated loan.
2. **`type` and `code` differ for the amount errors.** ADR-0014 says `type` is `/problems/<code>`, but the plan groups two errors under one `type`. I follow the plan for `type` and keep the ADR-0007 code in `code`.
3. **The idempotency hash covers method, path and body**, where ADR-0015 says body only. Activation and closure have no body, so one key reused on two loans would replay the wrong loan's response.
4. **Only successful responses are stored**, so a failed request can be retried with the same key.
5. **New in-memory adapters replace the P3 fakes.** Those live in a test-jar, aren't thread-safe, and record events without limit.

## Tests
**`loan-adapter-web`**
- **Controllers:** one `@WebMvcTest` per controller, with the use cases mocked.
- **`ProblemDetailsAdviceTest`:** at least one test per mapping row. The 400 cases include a missing key, a v4 UUID, a numeric amount and an unknown currency.
- **`IdempotentRequestsTest`:** replay, conflict on body, conflict on path, failure not stored, no key.

**`loan-bootstrap`**
- **`LoanServiceEndToEndTest`** (`RANDOM_PORT`): originate → activate → pay → get, plus replays and both health paths.
- **`InMemoryIdempotencyStoreTest`:** expiry, and concurrent calls with one key running once.
- **`BootstrapArchitectureTest`:** ADR-0012 rules 2–5 with the adapters on the classpath; the existing test can't see them.

## Verification
1. Run `mvn -q -B test` after steps 1, 5 and 6, then `mvn -B verify`.
2. Break the YAML temporarily, confirm the build fails, then restore it.
3. Run the jar with `PORT=8081` and `curl` all seven endpoints, each error row and both health paths.
4. Check `git status`: no generated code outside `target/`, and no existing test changed.

## Risks and limits
- **Network:** the first build must download the generator plugin and several Boot 3.3.13 starters. The three artifacts I checked are on Maven Central.
- **Left for P5:** `ConcurrentModification` → 409 and `DATABASE_URL`.
- **Missing file:** ADR-0016 refers to `infra/CONTRACT.md`, which isn't in the repo. I follow the ADR text instead.
- **Release tag:** I won't commit, or create and push `subject-p4`, unless you ask.

The plan is also saved at `C:\Users\emarcu\.claude\plans\implement-project-p4-p4-loan-service-boo-zippy-journal.md`.