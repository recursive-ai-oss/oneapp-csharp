#!/bin/sh
# A person's path through an in-app update on macOS: samples/Updatable is installed as an ad-hoc signed version 1 bundle with `oneapp install`, a
# local web server serves the signed manifest and a zip of the version 2 bundle, and the app's own window buttons (pressed through the harness)
# take it from Check to Download to Restart. The check is the real one: codesign reads the running bundle's team (none for ad hoc, so only the new
# bundle's signature is verified), ditto zipped the bundle, and `open -n` starts the new one; the new process is read from the start log it writes.
#   tools/update-proof-mac.sh [work-dir]
# Needs the .NET SDK on PATH and python3. Everything it makes is under the work folder (and one log in the temp folder), removed at the end.
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
W=${1:-$root/.cache/update-proof-mac}
mkdir -p "$W/cli" "$W/serve" "$W/signing" "$W/captures" "$W/apps"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
export ONEAPP_SIGNING_CONFIG=$W/signing/signing.json
oa() { dotnet "$W/cli/oneapp.dll" "$@"; }
oap() { dotnet "$W/cli/oneapp.dll" "$@" --app "$W/info.json"; }
log() { echo "== $*"; }
startlog=${TMPDIR:-/tmp}/updatable-started.log
rm -f "$startlog"
SRV=; APP=
cleanup() {
    [ -z "$APP" ] || kill "$APP" 2>/dev/null || true
    [ -z "$SRV" ] || kill "$SRV" 2>/dev/null || true
    for p in $(sed -n 's/ .*//p' "$startlog" 2>/dev/null); do kill "$p" 2>/dev/null || true; done
    rm -f "$startlog"
}
trap cleanup EXIT

log "build the tool, make the key"
dotnet build "$root/src/OneApp.Cli/OneApp.Cli.csproj" -c Release -o "$W/cli" -v quiet -clp:NoSummary > "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }
pub=$(oa update-key | python3 -c 'import json,sys; print(json.load(sys.stdin)["publicKey"])')
port=$((20000 + $$ % 20000))
export OneAppUpdateUrl=http://127.0.0.1:$port/update.json OneAppUpdateKey=$pub OneAppHarness=true

log "package version 2 (a zip of the signed bundle plus the signed manifest), install version 1"
OneAppVersion=2.0.0 oa package "$root/samples/Updatable" --format zip --no-aot --update-manifest --output "$W/serve"
OneAppVersion=1.0.0 oa install "$root/samples/Updatable" --prefix "$W/apps" --no-aot
bundle=$W/apps/Updatable.app
echo "bundle: $bundle"
codesign -dv "$bundle" 2>&1 | grep -E "Identifier|TeamIdentifier|Signature" || true
plutil -p "$bundle/Contents/Info.plist" | grep -E "CFBundleShortVersionString|CFBundleVersion"

log "serve"
python3 -m http.server "$port" --bind 127.0.0.1 --directory "$W/serve" > "$W/http.log" 2>&1 &
SRV=$!
sleep 1

log "start version 1 (the program inside the bundle, with the listener on)"
ONEAPP_HARNESS=unix:auto ONEAPP_HARNESS_INFO=$W/info.json UPDATABLE_AUTOCHECK=0 "$bundle/Contents/MacOS/updatable" > "$W/app1.log" 2>&1 &
APP=$!
i=0; while [ ! -s "$W/info.json" ] && [ $i -lt 300 ]; do sleep 0.1; i=$((i + 1)); done
[ -s "$W/info.json" ] || { echo "the app did not start"; tail "$W/app1.log"; exit 1; }
oap wait "#version" --text "Version 1.0.0" --timeout 30000
oap capture --out "$W/captures/1-v1-start.png" > /dev/null
step() { oap click "$1" > /dev/null; n=0; until oap call update | grep -q "\"state\":\"$2\""; do n=$((n + 1)); [ $n -lt 240 ] || { echo "state $2 not reached"; oap call update; exit 1; }; sleep 0.5; done; oap call update; }
log "Check for updates"; step "#page .row button" available
oap capture --out "$W/captures/2-available.png" > /dev/null
log "Download"; step "[data-slot=update-banner] button" ready
oap capture --out "$W/captures/3-ready.png" > /dev/null
log "Restart"
oap click "[data-slot=update-banner] button" > /dev/null
n=0; while kill -0 "$APP" 2>/dev/null && [ $n -lt 100 ]; do n=$((n + 1)); sleep 0.2; done
echo "old process $APP ended: $(kill -0 "$APP" 2>/dev/null && echo no || echo yes)"; APP=
n=0; until grep -q " 2.0.0$" "$startlog" 2>/dev/null; do n=$((n + 1)); [ $n -lt 200 ] || { echo "the new version did not start"; cat "$startlog"; exit 1; }; sleep 0.2; done
echo "start log:"; cat "$startlog"
newpid=$(grep " 2.0.0$" "$startlog" | tail -1 | cut -d' ' -f1)
echo "new process $newpid: $(ps -p "$newpid" -o command= | cut -c1-200)"
plutil -p "$bundle/Contents/Info.plist" | grep -E "CFBundleShortVersionString"
codesign --verify --deep --strict "$bundle" && echo "installed bundle verifies"
sleep 3
echo "leftovers beside the bundle: $(ls -A "$W/apps" | tr '\n' ' ')"
echo PASS
