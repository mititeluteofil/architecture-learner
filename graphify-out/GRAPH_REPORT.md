# Graph Report - architecture-learner  (2026-12-16)

## Corpus Check
- 218 files · ~72,901 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 8 file(s) not represented in the graph (top: (none) 7, .toml 1)

## Summary
- 1357 nodes · 2183 edges · 75 communities (59 shown, 16 thin omitted)
- Extraction: 93% EXTRACTED · 7% INFERRED · 0% AMBIGUOUS · INFERRED: 161 edges (avg confidence: 0.86)
- Token cost: 0 input · 0 output

## Community Hubs (Navigation)
- Bench CLI Core
- Bench Tests & Helpers
- P1 Java Unit Tests
- Cloud-Sync Worker Config
- Java Stack Pack
- Benchmark Plan & Tasks
- .NET Stack Pack
- Node Stack Pack
- Python Stack Pack
- Ruby Stack Pack
- P1 ADRs & Money Rules
- Cloud-Sync Auth & HTTP
- Active Masterplan YAML
- Benchmark Arms & Protocol
- Masterplan Template YAML
- Dashboard & Sync Plan
- P1 Loan & Property Tests
- Money Value Object
- CI Workflow
- Loan Aggregate (Java 8)
- Pricing Config
- Payments Context & Saga
- Outbox, Inbox & Locking
- Stack Idioms & Env Contract
- LoanId Value Object
- XP & Achievements
- Images, Telemetry & AWS ADRs
- Architect & Infra Agents
- Benchmark Models Config
- Cloud-Sync tsconfig
- Task B2 Spec
- Task B3 Spec
- Task B4 Spec
- Task B5 Spec
- Task B6 Spec
- Task B7 Spec
- Task B8 Spec
- Task B9 Spec
- Task Template Spec
- P3/P4 Hexagonal Service Plans
- K8s Plan & Side Quests
- P9 AWS Cloud Plan
- Cloud-Sync Payload Builder
- Scaffolder & Buddy Agents
- P7 Docker Platform
- Vectors & P1 Plan
- Scaffolding Swarm
- Buddy Overview & Polyglot Plan
- P1/P2 Loan Core Plans
- Bench Package
- P8 K8s & Health Probes
- Masterplan-Lint Package
- Learning Buddy Memory
- Event Envelope, HPA, Virtual Threads
- Helm Charts & Migrations
- Verify-Resolve Package
- Cloud Sync & Debrief
- Architecture Spine YAML
- Masterplan Day Template
- Compose & Helm ADRs
- Verify Verbs
- Cloud-Sync Env Types
- Graphify Arm Config
- Trailcode Arm Config
- Cloud-Sync Raw Types
- Graphify Refresh Script
- Graphify Setup Script
- Trailcode Refresh Script
- Trailcode Setup Script
- Root MCP Config
- Template Side Quests
- Parent POM
- P1 Module POM

## God Nodes (most connected - your core abstractions)
1. `Project plans P1-P9 README (benchmark subject)` - 21 edges
2. `Money` - 20 edges
3. `main()` - 19 edges
4. `parseYaml()` - 18 edges
5. `runOne()` - 17 edges
6. `MoneyTest` - 16 edges
7. `writeJson()` - 15 edges
8. `Loan` - 14 edges
9. `LoanStatus` - 14 edges
10. `renderHtml()` - 14 edges

## Surprising Connections (you probably didn't know these)
- `Cardinal rule: do not solve the learner's problems` --semantically_similar_to--> `Buddy contract: never produce code, never fill LEARNER markers`  [INFERRED] [semantically similar]
  CLAUDE.md → .claude/agents/learning-buddy.md
- `Series arcs: Java evolution, architecture, delivery, capstone` --semantically_similar_to--> `Architecture spine (fixed slots P1..P9 + capstone)`  [INFERRED] [semantically similar]
  .claude/buddy/overview.md → POLYGLOT-PLAN.md
- `verify: verbs resolved via stack pack verify.yaml` --semantically_similar_to--> `Abstract verify verbs in day files`  [INFERRED] [semantically similar]
  .claude/skills/verify-day/SKILL.md → POLYGLOT-PLAN.md
- `Project calendar P1-P9 + Capstone` --semantically_similar_to--> `Projects table P1-P9 and Capstone`  [INFERRED] [semantically similar]
  README.md → curriculum/00-overview.md
