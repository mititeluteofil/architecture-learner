Implement project P5 (p5-loan-persistence-events) of this repository, following the spec exactly.

The spec is in spec/p5-loan-persistence-events/PLAN.md and the decisions are already made in spec/adr/ (the ADRs listed in the plan). Do not re-decide them. Build on the existing code and keep it compiling and tests green. Add the tests the plan asks for.

Workspace layout: the workspace root IS the root of `benchmark/subject/` in the spec. Put the parent `pom.xml` and the modules at the workspace root (for example `loan-service/loan-domain/`, not `benchmark/subject/loan-service/loan-domain/`); every `benchmark/subject/...` path in the spec is relative to it. `mvn -q -B verify` is run from the workspace root. Keep the spec/ folder untouched.
