Implement project P2 (p2-loan-core-modern) of this repository, following the spec exactly.

The spec is in spec/p2-loan-core-modern/PLAN.md and the decisions are already made in spec/adr/ (the ADRs listed in the plan). Do not re-decide them. Build on the existing code and keep it compiling and tests green. Add the tests the plan asks for.

The root of this workspace is the `benchmark/subject/` directory of the spec: put the parent `pom.xml` at the workspace root, and do not create a nested `benchmark/subject/`. Everything the build needs must stay inside this workspace. `projects/` is read-only input and is not a module of the build.