- `Terraform layout and LocalStack coverage (ADR-0034)` --semantically_similar_to--> `Terraform modules (vpc, eks, rds, msk, ecr, iam)`  [INFERRED] [semantically similar]
  curriculum/plans/p9-loan-platform-cloud/PLAN.md → infra/terraform/README.md

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **Scaffolding swarm (architect, code, infra, test scaffolders)** — _claude_agents_architect, _claude_agents_code_scaffolder, _claude_agents_infra_scaffolder, _claude_agents_test_scaffolder [EXTRACTED 1.00]
- **Debrief flow (buddy reflection, update-buddy, award-xp, dashboard republish)** — _claude_commands_debrief, _claude_agents_learning_buddy, _claude_skills_update_buddy_skill, _claude_skills_award_xp_skill, _claude_commands_debrief_dashboard_republish [EXTRACTED 1.00]
- **Verification to XP flow (verify, verify-day, award-xp)** — _claude_commands_verify, _claude_skills_verify_day_skill, _claude_skills_award_xp_skill, _claude_skills_verify_day_skill_verify_verbs [EXTRACTED 1.00]
- **Benchmark build tasks B2-B9 (implement P2-P9 from spec)** — benchmark_tasks_b2_task_implement_p2, benchmark_tasks_b3_task_implement_p3, benchmark_tasks_b4_task_implement_p4, benchmark_tasks_b5_task_implement_p5, benchmark_tasks_b6_task_implement_p6, benchmark_tasks_b7_task_implement_p7, benchmark_tasks_b8_task_implement_p8, benchmark_tasks_b9_task_implement_p9 [EXTRACTED 0.95]
- **Fixed conditions held identical across benchmark arms** — benchmark_shared_claude_benchmark_project_instructions, benchmark_plan_model_protocol_per_phase, benchmark_protocol_hand_made_run_protocol, benchmark_plan_fairness_and_noise [INFERRED 0.85]
- **P1 domain decisions: Money, LoanId, Loan aggregate ADRs** — curriculum_adr_0001_money_currency_mismatch_adr_0001, curriculum_adr_0002_loan_id_constraint_adr_0002, curriculum_adr_0003_loan_construction_and_transitions_adr_0003, curriculum_adr_0004_money_rounding_rules_adr_0004 [INFERRED 0.85]
- **Hexagonal layering: module layout, ports catalogue and ArchUnit rules** — curriculum_plans_adr_0008_subject_codebase_layout_one_reactor_module_per_layer, curriculum_plans_adr_0010_ports_catalogue_driving_and_driven_ports, curriculum_plans_adr_0012_architecture_and_property_tests_archunit_rules [INFERRED 0.85]
- **Domain error flow: CurrencyMismatch exception to DomainException to Problem Details** — curriculum_plans_adr_0001_money_currency_mismatch_throw_on_mismatch, curriculum_plans_adr_0007_domain_exception_hierarchy_domainexception, curriculum_plans_adr_0014_problem_details_error_mapping_error_mapping_table [EXTRACTED 1.00]
- **Loan aggregate model: transitions, sealed state, owned schedule, recorded events** — curriculum_plans_adr_0003_loan_construction_and_transitions_loan_aggregate, curriculum_plans_adr_0006_loan_state_sealed_hierarchy_loanstate, curriculum_plans_adr_0009_loan_aggregate_owns_schedule_annuity_schedule, curriculum_plans_adr_0011_domain_events_in_aggregate_pull_events [INFERRED 0.85]
- **Reliable messaging: outbox, relay, inbox, DLT** — curriculum_plans_adr_0020_transactional_outbox_polling_relay_transactionaloutbox, curriculum_plans_adr_0020_transactional_outbox_polling_relay_outboxrelay, curriculum_plans_adr_0024_kafka_consumers_inbox_inboxdedupe, curriculum_plans_adr_0024_kafka_consumers_inbox_deadlettertopic [EXTRACTED 1.00]
- **Payment allocation saga flow** — curriculum_plans_adr_0023_orchestrated_allocation_saga_paymentallocationsaga, curriculum_plans_adr_0023_orchestrated_allocation_saga_sagastate, curriculum_plans_adr_0023_orchestrated_allocation_saga_compensation, curriculum_plans_adr_0023_orchestrated_allocation_saga_sagasweeper, curriculum_plans_adr_0026_allocation_waterfall_allocationwaterfall, curriculum_plans_adr_0026_allocation_waterfall_overpaymentrefund [EXTRACTED 0.95]
- **Day 29 AWS delivery: Fargate, Terraform, OIDC, teardown** — curriculum_plans_adr_0033_aws_target_ecsfargatetarget, curriculum_plans_adr_0034_terraform_layout_localstack_terraformlayout, curriculum_plans_adr_0035_ci_cd_oidc_githuboidc, curriculum_plans_adr_0036_day_29_budget_teardown_budgetteardown [INFERRED 0.85]
- **Deployment progression: Compose, Kubernetes, AWS** — curriculum_plans_p7_loan_platform_docker_plan, curriculum_plans_p8_loan_platform_k8s_plan, curriculum_plans_p9_loan_platform_cloud_plan [INFERRED 0.85]
- **Per-stack idioms packs implementing the same contract** — stacks_java_idioms, stacks_dotnet_idioms, stacks_node_idioms, stacks_python_idioms, stacks_ruby_idioms [INFERRED 0.85]
- **Progress files written solely by award-xp** — progress_dashboard_spec_profile_json, progress_dashboard_spec_achievements_json, progress_dashboard_spec_session_json, progress_dashboard_spec_feed_json, progress_dashboard_spec_award_xp_skill [EXTRACTED 1.00]

