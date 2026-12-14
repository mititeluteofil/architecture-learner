# PLAN — P9 `loan-platform-cloud` (days 26–29)

**Goal:**
- Describe the AWS environment in Terraform and test what can be tested locally on LocalStack.
- Build, test and ship from GitHub Actions.
- Do one real deploy to AWS on Day 29, then tear it down the same day.

## Target on AWS (ADR-0033)

| Need | AWS service |
|---|---|
| Containers | ECS on Fargate, 1 cluster, 2 services |
| HTTP entry | ALB with path routing (`/v1/loans*` → loan, `/v1/payments*` → payments) |
| Database | RDS PostgreSQL 16, `db.t4g.micro`, single-AZ |
| Kafka | Amazon MSK Serverless (IAM auth) |
| Images | ECR, one repository per service |
| Secrets | Secrets Manager (DB passwords) → ECS task `secrets` |
| Telemetry | ADOT collector sidecar → CloudWatch / X-Ray (OTLP stays the app contract) |
| Network | VPC with 2 AZs, public subnets for the ALB, private subnets for tasks/RDS/MSK, 1 NAT gateway |

We chose ECS over EKS because the Day 29 goal is a first real deploy, not a second Kubernetes. The Helm work stays in P8. ADR-0033 records what this trades away.

## Terraform layout (ADR-0034)

```text
infra/terraform/
  modules/network  modules/ecr  modules/secrets  modules/rds  modules/msk  modules/ecs-service  modules/alb  modules/github-oidc
  envs/local/      LocalStack: provider endpoints → localhost:4566; only network, ecr*, secrets, github-oidc(IAM)
  envs/aws-dev/    real AWS: all modules; state in S3 with native lockfile (use_lockfile = true)
```

**LocalStack scope** (daily, Days 26–28):
- **Applied:** the modules the free LocalStack Community supports (VPC, IAM, Secrets Manager, S3).
- **Planned only, never applied:** the rest (`terraform validate` + `plan` against LocalStack with mocked data sources, plus `tflint`). LocalStack Community does not emulate ECS, RDS or MSK.
- **ECR:** if ECR isn't available in our LocalStack edition, it moves to the "planned only" set.

## CI/CD (ADR-0035)

| Workflow | Trigger | Does |
|---|---|---|
| `subject-ci.yml` | PR, push | `mvn verify` (Testcontainers), contract tests, ArchUnit, PIT on changed modules, `helm lint`, `terraform fmt -check` + `validate` + `tflint` |
| `subject-images.yml` | push to main / tag `subject-*` | Jib build → push to ECR, using a GitHub OIDC role (no stored AWS keys) |
| `subject-infra.yml` | PR touching `infra/terraform` | `terraform plan` for `aws-dev`, posted as a PR comment |
| `subject-deploy.yml` | manual (`workflow_dispatch`) + GitHub Environment `aws-dev` with required reviewer | `terraform apply`, then ECS service update to the image SHA, then the smoke test against the ALB |
| `subject-destroy.yml` | manual + same environment | `terraform destroy` |

## Day 29 (ADR-0036)

1. **Budget:** an AWS Budget alert at $20 is created first, by Terraform.
2. **Deploy:** the apply runs only through `subject-deploy.yml`, after a reviewer approves. Nobody runs `terraform apply` against real AWS from a laptop.
3. **Smoke:** the smoke test runs against the ALB; screenshots of the traces go in the journal.
4. **Destroy:** `subject-destroy.yml` runs the same day. NAT, MSK and ALB are charged by the hour. Expected cost for one day is under $15.

## Tests and checks

- **Terraform:** `terraform test` for the `ecs-service` and `network` modules (plan-mode assertions).
- **Contract:** the smoke test uses the same script as P7 and P8, parameterised by base URL.

## Done when

- **Deploy:** the smoke test passes on AWS once, the environment is destroyed, and the bill is checked.
- **Release:** the `subject-p9` tag is pushed.

## ADRs

- 0033 AWS target: ECS Fargate, RDS, MSK Serverless, ALB
- 0034 Terraform layout and what LocalStack can and can't cover
- 0035 GitHub Actions with OIDC and an approval-gated deploy
- 0036 Day 29: budget alarm, same-day destroy
