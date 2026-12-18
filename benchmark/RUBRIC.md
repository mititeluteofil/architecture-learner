Score each criterion 1–5 (1 = poor, 3 = acceptable, 5 = excellent). The arm is hidden; do not try to guess it.

1. **correctness** — does the diff do what the task asks, including edge cases? No obvious bugs.
2. **fit** — does it follow the existing design (ports/adapters, naming, error handling) instead of inventing a parallel style?
3. **readability** — clear names, small methods, no dead code or noise comments.
4. **scope** — only what the task needs. Unrelated edits, drive-by refactors or missing pieces lower the score.

Record with: `node tools/bench/bench.mjs review --grade <id> --by <you> --scores <correctness>,<fit>,<readability>,<scope>`