## Communities (75 total, 16 thin omitted)

### Community 0 - "Bench CLI Core"
Cohesion: 0.06
Nodes (86): check(), main(), parse(), BENCH, loadArm(), loadModels(), loadPricing(), loadTask() (+78 more)

### Community 1 - "Bench Tests & Helpers"
Cohesion: 0.05
Nodes (51): BENCH_JS, env, tmp, transcript, script, main, root, STACKS (+43 more)

### Community 2 - "P1 Java Unit Tests"
Cohesion: 0.12
Nodes (7): LoanTest, Activate, ApplyPayment, Close, Construction, MarkDelinquent, MoneyTest

### Community 3 - "Cloud-Sync Worker Config"
Cohesion: 0.07
Nodes (37): @cloudflare/vitest-pool-workers, @cloudflare/workers-types, typescript, vitest, wrangler, devDependencies, @cloudflare/vitest-pool-workers@0.23.0, @cloudflare/workers-types@5.20261025.1 (+29 more)

### Community 4 - "Java Stack Pack"
Cohesion: 0.04
Nodes (45): aggregate_marker, spotlight, version, ci, manifest, setup, test_cmd, test_glob (+37 more)

### Community 5 - "Benchmark Plan & Tasks"
Cohesion: 0.06
Nodes (40): Build tasks B2-B6 and stretch B7-B9, Subject tags (subject-pN), Epochs (subject-p2 .. subject-p9 tags), Subject project (benchmark/subject, Loan Servicing, Java 21), B2 task: implement P2 loan-core-modern, B3 task: implement P3 loan-domain-hex, B4 task: implement P4 loan-service-boot, B5 task: implement P5 loan-persistence-events (+32 more)

### Community 6 - ".NET Stack Pack"
Cohesion: 0.04
Nodes (44): aggregate_marker, spotlight, version, ci, manifest, setup, test_cmd, test_glob (+36 more)

### Community 7 - "Node Stack Pack"
Cohesion: 0.04
Nodes (44): aggregate_marker, spotlight, version, ci, manifest, setup, test_cmd, test_glob (+36 more)

### Community 8 - "Python Stack Pack"
Cohesion: 0.04
Nodes (44): aggregate_marker, spotlight, version, ci, manifest, setup, test_cmd, test_glob (+36 more)

### Community 9 - "Ruby Stack Pack"
Cohesion: 0.04
Nodes (44): aggregate_marker, spotlight, version, ci, manifest, setup, test_cmd, test_glob (+36 more)

### Community 10 - "P1 ADRs & Money Rules"
Cohesion: 0.07
Nodes (33): Template Contracts README (OpenAPI, event schemas, Pact), Pact cross-stack consumer/provider checks, ADR 0001 Money-Currency Mismatch, Money value object, ADR 0002 Loan ID Constraint, ADR 0003 Loan Construction Invariants and Status Transitions, Loan aggregate root and status transition table, ADR 0004 Money Rounding Rules (+25 more)

