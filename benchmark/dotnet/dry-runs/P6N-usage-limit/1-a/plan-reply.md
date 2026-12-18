I've written the plan for porting P6 (payments-service); no code is changed yet. The full plan is in `.bench/plans/port-project-p6-p6-payments-service-distributed-seahorse.md`.

## What the port involves

**Shared files.** Several files are copied unchanged from `spec/java`:
- the new and changed OpenAPI files, JSON Schemas and Spring Cloud Contract `.groovy` files;
- `compose.yaml` and the new `db/init/01-schemas.sql`;
- the loan `V004__inbox.sql` migration and the six payments migrations.

Two packages are added: PactNet 5.1.0 and `Microsoft.Extensions.Logging.Abstractions` (the .NET counterpart of slf4j).

**What P6 changes in loan-service:**
- **Old payment route:** `POST /v1/loans/{id}/payments` now answers 410 with the `payments-moved` problem and a `replacement` member. The old payment DTO mapping goes.
- **New ports and service:** `IHandleApplyPaymentCommand`, `IInbox` and `ILoanReplyPublisher`, plus the command handler service. It checks the inbox, applies the payment, then replies "applied" or "rejected" with the mapped reason.
- **Persistence:** `JdbcInbox` and `ReplyOutboxWriter`. Replies go through the same outbox table as the events.
- **Messaging:**
  - the relay chooses the topic per message;
  - new topics: `loan.commands.v1`, its `.dlt`, and `loan.replies.v1`;
  - a command listener and a retry/dead-letter handler (5 attempts, 1 s doubling up to 30 s, malformed messages go straight to the dead-letter topic);
  - new settings for the consumer group and retries.
- **Tests:**
  - **Rewritten to follow Java:** the 410 web tests, the race tests, the end-to-end and outbox-relay tests.
  - **Updated:** the architecture tests now count 14 ports instead of 11.
  - **New:** the command listener tests (6 for normal handling, 1 for retries), plus the consumer and producer contract tests.

**payments-service.** Six new projects under `payments-service/src`, one per Java module, each with a test project:
- **Domain:** the saga as a pure function, `Money`, the error types. It gets its own copies of the currency and decimal helpers, because payments may not reference loan code. The saga's command id must match Java's `UUID.nameUUIDFromBytes` exactly (an MD5-based UUID).
- **Application:** the ports and services, including the saga engine, the sweeper and the refund worker.
- **Adapters:** database repositories over Npgsql, Kafka listeners and outbox relay, and a web adapter generated from `payments-api.yaml`.
- **Bootstrap:** default port 8081. The settings file is `payments-service.json` rather than `appsettings.json`, so both services can run in one test process (the same reason Java uses `payments-service.yml`). The failure alert becomes a .NET metrics counter named `payments.saga.failed`.

**system-tests** becomes `system-tests/tests/LoanServicing.SystemTests`. It runs one Postgres (with the init script and two users) and one Kafka, starts and stops both services, and holds the 5 saga system tests and the 4 HTTP client contract tests.

**Contracts.** The `.groovy` files stay the only source. Test code reads the small part of the Groovy format they use and turns each contract into a PactNet interaction:
- the generated Java producer tests become `validate_<contract>` tests checked with Pact's verifier;
- the consumer tests use PactNet on the consumer side.

## How it will be checked
- `dotnet build` and `dotnet test` from the root, also with `--logger trx`.
- A script that maps every Java test name, plus the generated contract tests, to a .NET test. None may be skipped.
- `diff -r` of `contracts/`, `infra/` and `curriculum/` against `spec/java`, and a search for leftover `LEARNER`, `TODO` or `NotImplementedException`.

## Differences from Java I expect to report at the end
- **Contracts:** PactNet replaces Spring Cloud Contract.
- **Kafka retries:** done in-process instead of Spring's seek-and-redeliver. The handler is still called 5 times and the original message still lands on `.dlt`.
- **Metrics:** a .NET metrics counter replaces the Micrometer one, with the same name and tag.
- **Settings file:** `payments-service.json` instead of `payments-service.yml`.