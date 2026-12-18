#!/usr/bin/env bash
set -euo pipefail
: "${TRAILCODE_REFRESH_CMD:=${TRAILCODE_CMD:?set TRAILCODE_CMD}}"
eval "$TRAILCODE_REFRESH_CMD"
