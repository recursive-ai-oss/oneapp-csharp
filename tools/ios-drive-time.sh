#!/bin/sh
# Times tools/ios-drive on a Simulator device of its own: starts samples/RawControls, runs a one-step script and prints when each line of xcodebuild's output arrived.
#   tools/ios-drive-time.sh [work-dir]   (macOS with Xcode; the device is made here and deleted at the end)
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
W=${1:-$root/.cache/ios-drive-time}
mkdir -p "$W"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
export ONEAPP_ARTIFACTS="$W/art"
rt=${RUNTIME:-$(xcrun simctl list runtimes -j | python3 -c 'import json,sys; r=[x for x in json.load(sys.stdin)["runtimes"] if x["platform"]=="iOS" and x["isAvailable"]]; print(r[0]["identifier"])')}
udid=$(xcrun simctl create "oneapp-drive-$$" "iPhone 17" "$rt")
echo "device $udid ($rt)"
cleanup() { xcrun simctl shutdown "$udid" 2>/dev/null || true; xcrun simctl delete "$udid" && echo "deleted $udid"; }
trap cleanup EXIT
xcrun simctl boot "$udid"; xcrun simctl bootstatus "$udid" -b > /dev/null
dotnet build "$root/src/OneApp.Cli" -c Debug -v q -clp:NoSummary -o "$W/cli" > "$W/cli.log" 2>&1 || { tail -20 "$W/cli.log"; exit 1; }
dotnet "$W/cli/oneapp.dll" run "$root/samples/RawControls" --ios --simulator "$udid" > "$W/run.log" 2>&1 || { tail -20 "$W/run.log"; exit 1; }
xcodebuild build-for-testing -project "$root/tools/ios-drive/Drive.xcodeproj" -scheme DriveUITests -destination "id=$udid" -derivedDataPath "$W/dd" CODE_SIGN_IDENTITY=- CODE_SIGNING_REQUIRED=NO > "$W/build-tests.log" 2>&1 || { tail -20 "$W/build-tests.log"; exit 1; }
# Is the app still alive while the runner waits? (the Simulator's processes show in the host's process list)
( while sleep 30; do echo "  alive at +$((SECONDS))s: $(pgrep -f RawControls | wc -l | tr -d ' ') process(es)"; done ) & POLL=$!
trap 'kill $POLL 2>/dev/null || true; cleanup' EXIT
t0=$(python3 -c 'import time; print(time.time())')
TEST_RUNNER_ONEAPP_DRIVE_APP=dev.recursiveai.oneapp.rawcontrols TEST_RUNNER_ONEAPP_DRIVE="${DRIVE:-wait 1}" \
  xcodebuild test-without-building -project "$root/tools/ios-drive/Drive.xcodeproj" -scheme DriveUITests -destination "id=$udid" -derivedDataPath "$W/dd" \
  -only-testing:DriveUITests/DriveTests/testScript ${XCFLAGS:-} -resultBundlePath "$W/result.xcresult" 2>&1 | python3 -u -c '
import sys,time
t0=float(sys.argv[1])
for l in sys.stdin: print("%6.1fs %s" % (time.time()-t0, l.rstrip()[:200]))' "$t0" | tail -${TAILN:-40}
