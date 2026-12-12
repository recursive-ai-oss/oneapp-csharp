#!/bin/sh
# Reads samples/ScrollParts the way a VoiceOver user's tools do, through the AXUIElement API (tools/AxProbe): the tree at the start, after the Down button is
# pressed and after the last marker is pressed. The marker group and the buttons are siblings of the scroll container.
#   tools/ax-scrollparts-mac.sh [--links] [work-dir]
# Needs the .NET SDK and the Accessibility permission for the program running it. It touches only the app it starts.
set -eu
ARGS=""; [ "${1:-}" = "--links" ] && { ARGS="--links"; shift; }
root=$(cd "$(dirname "$0")/.." && pwd)
W=${1:-$root/.cache/ax-scrollparts-mac}
mkdir -p "$W"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
export ONEAPP_ARTIFACTS="$W/art"
dotnet build "$root/samples/ScrollParts" -c Debug -v quiet -clp:NoSummary > "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }
dotnet build "$root/tools/AxProbe" -c Release -v quiet -clp:NoSummary >> "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }
APP=$(find "$W/art" -type f -name ScrollParts -path '*debug*' | head -1)
PROBE=$(find "$W/art" -type f -name AxProbe -path '*release*' | head -1)
"$APP" $ARGS > "$W/app.log" 2>&1 &
PID=$!
trap 'kill $PID 2>/dev/null || true' EXIT
sleep 6
echo "### initial"; "$PROBE" "$PID" tree 2>&1
echo; echo "### press Down"; "$PROBE" "$PID" press:Down wait:1 tree 2>&1
echo; echo "### press Four"; "$PROBE" "$PID" press:Four wait:1 tree 2>&1
