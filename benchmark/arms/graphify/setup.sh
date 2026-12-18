#!/usr/bin/env bash
# Builds the Graphify map in the workspace. TODO (PLAN open question 1): pin the exact tool/version and mode.
# Set GRAPHIFY_CMD to the command that indexes the current directory, e.g. GRAPHIFY_CMD="graphify ."
# If the tool calls an LLM, write its token usage to .bench/index-usage.json:
#   {"model":"<id>","input":0,"output":0,"cache_write":0,"cache_read":0}
set -euo pipefail
: "${GRAPHIFY_CMD:?set GRAPHIFY_CMD to the Graphify index command (see benchmark/GUIDE.md)}"
eval "$GRAPHIFY_CMD"
