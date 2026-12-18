# P5N, not counted: usage limit (second attempt)

Run on 2026-12-17, from 21:35 (Europe/Bucharest), from `dotnet-p4`, after memory was freed.

- The plan phase finished normally.
- The implement phase ended with an API error after about 11 minutes: "You've hit your 5-hour limit · resets 1:30am". The harness marked the run invalid and skipped the visible-test check and the fix pass.
- The code was left half-done: the build had errors in two test projects, one architecture test failed (a port added without updating the port list), and `contracts/openapi/loan-api.yaml` was edited (out of scope). None of this is a finding about the port; the agent was stopped mid-work.
