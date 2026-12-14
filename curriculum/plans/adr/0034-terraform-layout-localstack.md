# ADR 0034: Terraform layout and what LocalStack can and can't cover

## Status
Accepted (team decision, P9, benchmark subject)

## Context
The curriculum wants LocalStack daily and real AWS only on Day 29. LocalStack Community doesn't emulate ECS, RDS or MSK.

## Options
1. Pay for LocalStack Pro.
2. Split the modules: apply on LocalStack what Community supports, only validate and plan the rest.

## Decision
Use `modules/` (network, ecr, secrets, rds, msk, ecs-service, alb, github-oidc) and `envs/local` + `envs/aws-dev`. **Local** applies network, IAM/OIDC, secrets and S3 on LocalStack Community; the other modules get `validate`, `plan`, `tflint` and `terraform test` in plan mode. **aws-dev** state is in S3 with `use_lockfile = true` (no DynamoDB). The Terraform version is pinned to ≥ 1.10.

## Consequences
- Some modules are first applied for real on Day 29; that risk is accepted and limited by plan-mode tests.
- There's no LocalStack Pro cost.
