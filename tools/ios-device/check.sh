#!/bin/bash
# Drives samples/Pickers on the simulator with real touches (tools/ios-drive) and reads what the app printed. Sections: pickers camera position confirm notify.
# Coordinates are points in the app's window (iPhone 17, portrait); the page's buttons have no accessibility labels the runner can tap by.
. "$(dirname "$0")/env.sh"
S="$*"; : "${S:=pickers camera position confirm notify}"
fails=0
ok() { echo "PASS $1"; }
bad() { echo "FAIL $1"; fails=$((fails + 1)); }
sections() { for s in $S; do [ "$s" = "$1" ] && return 0; done; return 1; }
data() { xcrun simctl get_app_container "$DEVICE" $BID data; }
lg() { grep 'pickers:' "$(data)/Documents/oneplatform-stdout.txt" 2> /dev/null | sed 's/.*pickers: //'; }
expect() { i=0; until lg | grep -q -- "$2"; do i=$((i + 1)); [ $i -gt "${3:-10}" ] && { bad "$1 (wanted: $2)"; lg | tail -4; return; }; sleep 1; done; ok "$1"; }
fresh() { xcrun simctl terminate "$DEVICE" $BID 2> /dev/null; rm -f "$(data)/Documents/oneplatform-stdout.txt"; xcrun simctl launch "$DEVICE" $BID > /dev/null; sleep 6; }
drive() { # name script
  mkdir -p "$T/out/shots/$1"
  export TEST_RUNNER_ONEAPP_DRIVE_SHOTS=$T/out/shots/$1 TEST_RUNNER_ONEAPP_DRIVE_APP=$BID TEST_RUNNER_ONEAPP_DRIVE="$2"
  xcodebuild test-without-building -project tools/ios-drive/Drive.xcodeproj -scheme DriveUITests -destination "platform=iOS Simulator,name=$DEVICE" -derivedDataPath "$T/dd" \
    -only-testing:DriveUITests/DriveTests/testScript > "$T/out/drive-$1.log" 2>&1 &
  xb=$!
  # xcodebuild can sit after the test's tear-down for minutes, so it is stopped once the case has ended.
  for i in $(seq 1 60); do grep -q "Tear Down\|TEST SUCCEEDED\|TEST FAILED" "$T/out/drive-$1.log" 2> /dev/null && break; sleep 2; done
  sleep 3; kill $xb 2> /dev/null; sleep 1; kill -9 $xb 2> /dev/null || true
  echo "drive $1: $(grep -c 'error:' "$T/out/drive-$1.log") errors"
}
# Buttons, in points: filled in from the first screenshot.
B_OPEN_ONE=${B_OPEN_ONE:-"63,123"}
. "$(dirname "$0")/points.sh" 2> /dev/null
# The Files app's "On My iPhone" is one of the simulator's File Provider Storage folders; put the files in each, as the picker lists whichever it shows.
UD=$(xcrun simctl list devices | grep -F "$DEVICE (" | head -1 | sed 's/.*(\([0-9A-F-]\{36\}\)).*/\1/')
find "$HOME/Library/Developer/CoreSimulator/Devices/$UD/data/Containers/Shared/AppGroup" -maxdepth 2 -name "File Provider Storage" 2> /dev/null | while read -r FP; do
  mkdir -p "$FP/pk/pickme"; for f in a.txt b.txt pickme/x.txt pickme/y.txt; do printf 'hello %s\n' "${f##*/}" > "$FP/pk/$f"; done
done
BROWSE="tapl Browse; wait 1; tapl On_My_iPhone; wait 1; tapl pk; wait 2"

if sections shot; then fresh; drive shot "wait 1; shot launch"; fi

