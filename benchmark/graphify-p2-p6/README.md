# Graphify arm, P2–P6 (B2–B6), run on 2026-12-16

- `../subject/` : final P6 code (all of P2–P6), same as git tag `subject-p6`.
- `snapshots/p2 … p5` : the code at the end of each earlier project (git tags `subject-p2 … subject-p5`).
- `../runs/graphify/B2..B6/` : the counted runs (records, transcripts, diffs, grading logs). `../RESULTS.md` / `.html`: the report.
- `chain.mjs` : driver that ran B2→B6, guarded against API errors/empty diffs, and made the `subject-pN` tags.
- `logs/` : driver output, including the early failed starts (tar and bash problems on Windows).
- `discarded-attempts/` : runs NOT counted: B2 attempt 0 (no POM at workspace root), B5 and B6 (5-hour usage limit hit, no code written).
- `graphify-out-final-P6/` : the Graphify code map as of the end of B6.
- The tags are local only; nothing was pushed.
