#!/usr/bin/env bash
# Updates the Graphify map after the code changed: AST only, no LLM.
set -euo pipefail
graphify update .
