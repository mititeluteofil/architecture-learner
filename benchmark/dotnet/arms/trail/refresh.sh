#!/usr/bin/env bash
set -euo pipefail
: "${TRAILCODE_REFRESH_CMD:=trail build}"
eval "$TRAILCODE_REFRESH_CMD"
