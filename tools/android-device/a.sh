#!/bin/bash
# One-off commands against the emulator: a.sh <adb args>, or a.sh ui <ui.py args>, or a.sh shot NAME.
. "$(dirname "$0")/env.sh"; . "$(dirname "$0")/lib.sh"
"$@"
