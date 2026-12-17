
## Code map
A Graphify code map of this repository is in `graphify-out/` (built before you started, AST only, no LLM). Prefer it over grepping to find where things live:

- `graphify-out/GRAPH_REPORT.md`: communities, god nodes, an overview of the codebase.
- `graphify def NAME`, `graphify callers NAME`, `graphify callees NAME`, `graphify importers FILE`, `graphify tests NAME`, `graphify outline FILE`: terse `file:line` answers.
- `graphify query "<question>"`: a scoped subgraph for broader questions.
- After you add or move many files, run `graphify update .` (takes seconds, free) so the map matches the code.
