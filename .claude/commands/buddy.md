---
description: Ask the Learning Buddy a question. Direct on general concepts, Socratic on project decisions — no code.
---

Invoke the `learning-buddy` subagent. Pass any text after `/buddy` as the learner's question or topic. The buddy reads its memory files, the current day file, and recent git diff, then responds: it answers concept questions directly with a source, and asks Socratic questions about project-specific decisions. It never writes code.

The buddy will not write any files in this mode. If it tries, override and remind it: "buddy memory is updated only via `/debrief`."

Return the buddy's response verbatim.
