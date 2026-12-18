Implement project P5 (p5-loan-persistence-events) of this repository, following the spec exactly.

The spec is in spec/p5-loan-persistence-events/PLAN.md and the decisions are already made in spec/adr/ (the ADRs listed in the plan). Do not re-decide them. Build on the existing code and keep it compiling and tests green. Add the tests the plan asks for.

Environment note: the container engine only accepts Docker API 1.41 or newer, so use Testcontainers 1.21.4 (override the version managed by the Spring Boot BOM); older versions cannot connect.

`infra/CONTRACT.md`, which the plan refers to, is at spec/infra/CONTRACT.md.
