#!/usr/bin/env bash
# Sets up Trail Code in the workspace. TODO (PLAN open question 1): pin the exact tool/version and how it plugs in.
# Set TRAILCODE_CMD to the command that initialises/indexes the current directory.
# If the tool calls an LLM, write its token usage to .bench/index-usage.json:
#   {"model":"<id>","input":0,"output":0,"cache_write":0,"cache_read":0}
set -euo pipefail
: "${TRAILCODE_CMD:?set TRAILCODE_CMD to the Trail Code setup command (see benchmark/GUIDE.md)}"
eval "$TRAILCODE_CMD"
