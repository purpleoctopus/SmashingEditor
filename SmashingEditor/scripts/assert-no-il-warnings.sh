#!/usr/bin/env bash
# Fail if a publish log contains IL2xxx / IL3xxx warnings (trim / AOT).
set -euo pipefail
if [[ $# -lt 1 ]]; then
  echo "usage: $0 <publish.log>" >&2
  exit 2
fi

if grep -E 'warning IL[23][0-9]{3}' "$1"; then
  echo "trim/AOT warnings found in $1" >&2
  exit 1
fi
