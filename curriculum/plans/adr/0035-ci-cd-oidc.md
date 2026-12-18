# ADR 0035: GitHub Actions with OIDC and an approval-gated deploy

## Status
Accepted (team decision, P9, benchmark subject)

## Context
CI must build and test everything, push images and change AWS, without long-lived keys or unreviewed applies.

## Options
1. Static AWS keys in secrets.
2. GitHub OIDC → IAM role, with environment protection.

## Decision
Five workflows, all with the `subject-` prefix: ci, images, infra (plan comment), deploy, destroy. AWS access uses **GitHub OIDC** with a role trusted for this repo; deploy and destroy are limited to the `aws-dev` environment, which needs a reviewer. `terraform apply` against real AWS runs **only** in `subject-deploy.yml`.

## Consequences
- There are no AWS secrets in the repo or in GitHub.
- Every real change has a reviewer and a log.
