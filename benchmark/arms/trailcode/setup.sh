#!/usr/bin/env bash
# Sets up Trail Code (`trail`, npm @trailhq/trail-code, pinned below) in the workspace.
# `trail init` builds the code map ($0, no LLM) and wires its hooks into .claude/settings*.json.
# --no-global keeps it out of ~/.claude; --team keeps learnings in the workspace's .trail/learnings/;
# --plain skips the LLM look-back over past sessions, so indexing costs no tokens.
# The skill lives in this arm's .claude/skills/trail/, copied in because `bench run` loads project settings only.
set -euo pipefail
: "${TRAILCODE_VERSION:=0.30.5}"
v=$(trail --version)
[ "$v" = "$TRAILCODE_VERSION" ] || { echo "trail $v installed, arm pinned to $TRAILCODE_VERSION" >&2; exit 1; }
: "${TRAILCODE_CMD:=trail init --no-agents --no-global --no-statusline --team --plain}"
cp -r .claude/skills/trail .bench/trail-skill   # init removes repo-level skills; put it back after
eval "$TRAILCODE_CMD" < /dev/null
mkdir -p .claude/skills && rm -rf .claude/skills/trail && mv .bench/trail-skill .claude/skills/trail
