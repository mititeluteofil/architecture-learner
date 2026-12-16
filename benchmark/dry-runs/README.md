# Dry runs (not counted)

`baseline/B2/1-a`: first B2 attempt. The generated P2 code passed its 93 tests when built from `benchmark/subject`, but was
graded as failed because the B2 checks ran Maven from a workspace root with no POM. `curriculum/vectors` was also missing
from the workspace, so the agent wrote its own vectors. Both were fixed in `benchmark/tasks/B2/` and the run was repeated.
