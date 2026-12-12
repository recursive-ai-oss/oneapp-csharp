#!/bin/bash
# Installs samples/Share on the simulator (run setup.sh first for the tool and the touch runner, or let this build them) and drives the
# activity sheet with real touches: text with an address (dismissed by a tap above the sheet, then copied), and two files. Prints PASS/FAIL per expectation;
# screenshots go to $T/out/shots/<case>/.
set -u
. "$(dirname "$0")/env.sh"
BID=dev.recursiveai.oneapp.share
B_TEXT="92,134"; B_FILES="79,185"
fails=0
ok() { echo "PASS $1"; }
bad() { echo "FAIL $1"; fails=$((fails + 1)); }
data() { xcrun simctl get_app_container "$DEVICE" $BID data; }
lg() { grep 'share:' "$(data)/Documents/oneplatform-stdout.txt" 2> /dev/null | sed 's/.*share: //'; }
expect() { i=0; until lg | grep -q -- "$2"; do i=$((i + 1)); [ $i -gt "${3:-12}" ] && { bad "$1 (wanted: $2)"; lg | tail -4; return; }; sleep 1; done; ok "$1"; }
fresh() { xcrun simctl terminate "$DEVICE" $BID 2> /dev/null; rm -f "$(data)/Documents/oneplatform-stdout.txt"; xcrun simctl launch "$DEVICE" $BID > /dev/null; sleep 6; }
drive() { # name script
  mkdir -p "$T/out/shots/$1"
  export TEST_RUNNER_ONEAPP_DRIVE_SHOTS=$T/out/shots/$1 TEST_RUNNER_ONEAPP_DRIVE_APP=$BID TEST_RUNNER_ONEAPP_DRIVE="$2"
  xcodebuild test-without-building -project tools/ios-drive/Drive.xcodeproj -scheme DriveUITests -destination "platform=iOS Simulator,name=$DEVICE" -derivedDataPath "$T/dd" \
    -only-testing:DriveUITests/DriveTests/testScript > "$T/out/drive-$1.log" 2>&1 &
  xb=$!
  for i in $(seq 1 60); do grep -q "Tear Down\|TEST SUCCEEDED\|TEST FAILED" "$T/out/drive-$1.log" 2> /dev/null && break; sleep 2; done
  sleep 3; kill $xb 2> /dev/null; sleep 1; kill -9 $xb 2> /dev/null || true
  echo "drive $1: $(grep -c 'error:' "$T/out/drive-$1.log") errors"
}
xcrun simctl boot "$DEVICE" 2>&1 | head -1 || true
xcrun simctl bootstatus "$DEVICE" -b > /dev/null 2>&1
dotnet build src/OneApp.Cli/OneApp.Cli.csproj -c Release -m:4 -v q -clp:NoSummary > "$T/out/cli-build.log" 2>&1 || { tail -20 "$T/out/cli-build.log"; exit 1; }
[ -d "$T/dd" ] || xcodebuild build-for-testing -project tools/ios-drive/Drive.xcodeproj -scheme DriveUITests -destination "platform=iOS Simulator,name=$DEVICE" -derivedDataPath "$T/dd" CODE_SIGN_IDENTITY=- CODE_SIGNING_REQUIRED=NO > "$T/out/drive-build.log" 2>&1
xcrun simctl uninstall "$DEVICE" $BID 2> /dev/null
dotnet "$T/art/bin/OneApp.Cli/release/oneapp.dll" install samples/Share --ios --simulator "$DEVICE" --no-harness > "$T/out/install.json" 2> "$T/out/install.err" || { tail -20 "$T/out/install.err"; exit 1; }

echo "== text and an address: dismissed"; fresh; drive textclose "tap $B_TEXT; wait 3; shot sheet; tap 195,440; wait 2; shot after"
expect "a dismissed sheet is Cancelled" "share Cancelled"
echo "== text and an address: copied"; fresh; drive textcopy "tap $B_TEXT; wait 3; tapl Copy; wait 2; shot after"
expect "an activity that ran is Completed" "share Completed"
echo "== two files"; fresh; drive files "tap $B_FILES; wait 3; shot sheet; tap 195,440; wait 2; shot after"
expect "the files' sheet was dismissed" "share Cancelled"
echo "failed: $fails"
