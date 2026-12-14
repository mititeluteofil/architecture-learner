# Hand-made run protocol

For a task done interactively in Claude Code instead of `bench run`. Follow it exactly: the numbers are only comparable if everyone does the same thing. Models and efforts below come from `benchmark/models.yaml`.

0. `node tools/bench/bench.mjs prepare --arm <arm> --task <T> --person <you>` and `cd` into the printed workspace.
1. **Plan session.** Start `claude`, then `/model <plan model>` and `/effort <plan effort>` (values in `models.yaml`). Switch to plan mode (Shift+Tab). Paste the contents of `benchmark/tasks/<T>/task.md` followed by: *"You are in the PLAN phase. Do not edit files. Investigate the code, then reply with the complete answer or implementation plan."* Do not answer questions beyond "continue". Copy the final plan to `plan.md` in the run folder (`benchmark/runs/<arm>/<T>/<rep>-<you>/plan.md`). Exit.
2. **Implement session.** Start a **new** `claude`. Set the implement model and effort. Paste the task prompt, then *"Apply this plan:"* and the plan, then the task's `verify_cmd`. Let it finish. Do not steer except to say "continue".
3. **Fix (only if the visible tests fail).** In a new session, one repair pass with the test output.
4. Note the minutes you spent (typing, waiting, reviewing) as `--human-min`.
5. `bench ingest` the session files (`~/.claude/projects/...`). The run is marked **invalid** if any message came from another model.

Do not use subagents with a different model, do not add hints, and do not look at another arm's result for the same task before you finish.
