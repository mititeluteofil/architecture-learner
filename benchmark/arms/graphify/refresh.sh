#!/usr/bin/env bash
# Updates the Graphify map after the code changed. Defaults to a full rebuild.
set -euo pipefail
: "${GRAPHIFY_REFRESH_CMD:=${GRAPHIFY_CMD:?set GRAPHIFY_CMD}}"
eval "$GRAPHIFY_REFRESH_CMD"
