# PLAN — P8 `loan-platform-k8s` (days 23–25)

**Goal:** Run the system on a local kind cluster with Helm, autoscale `loan-service`, and switch request handling to virtual threads with pools sized on purpose.

## Scope

- **In:**
  - the kind cluster config;
  - a generic `service` Helm chart plus a `platform` chart for the backing services;
  - per-service values and `values-java.yaml`;
  - HPA;
  - probes;
  - PodDisruptionBudgets;
  - virtual threads.
- **Out:** cloud (P9).

## Layout (ADR-0030)

```text
infra/k8s/
  kind/cluster.yaml                  1 control-plane + 2 workers, extraPortMappings 80/443, local registry on :5001
  charts/service/                    Deployment, Service, HPA, PDB, ConfigMap, ServiceAccount, (optional) Job for Flyway
  charts/platform/                   postgres (StatefulSet, official image), kafka (KRaft StatefulSet, apache/kafka), lgtm, kafka-init Job
  values/loan-service.yaml           name, image, env, HPA on
  values/payments-service.yaml       HPA off, replicas 2
  values/values-java.yaml            JVM-specific: resources, JAVA_TOOL_OPTIONS
  Makefile                           up (kind + registry + metrics-server + charts), down, load-images
```

- **No third-party charts:** we don't use Bitnami or other external charts. The platform chart is small and ours, so it's readable, and it's code the benchmark agents have to navigate.
- **Flyway:** a Helm `pre-install,pre-upgrade` hook Job per service.

## Probes and resources

- **Liveness and readiness:** `/health/live` and `/health/ready`.
- **Startup probe:** `/health/live`, with `failureThreshold` 30 × 2 s to cover JVM start.
- **Java resources** (`values-java.yaml`):
  - requests: cpu 250m, memory 512Mi;
  - limits: memory 768Mi, no CPU limit (avoids CFS throttling);
  - `-XX:MaxRAMPercentage=75`.

## Autoscaling (ADR-0031)

- **loan-service:** HPA `autoscaling/v2` on CPU at 70% average utilisation, min 2, max 6. The scale-down stabilisation window is 300 s.
- **payments-service:** fixed at 2 replicas. Its consumers are limited by the 6 partitions, so CPU-based scaling buys little. KEDA on consumer lag is noted as a later option, not built.
- **PDB:** `minAvailable: 1` for both services.
- **Load test:** `infra/k8s/load/k6-payments.js` (k6 in a Job) drives the HPA to scale out; the run records the replica count over time.

## Concurrency (ADR-0032)

- **Virtual threads:** `spring.threads.virtual.enabled=true` for Tomcat request handling and `@Scheduled`.
- **Bottleneck:** the HikariCP pool size (10 per pod), stated in `values-java.yaml` as `DB_POOL_SIZE`.
  - Total connections = pods × pool, which must stay under Postgres `max_connections` (100). At HPA max that's 6 × 10 + 2 × 10 = 80.
- **Pinning:** no `synchronized` around I/O in our code. The JDBC driver version must be one that avoids pinning (pgjdbc ≥ 42.6).
- **Outbox relay:** safe with many replicas because `FOR UPDATE SKIP LOCKED` (ADR-0020) means no leader election is needed.

## Tests and checks

- **End to end:** `make -C infra/k8s up && helm test` runs the smoke Job (the same flow as the P7 smoke script).
- **Pod loss:** kill a `loan-service` pod during the k6 run; zero saga failures are allowed.
- **Chart checks:** `helm lint` and `helm template | kubeconform` in CI.

## Done when

- **Behaviour:** the HPA scales from 2 to more than 2 and back under load, and the pod-kill test passes.
- **Release:** the `subject-p8` tag is pushed.

## ADRs

- 0030 One generic service chart plus our own platform chart, no third-party charts
- 0031 HPA on CPU for loan-service only; consumers bounded by partitions
- 0032 Virtual threads, with the connection pool as the stated limit