if sections pickers; then
  echo "== open one"; fresh; drive open1 "tap $B_OPEN_ONE; wait 3; shot picker; $BROWSE; shot pk; item a.txt; wait 3; shot result"
  expect "opened a.txt" "file a.txt length=12"
  echo "== the picker's Cancel button"; fresh; drive cancel "tap $B_OPEN_ONE; wait 3; tapl Cancel; wait 3; shot after"
  expect "cancel gives an empty pick" "picked 0"
  echo "== several"; fresh; drive many "tap $B_OPEN_MANY; wait 3; $BROWSE; item a.txt; item b.txt; shot sel; tapl Open; wait 3; shot result"
  expect "picked two" "picked 2"
  echo "== save and read back"; fresh; drive save "tap $B_SAVE; wait 3; $BROWSE; shot save; tapl Save; wait 3; shot result"
  expect "saved and read back" "readback=saved by pickers"
  echo "== folder"; fresh; drive folder "tap $B_FOLDER; wait 3; $BROWSE; item pickme; tapl Open; wait 3; shot result"
  expect "folder entries" "entry x.txt length=12"
  echo "== input type=file"; fresh; drive input "tap $B_IN_ONE; wait 3; $BROWSE; item a.txt; wait 3; shot result"
  expect "the input has the file" "input in-one files=1"
fi

if sections camera; then
  echo "== camera: a simulator has none"; fresh; drive cam "tap $B_PHOTO; wait 3; alert Allow; alert OK; wait 2; shot result"
  expect "typed: no camera" "capture failed DeviceUnavailableException"
  echo "== a capture input falls back to the picker"; fresh; drive camin "tap $B_IN_CAM; wait 3; alert Allow; alert OK; wait 3; shot result"
fi

if sections position; then
  echo "== position: refused, then simulated"; xcrun simctl privacy "$DEVICE" reset all $BID 2> /dev/null; fresh
  drive posdeny "tap $B_POSITION; wait 3; alert Don; wait 3; shot result"
  expect "a refused location" "position error PermissionDenied"
  xcrun simctl privacy "$DEVICE" reset all $BID 2> /dev/null; xcrun simctl location "$DEVICE" set 52.52,13.405 2> /dev/null; fresh
  drive posallow "tap $B_POSITION; wait 3; alert Allow_While; wait 4; shot result"
  expect "a position" "position lat=52.52 lon=13.405"
  drive watch "tap $B_WATCH; wait 2"; xcrun simctl location "$DEVICE" set 48.8566,2.3522; sleep 4; xcrun simctl location "$DEVICE" set 40.7128,-74.006; sleep 4
  expect "a watch follows" "watch position lat=48.8566 lon=2.3522"
  expect "and the next" "watch position lat=40.7128 lon=-74.006"
  drive watch2 "shot watch; tap $B_WATCH; wait 1"; xcrun simctl location "$DEVICE" clear 2> /dev/null
fi

if sections confirm; then
  echo "== confirm it's you"; xcrun simctl privacy "$DEVICE" reset all $BID 2> /dev/null; xcrun simctl spawn "$DEVICE" notifyutil -s com.apple.BiometricKit.enrollmentChanged 0 -p com.apple.BiometricKit.enrollmentChanged > /dev/null 2>&1; fresh
  drive bioin "tap $B_CONFIRM; wait 3; shot result"
  expect "not enrolled" "confirm NotEnrolled"
  xcrun simctl spawn "$DEVICE" notifyutil -s com.apple.BiometricKit.enrollmentChanged 1 > /dev/null 2>&1; xcrun simctl spawn "$DEVICE" notifyutil -p com.apple.BiometricKit.enrollmentChanged > /dev/null 2>&1
  fresh; drive bio "tap $B_CONFIRM; wait 2; alert Don; wait 2"; xcrun simctl spawn "$DEVICE" notifyutil -p com.apple.BiometricKit_Sim.fingerTouch.match > /dev/null 2>&1; xcrun simctl spawn "$DEVICE" notifyutil -p com.apple.BiometricKit_Sim.pearl.match > /dev/null 2>&1
  expect "the enrolled face confirms" "confirm Success" 15
fi

if sections notify; then
  echo "== notification: refused, then allowed, tapped and its button"; xcrun simctl uninstall "$DEVICE" $BID; $ONEAPP install samples/Pickers --ios --simulator "$DEVICE" --no-harness > /dev/null 2>&1; fresh
  drive nd "tap $B_NOTIFY; alert Don; wait 3; shot result"
  expect "a refused permission is typed" "notify failed NotificationPermissionException"
  xcrun simctl uninstall "$DEVICE" $BID; $ONEAPP install samples/Pickers --ios --simulator "$DEVICE" --no-harness > /dev/null 2>&1; fresh
  drive na "tap $B_NOTIFY; alert Allow; wait 3; home; wait 2; shot banner; activate"
  expect "the notification is shown" "notification shown"
fi
echo "failed: $fails"
