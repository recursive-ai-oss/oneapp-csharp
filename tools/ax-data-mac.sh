#!/bin/sh
# Uses samples/AccessibleData the way a VoiceOver user's tools do, through the AXUIElement API (tools/AxProbe) and real keys, and prints what the client reads and
# is told for each step: typed text, a focus move, a table cell edit, a row added and removed, a link added, a label renamed and a live region. Around each step it
# prints what the accessibility bridge says the step cost (the app's `status`: looks that patched the picture, looks that built it again, objects worked out).
#   tools/ax-data-mac.sh [rows] [work-dir]
# Needs the .NET SDK and the Accessibility permission for the program running it. It touches only the app it starts, and types only while that app is frontmost.
# For tables over ten rows the tree is read through the first and last few children of each element (AXPROBE_FANOUT).
set -eu
ROWS=${1:-2}
root=$(cd "$(dirname "$0")/.." && pwd)
W=${2:-$root/.cache/ax-data-mac}
mkdir -p "$W/capture"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
export ONEAPP_ARTIFACTS="$W/art"
dotnet build "$root/samples/AccessibleData" -c Debug -v quiet -clp:NoSummary > "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }
dotnet build "$root/src/OneApp.Cli" -c Debug -v quiet -clp:NoSummary >> "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }
dotnet build "$root/tools/AxProbe" -c Release -v quiet -clp:NoSummary >> "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }
APP=$(find "$W/art" -type f -name AccessibleData -path '*/bin/AccessibleData/debug/*' | head -1)
CLI=$(find "$W/art" -type f -name oneapp -path '*debug*' | head -1)
PROBE=$(find "$W/art" -type f -name AxProbe -path '*release*' | head -1)
INFO=$W/h.json
rm -f "$INFO"
ONEAPP_HARNESS=tcp:0 ONEAPP_HARNESS_INFO=$INFO "$APP" --rows "$ROWS" > "$W/app.log" 2>&1 &
PID=$!
trap 'kill $PID 2>/dev/null || true' EXIT
i=0; until [ -s "$INFO" ]; do i=$((i + 1)); [ $i -lt 120 ] || { echo "app did not start"; tail "$W/app.log"; exit 1; }; sleep 0.5; done
sleep 2
# The first look builds the whole picture; on a page of tens of thousands of rows it outlasts the system's six-second wait for an answer, so ask again until one comes.
if [ "$ROWS" -gt 10 ]; then
    t0=$(python3 -c 'import time; print(time.time())')
    i=0; until "$PROBE" "$PID" show:Data 2>&1 | grep -q 'role=AXHeading'; do i=$((i + 1)); [ $i -lt 60 ] || break; sleep 3; done
    echo "first read answered after $i retries, $(python3 -c "import time; print('%.1f' % (time.time() - $t0))") s after the first ask"
fi
# On a table this big a row edit takes the app longer than the system waits for an action to answer (it then reports error -25204 though the action ran), so wait for the page to settle before reading.
SETTLE=1; if [ "$ROWS" -ge 50000 ]; then SETTLE=8; fi
status() { "$CLI" status --app "$INFO" | python3 -c 'import json,sys; a=json.load(sys.stdin)["accessibility"]; print("patches=%d rebuilds=%d objectsBuilt=%d %s" % (a.get("patches",0), a.get("rebuilds",0), a.get("objectsBuilt",0), a.get("lastRebuild","")))'; }
count() { "$CLI" status --app "$INFO" | python3 -c 'import json,sys; a=json.load(sys.stdin)["accessibility"]; print(a.get("patches",0), a.get("rebuilds",0), a.get("objectsBuilt",0))'; }
step() { # <title> <probe steps...>
    title=$1; shift
    echo; echo "=== $title"
    before=$(count)
    "$PROBE" "$PID" watch "$@" wait:2 notes 2>&1 | sed 's/^/  /'
    after=$(count)
    set -- $before $after
    echo "--- cost of this step: patches +$(($4 - $1)) rebuilds +$(($5 - $2)) objectsBuilt +$(($6 - $3))"
}

echo "=== rows=$ROWS pid=$PID"
if [ "$ROWS" -gt 10 ]; then export AXPROBE_FANOUT=8; fi
echo "=== the tree as first read"
"$PROBE" "$PID" tree 2>&1 | head -60
echo "bridge: $(status)"

echo; echo "=== read the table by ranges (AXRows count, rows and cells by position)"
"$PROBE" "$PID" rows:AXTable/Orders 2>&1 | sed 's/^/  /'

echo; echo "=== bring the app forward, focus the name field and type ab with real keys"
before=$(count)
"$PROBE" "$PID" watch front focus:AXTextField/Name focused type:ab wait:2 show:AXTextField/Name notes 2>&1 | sed 's/^/  /'
after=$(count); set -- $before $after
echo "--- cost of this step: patches +$(($4 - $1)) rebuilds +$(($5 - $2)) objectsBuilt +$(($6 - $3))"

step 'move focus with Shift+Tab (the key through AXProbe is not available: press the Edit cell button, which takes focus)' press:"Edit cell" focused
step 'edit a table cell (press "Edit cell")' press:"Edit cell" wait:$SETTLE show:"Apricot 2"
step 'add a row (press "Add row")' press:"Add row" wait:$SETTLE show:"Row added" show:"Plum" wait:3 show:"Plum"
step 'remove a row (press "Remove row")' press:"Remove row" wait:$SETTLE show:"Row removed"
step 'add a link (press "Add link")' press:"Add link" wait:1 show:"link $((ROWS + 2))"
step 'rename the label (press "Rename label")' press:"Rename label" wait:1 show:"Full name"
echo; echo "=== the tree after all steps"
"$PROBE" "$PID" tree 2>&1 | head -60
"$CLI" capture --source window --out "$W/capture/data-$ROWS.png" --app "$INFO" > /dev/null 2>&1 || true
echo "captures: $(ls "$W/capture" | tr '\n' ' ')"
