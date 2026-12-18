# Dry runs (not counted)

`baseline/B2/1-a`: first B2 attempt. The generated P2 code passed its 93 tests when built from `benchmark/subject`, but was
graded as failed because the B2 checks ran Maven from a workspace root with no POM. `curriculum/vectors` was also missing
from the workspace, so the agent wrote its own vectors. Both were fixed in `benchmark/tasks/B2/` and the run was repeated.

`baseline/B4/1-a`: first B4 attempt. It passed, but started from an incomplete `subject-p3` tag: the repo's `.gitignore` rule
`out/` had dropped the three `port/out` interfaces, so the agent had to recreate them. `infra/CONTRACT.md` was also missing
from the workspace. The tag and the B4-B6 tasks were fixed and the run was repeated.

`baseline/B6/1-a`: first B6 attempt. The plan session hit the subscription's 5-hour usage limit after 26 turns, and the implement
session was refused at once, so nothing was built. The harness still graded it as passing (P5's tests, untouched). It now marks a
session that ends in an API error as invalid and stops the run there.

`baseline/P6N/1-a`: first P6N attempt ($3.05). The planner ran three Explore subagents in parallel, and the harness counted their
messages toward the plan phase's 60-turn cap, so the plan was cut off after 2 minutes, before it had a plan; nothing was built.
It was then graded as passing on the untouched P5 workspace. The cap now counts only the session's own turns (subagent tokens
are still priced), a capped run is no longer graded, and the run was repeated.

`baseline/P6N/2/1-a`: second P6N attempt ($0.07). The plan session hit the subscription's usage limit on its first turn; the
harness marked it invalid and did not grade it. It was repeated after logging in again.
