# ADR 0036: Day 29: budget alarm, same-day destroy

## Status
Accepted (team decision, P9, benchmark subject)

## Context
Real AWS costs money by the hour: NAT, MSK, ALB and RDS.

## Options
1. Leave the environment running.
2. Create, test and destroy on the same day, with a budget alarm.

## Decision
Terraform creates an **AWS Budget alert at $20** before anything else. The deploy, smoke test and evidence capture happen on Day 29, and **`subject-destroy.yml` runs the same day**. The expected cost is under $15. Any resource left after destroy is a defect, checked with the AWS Cost Explorer next day.

## Consequences
- There is no standing cloud environment; later demos redeploy from scratch, which also proves the deploy is repeatable.
