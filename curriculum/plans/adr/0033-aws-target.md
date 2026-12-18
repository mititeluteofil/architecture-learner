# ADR 0033: AWS target: ECS Fargate, RDS, MSK Serverless, ALB

## Status
Accepted (team decision, P9, benchmark subject)

## Context
Day 29 is the first real deploy: it should be short, cheap and easy to tear down.

## Options
1. EKS (reuse the Helm charts).
2. ECS on Fargate.
3. App Runner or Lambda.

## Decision
Use **ECS on Fargate** (2 services) behind an **ALB**, **RDS PostgreSQL 16** (`db.t4g.micro`, single-AZ), **MSK Serverless** with IAM auth, **ECR**, **Secrets Manager**, and an **ADOT collector sidecar** sending OTLP to CloudWatch and X-Ray. The VPC has 2 AZs and 1 NAT gateway. EKS is rejected for Day 29: the control plane costs more and adds a second Kubernetes to learn in a day.

## Consequences
- The P8 Helm charts aren't reused in AWS; the task definitions mirror the same env contract.
- MSK IAM auth needs the `aws-msk-iam-auth` library and SASL config behind an AWS-only Spring profile.
