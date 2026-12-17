#!/usr/bin/env bash
# Builds the Graphify map in the workspace: AST only, no LLM, so there is no index usage to report.
set -euo pipefail
graphify update .
