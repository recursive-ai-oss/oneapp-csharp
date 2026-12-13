#!/bin/sh
# A NativeAOT app that sets a menu bar runs on the headless backend and a tool runs one of its menu commands: publishes samples/ShellDemo with the development
# listener, starts it with --headless, lists the menus with the `menu_bar` verb, chooses "Demo > Open dialog" and checks that a second window opened.
#   tools/menu-bar-headless.sh [work-dir]     (macOS, Linux; Windows through Git Bash)
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
W=${1:-$root/.cache/menu-bar-headless}
mkdir -p "$W"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
export ONEAPP_ARTIFACTS="$W/art"
dotnet publish "$root/samples/ShellDemo" -c Release -p:OneAppHarness=true -p:TreatWarningsAsErrors=true -v q -clp:NoSummary -o "$W/app" > "$W/publish.log" 2>&1 || { tail -20 "$W/publish.log"; exit 1; }
dotnet build "$root/src/OneApp.Cli" -c Debug -v q -clp:NoSummary -o "$W/cli" > "$W/cli.log" 2>&1 || { tail -20 "$W/cli.log"; exit 1; }
echo "publish warnings: $(grep -c 'warning' "$W/publish.log" || true)"
INFO=$W/h.json
rm -f "$INFO"
ONEAPP_HARNESS=tcp:0 ONEAPP_HARNESS_INFO=$INFO "$W/app/shelldemo" --headless > "$W/app.log" 2>&1 &
PID=$!
trap 'kill $PID 2>/dev/null || true' EXIT
i=0; until [ -s "$INFO" ]; do i=$((i + 1)); [ $i -lt 120 ] || { echo "the app did not start"; tail "$W/app.log"; exit 1; }; sleep 0.5; done
oa() { dotnet "$W/cli/oneapp.dll" "$@" --app "$INFO"; }
echo "started: pid $PID"
oa call menu_bar | head -c 400; echo
echo "windows before: $(oa call windows | grep -o '"id"' | wc -l | tr -d ' ')"
oa call menu_bar '{"path":"Demo > Open dialog"}' | head -c 300; echo
sleep 1
echo "windows after: $(oa call windows | grep -o '"id"' | wc -l | tr -d ' ')"
oa capture --source raster --out "$W/after.png" > /dev/null