### Community 11 - "Cloud-Sync Auth & HTTP"
Cohesion: 0.10
Nodes (36): base64UrlDecodeBytes(), base64UrlDecodeString(), GUID, MicrosoftClaims, verifyMicrosoftJwt(), json(), Env, fetch() (+28 more)

### Community 12 - "Active Masterplan YAML"
Cohesion: 0.05
Nodes (39): brief, slug, core_aggregate, id, brief, dir, slug, brief (+31 more)

### Community 13 - "Benchmark Arms & Protocol"
Cohesion: 0.08
Nodes (38): Graphify arm CLAUDE.append (code map note), Trail Code arm CLAUDE.append, Arm (baseline, graphify, trailcode, human), bench.mjs CLI (tools/bench), Benchmark guide (how to run the benchmark), Blind review workflow, Branching and CI for benchmark, Hand-run (prepare / ingest, human arm) (+30 more)

### Community 14 - "Masterplan Template YAML"
Cohesion: 0.05
Nodes (38): brief, slug, core_aggregate, id, brief, slug, brief, slug (+30 more)

### Community 15 - "Dashboard & Sync Plan"
Cohesion: 0.12
Nodes (24): Dashboard & Cloud Sync Work Plan, Human-only gates H1-H3, progress/rules.json single source for XP rules, /sync command (push, pull, hydrate), Wave 1 tasks T1-T4, Wave 2 tasks T5-T7, Gamification & Dashboard Data Contract, achievements.json schema (tiers, scopes, unlock keys) (+16 more)

### Community 18 - "CI Workflow"
Cohesion: 0.10
Nodes (22): runs-on, steps, jobs, bench-tools, subject, name, on, pull_request (+14 more)

### Community 19 - "Loan Aggregate (Java 8)"
Cohesion: 0.23
Nodes (8): IllegalStateException, Loan, LoanStatus, ACTIVE, CLOSED, DELINQUENT, DRAFT, PAID_IN_FULL

### Community 20 - "Pricing Config"
Cohesion: 0.11
Nodes (18): as_of, cache_read, cache_write, input, output, cache_read, cache_write, input (+10 more)

### Community 21 - "Payments Context & Saga"
Cohesion: 0.16
Nodes (18): ADR 0022: Payments is a separate bounded context, loan_view local table fed from loan.events.v1, Payments bounded context (payments-service, own schema), ADR 0023: Orchestrated saga for payment allocation, Compensation: refund on rejection or overpayment, PaymentAllocationSaga (orchestrated, persisted in payment_sagas), Sealed SagaState (Received, AwaitingLoan, Applied, RefundPending, Completed, Refunded, Failed), Saga sweeper (resend after 5 min, max 3, then Failed + alert) (+10 more)

### Community 22 - "Outbox, Inbox & Locking"
Cohesion: 0.22
Nodes (14): ADR 0019: Optimistic locking with a version column, ConcurrentModification (maps to HTTP 409), ADR 0020: Transactional outbox with in-process polling relay, At-least-once delivery, ordered per aggregate, OutboxRelay (500 ms polling, FOR UPDATE SKIP LOCKED), ADR 0024: Kafka consumers inbox, retries, DLT, DefaultErrorHandler backoff and <topic>.dlt dead-letter topic, Inbox table deduplication (same transaction as work) (+6 more)

