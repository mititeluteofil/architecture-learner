# ADR 0031: HPA on CPU for loan-service only; consumers bounded by partitions

## Status
Accepted (team decision, P8, benchmark subject)

## Context
The spine's P8 slot teaches autoscaling, but scaling Kafka consumers beyond the partition count does nothing.

## Options
1. HPA on CPU for both services.
2. HPA on CPU for loan-service; fixed replicas for payments-service.
3. KEDA on consumer lag.

## Decision
**loan-service:** HPA v2, CPU 70%, min 2, max 6, scale-down window 300 s. **payments-service:** 2 fixed replicas. Topics have 6 partitions, so up to 6 consumers are useful. KEDA is documented as the next step and not built. **PDB:** `minAvailable: 1` on both.

## Consequences
- The max replicas × pool size must fit Postgres connections (ADR-0032).
- A k6 load test is part of the P8 checks.
