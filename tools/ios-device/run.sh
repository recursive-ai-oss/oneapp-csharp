#!/bin/bash
# Runs the simulator checks on a simulator device of its own, created for the run and deleted at the end:
#   tools/ios-device/run.sh                 setup, then check.sh (every section)
#   tools/ios-device/run.sh pickers notify  setup, then only those sections
#   SHARE=1 tools/ios-device/run.sh         setup, then share-check.sh
# DEVICE=<udid> uses a simulator that exists already, and leaves it as it was.
set -u
here=$(cd "$(dirname "$0")" && pwd)
. "$here/env.sh"
"$here/setup.sh" || exit 1
if [ -n "${SHARE:-}" ]; then "$here/share-check.sh"; else "$here/check.sh" "$@"; fi
