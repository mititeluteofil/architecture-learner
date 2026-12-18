I've written the plan for the P6 port; nothing has been built or run yet. The full plan is in `.bench/plans/port-project-p6-p6-payments-service-curried-wren.md`.

## Steps

1. **Copy the shared contracts and infra from `spec/java/`:**
   - the updated `loan-api.yaml`, where the payments endpoint now answers 410;
   - `payments-api.yaml`, the three command/reply schemas in `contracts/messages/` and the four payment event schemas in `contracts/events/payment/`;
   - the loan migration `V004__inbox.sql`, the two payments migrations, `db/init/01-payments-role.sql`, and the new mount in `compose.yaml`.

2. **Change loan-service where Java changed it in P6:**
   - **Inbox:** add an inbox table adapter and an `Append` on the outbox store.
   - **Topics:** add the commands and replies topics plus `loan.commands.v1.dlt`; the relay routes each message by its type.
   - **Command consumer:** it handles `ApplyPaymentToLoan` with inbox dedupe and sends its reply through the outbox. A domain error becomes a rejection reply in a second transaction; a concurrent-modification error is rethrown so it is retried.
   - **Retries:** failures retry after 1, 2, 4, 8 and 16 s, then go to `<topic>.dlt`. Malformed messages are never retried.
   - **Payments endpoint:** it always answers 410 with `alternate: /v1/payments`.
   - **Schema:** the loan tables move to schema `loan` through `Search Path`. The database migrator gets an optional schema and journals to `<schema>.schemaversions`. The adapter tests keep migrating into `public`, as the Java ones do.
   - **Tests:** three loan tests change because Java changed them (`LoansControllerTest`, `ProblemDetailsAdviceTest`, `LoanServiceEndToEndTest`). `LoanServiceFactory` also changes. New tests: the inbox test, the command listener test, the reply routing and error handling test, and the contract test for loan's replies.

3. **Add payments-service** under `payments-service/src` and `payments-service/tests`, with one project per layer like loan-service:
   - **Domain:** the saga, its states and the full state × input table, written with the same closed-record pattern as the loan domain.
   - **Application:** the six use cases.
   - **Persistence:** a version check on saga updates, and a relay that reads the outbox with SKIP LOCKED.
   - **Messaging:** the outbox relay, plus listeners for loan replies and loan events.
   - **Web:** generated from `payments-api.yaml` with NSwag; problem details follow the Java error table.
   - **Host:** three jobs (relay, sweeper, refund worker), the Kafka consumers, health endpoints and `DATABASE_URL`.
   - **Tests:** every Java test class is ported, including both architecture tests, which keep "Architecture" in their names.

4. **Add `system-tests/LoanServicing.SystemTests`:** both services run in one test process against one Postgres (with the payments role script) and one Kafka container.
   - The saga integration test has six scenarios, including stopping loan-service mid-saga. It checks the sweeper resends and the payment is applied exactly once.
   - The three contract consumer test classes are ported too.

5. **Verify:**
   - Run `dotnet build` and `dotnet test` from the root with Rancher Desktop running.
   - Run the filters for Architecture, Pact, Property, Vector and Idempoten.
   - Check that every Java test has a .NET counterpart.
   - Save a trail learning about these choices, and run `trail check` before committing.

## Where .NET will differ from Java
These go into the final summary:
- **Contract tests:** Spring Cloud Contract becomes PactNet 5.1.0, the tool the stack pack names. Pact works the other way round: the consumer defines the contract, not the producer. The contracts become committed JSON files in `contracts/pact/`, and `contracts/scc/` is not ported. All contract tests sit in a `Pact` namespace so the verify filter finds them.
  - The consumer tests write their pacts to their own output folder and check them against the committed files. The provider tests verify the committed files, so test projects running in parallel can't race on them.
- **Kafka retries:** Spring's error handler and dead-letter publisher become a hand-written consumer loop. The retry intervals, which errors skip retries, and the DLT topic names stay the same. The extra headers on dead-lettered messages only approximate Spring's.
- **Migrations:** the migration history table is `<schema>.schemaversions`, not `flyway_schema_history`.
- **`DATABASE_URL`:** only `sslmode` is kept from the query string; the Java version keeps the whole query.
- **Payments config:** it lives in `payments.json` rather than `appsettings.json`, and the entry class is `PaymentsServiceApplication`. Without this, the two hosts clash when the system tests reference both. It mirrors Java's `spring.config.name=payments`.

The only new package is PactNet 5.1.0, which is on nuget.org.

📝 Used Bench's P2–P5 learnings: the closed-record pattern, `TimeProvider`, NSwag partial controllers, the transaction handling, jsonb key order, the migration history table and migrating once per test run. They meant I didn't have to work these out again.