### Community 23 - "Stack Idioms & Env Contract"
Cohesion: 0.15
Nodes (16): Env var contract (PORT, DATABASE_URL, KAFKA_BOOTSTRAP_SERVERS, OTEL endpoint), P1 scaffolding manifest, .NET idioms, .NET baseline (C# 7.3) vs modern (C# 12) steps, .NET Money: decimal + MidpointRounding, Java idioms, Java baseline (Java 8) vs modern (Java 21) steps, Java LEARNER stub idiom (UnsupportedOperationException) (+8 more)

### Community 25 - "XP & Achievements"
Cohesion: 0.18
Nodes (11): /start command, /xp command, award-xp skill, Achievement unlock keys by scope (common, polyglot, per-stack, stack), Multiplied titles algorithm, progress/rules.json (xp_events source of truth), Stack ladder and global ladder, Derived streak and shield fold (+3 more)

### Community 26 - "Images, Telemetry & AWS ADRs"
Cohesion: 0.18
Nodes (14): ADR 0027: Jib images, Jib image build (temurin 21 JRE by digest, user 1000, OTel agent via extraDirectories), ADR 0029: OTel Java agent and grafana/otel-lgtm, OpenTelemetry Java agent auto-instrumentation, grafana/otel-lgtm local backend, ADR 0033: AWS target ECS Fargate, ECS Fargate + ALB + RDS PG16 + MSK Serverless + ADOT sidecar, ADR 0034: Terraform layout and LocalStack coverage (+6 more)

### Community 27 - "Architect & Infra Agents"
Cohesion: 0.22
Nodes (11): architect agent, infra-scaffolder agent, Parameterised Helm chart with per-stack values overlays, /masterplan command, CLAUDE.md (repository instructions), infra/CONTRACT.md stack-neutral contract, Java pack rules (Maven, Java 21, Spring Boot 3.3, Jib), Masterplan manifest and architecture spine (+3 more)

### Community 28 - "Benchmark Models Config"
Cohesion: 0.15
Nodes (12): impl, effort, max_turns, model, permission_mode, index, effort, model (+4 more)

### Community 29 - "Cloud-Sync tsconfig"
Cohesion: 0.15
Nodes (12): compilerOptions, isolatedModules, lib, module, moduleResolution, noEmit, resolveJsonModule, skipLibCheck (+4 more)

### Community 30 - "Task B2 Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, include, max_turns_impl, max_turns_plan (+3 more)

### Community 31 - "Task B3 Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, include, max_turns_impl, max_turns_plan (+3 more)

### Community 32 - "Task B4 Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, include, max_turns_impl, max_turns_plan (+3 more)

### Community 33 - "Task B5 Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, include, max_turns_impl, max_turns_plan (+3 more)

### Community 34 - "Task B6 Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, include, max_turns_impl, max_turns_plan (+3 more)

### Community 35 - "Task B7 Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, include, max_turns_impl, max_turns_plan (+3 more)

### Community 36 - "Task B8 Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, include, max_turns_impl, max_turns_plan (+3 more)

### Community 37 - "Task B9 Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, include, max_turns_impl, max_turns_plan (+3 more)

### Community 38 - "Task Template Spec"
Cohesion: 0.17
Nodes (11): category, epoch, grade, acceptance, regression, max_turns_impl, max_turns_plan, phases (+3 more)

### Community 39 - "P3/P4 Hexagonal Service Plans"
Cohesion: 0.26
Nodes (12): PLAN P3 loan-domain-hex, ArchUnit rules and jqwik properties (1000 tries), Loan mutable aggregate root with events and version, Sealed LoanEvent hierarchy recorded in aggregate, PaymentApplication (applied, excess, lines), Driving and driven ports (port.in / port.out), RepaymentSchedule (annuity) and Installment, PLAN P4 loan-service-boot (+4 more)

### Community 40 - "K8s Plan & Side Quests"
Cohesion: 0.20
Nodes (12): Outbox relay with FOR UPDATE SKIP LOCKED (ADR-0020), no leader election, Virtual threads with connection pool as stated limit (ADR-0032), Side Quest Catalog, Kotlin track (SQK-01..SQK-04), Nice-to-have track (SQN-01..SQN-04), Quarkus track (SQ-01..SQ-04), SQ-03 SmallRye Reactive Messaging, SQ-04 Native Image Showdown (+4 more)

### Community 41 - "P9 AWS Cloud Plan"
Cohesion: 0.23
Nodes (11): P9 loan-platform-cloud PLAN, AWS target: ECS Fargate, RDS, MSK Serverless, ALB (ADR-0033), Day 29 deploy: budget alarm, same-day destroy (ADR-0036), GitHub Actions CI/CD with OIDC and approval-gated deploy (ADR-0035), Terraform layout and LocalStack coverage (ADR-0034), LocalStack README, LocalStack AWS emulator, Terraform README (+3 more)

### Community 42 - "Cloud-Sync Payload Builder"
Cohesion: 0.21
Nodes (11): achPath, args, checkV2(), fail(), flags, payload, PRIVATE_SESSION_FIELDS, root (+3 more)

### Community 43 - "Scaffolder & Buddy Agents"
Cohesion: 0.20
Nodes (9): Stub-throw idiom and LEARNER markers in stubs, Compare mode (Wave 5 placeholder), Buddy contract: never produce code, never fill LEARNER markers, Failing-test idiom skeletons (no assertions), Assisted mode XP multiplier and level cap, AGENTS.md (repository instructions), LEARNER: marker, Assisted mode: skip implementation, learn by comparison (+1 more)

### Community 44 - "P7 Docker Platform"
Cohesion: 0.22
Nodes (10): P7 loan-platform-docker PLAN, Docker Compose topology with infra/apps profiles (ADR-0028), Jib OCI images (ADR-0027), kafka-init topic sidecar, OpenTelemetry agent + grafana/otel-lgtm stack (ADR-0029), Smoke test (originate-activate-pay), Docker / compose README, LGTM observability stack (+2 more)

### Community 45 - "Vectors & P1 Plan"
Cohesion: 0.25
Nodes (9): Vectors README (language-neutral test data), masterplan-lint (tools/masterplan-lint/lint.mjs), money-rounding vector set, P1 loan-core-java8 PLAN, P1 ADR-0001..0004 questions, Loan (aggregate root), LoanId (value object), LoanStatus (enum) (+1 more)

### Community 46 - "Scaffolding Swarm"
Cohesion: 0.27
Nodes (9): ADR questions (phrased as questions, never answers), PLAN.md sketch, code-scaffolder agent, test-scaffolder agent, /kickoff command, Scaffolding swarm pipeline (architect, code, infra, test with confirmation pauses), /scaffold command, /compare command (measured facts, empty reflections) (+1 more)

### Community 47 - "Buddy Overview & Polyglot Plan"
Cohesion: 0.27
Nodes (10): Buddy series overview (canon), Series arcs: Java evolution, architecture, delivery, capstone, What stuck looks like (2+ rounds, untouched markers, repeated verify failure), Polyglot Plan (masterplans x stacks x ladders), Architecture spine (fixed slots P1..P9 + capstone), Delivery waves 0-6, domain-designer agent (planned), Layer 1: masterplan abstraction (+2 more)

### Community 48 - "P1/P2 Loan Core Plans"
Cohesion: 0.40
Nodes (10): PLAN P1 loan-core-java8, Loan aggregate root (Java 8, immutable copies), LoanId value object wrapping UUID, LoanStatus enum (DRAFT..CLOSED), Money value object (BigDecimal + Currency), PLAN P2 loan-core-modern, Sealed DomainException hierarchy (CurrencyMismatch, IllegalTransition, InvalidAmount), Loan class (Java 21, loan-domain) (+2 more)

### Community 49 - "Bench Package"
Cohesion: 0.20
Nodes (9): bin, bench, description, name, private, scripts, test, type (+1 more)

### Community 50 - "P8 K8s & Health Probes"
Cohesion: 0.22
Nodes (9): P8 loan-platform-k8s PLAN, HPA on CPU for loan-service only (ADR-0031), k6 load test and pod-kill test, kind local cluster, Probes and Java resource settings (no CPU limit), Health endpoints /health/live and /health/ready, Node idioms, Node baseline (ES2017) vs modern (TS 5 strict) steps (+1 more)

### Community 51 - "Masterplan-Lint Package"
Cohesion: 0.22
Nodes (8): description, name, private, scripts, lint, test, type, version

### Community 52 - "Learning Buddy Memory"
Cohesion: 0.39
Nodes (6): learning-buddy agent, Buddy learner-profile memory, Buddy session-log memory (rolling 7), /buddy command, /debrief command, update-buddy skill

### Community 53 - "Event Envelope, HPA, Virtual Threads"
Cohesion: 0.32
Nodes (8): ADR 0021: Event envelope, topics and keys, CloudEvents-attribute JSON event envelope, Kafka topics <context>.<kind>.v1 keyed by loanId (6 partitions), ADR 0031: HPA on CPU for loan-service, HPA v2 on CPU for loan-service (2-6 replicas); payments fixed at 2, ADR 0032: Virtual threads, HikariCP maximumPoolSize via DB_POOL_SIZE (pods x pool <= 80 of 100), Virtual threads enabled (spring.threads.virtual.enabled)

### Community 54 - "Helm Charts & Migrations"
Cohesion: 0.29
Nodes (7): One-shot Flyway migration containers, Generic service chart + own platform chart, no third-party charts (ADR-0030), Infrastructure Contract, Pact and OpenAPI service contracts, Single migration source infra/docker/db/migrations, Kubernetes README, Helm values overlays (per-stack and per-environment)

### Community 55 - "Verify-Resolve Package"
Cohesion: 0.25
Nodes (7): description, name, private, scripts, test, type, version

### Community 56 - "Cloud Sync & Debrief"
Cohesion: 0.33
Nodes (7): Dashboard republish step (six artboards, getData swap), /sync command, hydrate event (restore sessions, awards nothing), Cloudflare branch recap (what's left), Cloud Sync worker (Cloudflare D1 + Entra auth), Progress dashboard artifact (v11), Stale profile.json refresh via hydrate

### Community 57 - "Architecture Spine YAML"
Cohesion: 0.29
Nodes (6): slots, concept, days, id, language_step, teaches

### Community 58 - "Masterplan Day Template"
Cohesion: 0.50
Nodes (4): Template Day 01 brief, Day verification checklist (verify: build/discipline/vectors), Template domain.md (glossary, bounded contexts, invariants as questions), Template Vectors README (language-neutral test data)

### Community 59 - "Compose & Helm ADRs"
Cohesion: 0.40
Nodes (5): ADR 0028: Compose topology, Compose profiles infra and apps with one-shot migration containers, ADR 0030: Generic service chart plus platform chart, Own charts/platform chart (postgres 16, apache/kafka KRaft, lgtm, kafka-init), Generic charts/service Helm chart with per-service values

### Community 60 - "Verify Verbs"
Cohesion: 0.50
Nodes (4): /verify command, verify-day skill, verify: verbs resolved via stack pack verify.yaml, Abstract verify verbs in day files

### Community 61 - "Cloud-Sync Env Types"
Cohesion: 0.50
Nodes (3): Cloudflare, Env, WorkerEnv

## Ambiguous Edges - Review These
- `AWS target: ECS Fargate, RDS, MSK Serverless, ALB (ADR-0033)` → `Terraform modules (vpc, eks, rds, msk, ecr, iam)`  [AMBIGUOUS]
  infra/terraform/README.md · relation: conceptually_related_to
- `CLI is the only writer; dashboard read-only` → `Learner journal`  [AMBIGUOUS]
  progress/journal.md · relation: conceptually_related_to

## Knowledge Gaps
- **69 isolated node(s):** `dev.architecturelearner:architecture-learner-parent`, `dev.architecturelearner:loan-core-java8`, `DRAFT`, `ACTIVE`, `DELINQUENT` (+64 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 585 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **16 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `vitest` connect `Cloud-Sync Worker Config` to `Cloud-Sync Auth & HTTP`?**
  _High betweenness centrality (0.013) - this node is a cross-community bridge._
- **What connects `dev.architecturelearner:architecture-learner-parent`, `dev.architecturelearner:loan-core-java8`, `DRAFT` to the rest of the system?**
  _69 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Bench CLI Core` be split into smaller, more focused modules?**
  _Cohesion score 0.06373626373626373 - nodes in this community are weakly interconnected._
- **Why does `computeState()` connect `Bench Tests & Helpers` to `Cloud-Sync Auth & HTTP`?**
  _High betweenness centrality (0.010) - this node is a cross-community bridge._
- **Should `Bench Tests & Helpers` be split into smaller, more focused modules?**
  _Cohesion score 0.05203442879499218 - nodes in this community are weakly interconnected._

### Low-confidence Hints
_AMBIGUOUS edges — the extractor was unsure. Verify before acting on these._

- **What is the exact relationship between `AWS target: ECS Fargate, RDS, MSK Serverless, ALB (ADR-0033)` and `Terraform modules (vpc, eks, rds, msk, ecr, iam)`?**
  _Edge tagged AMBIGUOUS (relation: conceptually_related_to) - confidence is low._
- **What is the exact relationship between `CLI is the only writer; dashboard read-only` and `Learner journal`?**
  _Edge tagged AMBIGUOUS (relation: conceptually_related_to) - confidence is low._