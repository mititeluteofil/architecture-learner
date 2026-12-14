# Session Log

_Rolling FIFO, last 7 sessions. Newer entries on top._

## Session 02 — Day 01 — `p1-loan-core-java8` — 2026-11-05

**Attempted:** Implemented the monetary value object with tests, plus a property test, and an identifier value object that validates its input. Core aggregate still unfinished; its tests not yet written. Ran about 70 minutes over plan.
**Decided:** An identifier holding the wrong version is rejected, not converted, since converting would change identity. Rounding is half-even to two decimals.
**Stuck on:** An ordering test that failed intermittently; it now passes but the cause is unconfirmed.
**Buddy noticed:** Learner realised some business rules come from another party and that they had been playing analyst and developer at once. Still conflated creating an identity with validating one in the reflection. Strongly prefers direct answers to conceptual questions and clear "that's wrong" feedback over repeated rephrased questions.

## Session 01 — Day 01 — `p1-loan-core-java8` — 2026-05-30

**Attempted:** Ran the scaffolding setup and wrote two architecture decision records covering currency handling and identifier constraints. Did not reach code implementation.
**Decided:** Currency mismatches in arithmetic should throw immediately, keeping the domain pure and delegating conversion orchestration to the application layer. Identifiers should use a time-sortable variant via a static factory method for encapsulation.
**Stuck on:** Time — session budget was consumed by design documentation before implementation began.
**Buddy noticed:** Learner engages the "why" deeply before writing any code; the entire first session was planning and decision-writing.
