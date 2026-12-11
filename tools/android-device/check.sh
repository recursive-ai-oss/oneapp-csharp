#!/bin/bash
# Drives samples/Pickers on a running emulator through the camera, position, "confirm it's you", persisted-grant and cold-start notification cases.
# Usage: check.sh SECTION...   (camera position confirm persist cold all). Prints PASS/FAIL per expectation, keeps screenshots in $OUT.
. "$(dirname "$0")/env.sh"; . "$(dirname "$0")/lib.sh"
APK=${APK:-$WORK/apk/Pickers-0.1.0-android.apk}
fails=0
ok() { echo "PASS $1"; }
bad() { echo "FAIL $1"; fails=$((fails + 1)); }
expect() { wl "$2" "${3:-30}" > /dev/null && ok "$1" || { bad "$1 (wanted: $2)"; lg | tail -5; }; }
reinstall() { a uninstall $PK > /dev/null 2>&1; a install -r -t "$APK" | tail -1; }
# Page coordinates in screen pixels of a 1080x2400 screen.
OPEN_KEEP="190 590"; FORGET="455 590"; PHOTO="130 724"; VIDEO="325 724"; POSITION="540 724"; WATCH="133 858"; CONFIRM="350 858"; CAMERA_INPUT="345 966"; NOTIFY="518 457"
tap() { a shell input tap $1 $2; sleep 2; }
goto() { ui wait "Show roots" 30 > /dev/null && ui tap "Show roots" > /dev/null; sleep 1; ui tapx sdk_gphone64_x86_64 > /dev/null; sleep 2; ui tapx Documents > /dev/null; sleep 2; for d in "$@"; do ui tapx "$d" > /dev/null; sleep 2; done; }
leftovers() { a shell ls /sdcard/Pictures/OnePlatform /sdcard/Movies/OnePlatform 2> /dev/null | tr -d '\r' | grep -c 'capture' ; }
# The system's table of URI permissions: a persisted one stays (persisted=0x1..0x3) after the app is stopped, until it is released.
grants() { a shell dumpsys activity permissions 2> /dev/null | tr -d '\r' | awk -v p="$PK" '/targetPkg=/ { hit = index($0, "targetPkg=" p) > 0 } hit && /persisted=0x[1-3]/ { n++ } END { print n + 0 }'; }
take_photo() { ui wait Shutter 40 > /dev/null; sleep 6; shot "$1-camera"; ui tapid shutter_button > /dev/null; sleep 4; shot "$1-review"; ui tapid done_button > /dev/null; }

a shell input keyevent KEYCODE_WAKEUP; a shell wm dismiss-keyguard
a shell mkdir -p /sdcard/Documents/pk
for f in a.txt b.txt; do printf 'hello %s\n' "$f" | a shell "cat > /sdcard/Documents/pk/$f"; done

S="$*"; : "${S:=all}"
sections() { for s in $S; do [ "$s" = all ] || [ "$s" = "$1" ] && return 0; done; return 1; }

if sections camera; then
  echo "== camera: permission refused"; reinstall; fresh; tap $PHOTO; ui wait "take pictures" 20 > /dev/null; shot camera-prompt; ui tapid permission_deny_button > /dev/null
  expect "a refused camera is typed" "capture denied"
  echo "== camera: photo (the emulator's virtual scene)"; reinstall; fresh; tap $PHOTO; ui wait "take pictures" 20 > /dev/null; ui tapid permission_allow_foreground_only_button > /dev/null
  take_photo photo
  expect "a photo with name, size and type" "capture capture-.*length=[1-9][0-9]* type=image/jpeg head=FFD8FFE"
  shot photo-after
  [ "$(leftovers)" = 0 ] && ok "the picture is deleted when the item is disposed" || bad "the picture is still in the library"
  echo "== camera: a file input with capture"; fresh; tap $CAMERA_INPUT; take_photo input
  expect "the input got the capture" "input in-cam files=1"
  expect "with a jpeg" "capture-.*type=image/jpeg"
  shot input-after
fi

if sections position; then
  echo "== position: refused, then simulated fixes"; reinstall; fresh; tap $POSITION; ui wait "location" 20 > /dev/null; shot location-prompt; ui tapid permission_deny_button > /dev/null
  expect "a refused location is the permission-denied code" "position error PermissionDenied"
  reinstall; emu geo fix 13.4050 52.5200 34 > /dev/null; fresh; tap $POSITION; ui wait "location" 20 > /dev/null; ui tapid permission_allow_foreground_only_button > /dev/null; sleep 2
  emu geo fix 13.4060 52.5210 40 > /dev/null
  expect "the simulated position" "position lat=52.521 lon=13.406"
  shot position-result
  tap $WATCH; expect "a watch starts" "watch started"; sleep 3
  emu geo fix 2.3600 48.8600 36 > /dev/null
  expect "a watch follows the next fix" "watch position lat=48.86 lon=2.36" 40
  emu geo fix -74.006 40.7128 10 > /dev/null
  expect "and the one after" "watch position lat=40.7128 lon=-74.006" 40
  shot watch-result
  tap $WATCH; expect "the watch stops" "watch stopped"
fi

if sections confirm; then
  echo "== confirm it's you"; fresh; tap $CONFIRM; sleep 3
  expect "no fingerprint enrolled" "confirm NotEnrolled"
  a shell locksettings set-pin 1234 > /dev/null
  a shell am start -a android.settings.FINGERPRINT_ENROLL > /dev/null; sleep 4
  a shell input text 1234; a shell input keyevent 66; sleep 3
  ui tap More > /dev/null; sleep 2; ui tap "I AGREE" > /dev/null; sleep 3
  for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14; do emu finger touch 1 > /dev/null; sleep 1; done
  sleep 2; ui tap DONE > /dev/null
  fresh; tap $CONFIRM; sleep 4; ui has "Touch the fingerprint sensor" && ok "the prompt shows the system's text" || bad "no biometric prompt"
  ui has "Confirm it is you" && ok "with the reason" || bad "the prompt lacks the reason"; shot confirm-prompt
  emu finger touch 1 > /dev/null; expect "the enrolled finger confirms" "confirm Success" 20
  shot confirm-success
  fresh; tap $CONFIRM; sleep 4; for i in 1 2 3 4 5 6 7 8 9 10; do emu finger touch 9 > /dev/null; sleep 2; done
  expect "wrong fingers lock the sensor" "confirm LockedOut" 20
  fresh; tap $CONFIRM; sleep 4; a shell input keyevent KEYCODE_BACK; sleep 1; ui has "Touch the fingerprint sensor" && a shell input keyevent KEYCODE_BACK
  a shell locksettings clear --old 1234 > /dev/null 2>&1
fi

if sections persist; then
  echo "== persisted grant: kept across a restart, then given back"
  reinstall; fresh; tap $OPEN_KEEP; goto pk; ui tapx a.txt > /dev/null
  expect "the pick is kept" "kept a.txt uri=content" 20
  a shell am force-stop $PK; sleep 2
  [ "$(grants)" -ge 1 ] && ok "the grant outlives the process" || { bad "no persisted grant after a force-stop"; a shell dumpsys activity permissions | head -20; }
  fresh; tap $OPEN_KEEP; goto pk; ui tapx a.txt > /dev/null; wl "kept a.txt" 20 > /dev/null; tap $FORGET
  expect "ForgetAsync runs" "forgot a.txt" 20
  a shell am force-stop $PK; sleep 2
  [ "$(grants)" -eq 0 ] && ok "ForgetAsync gave the grant back" || bad "the grant is still held after ForgetAsync"
fi

if sections cold; then
  echo "== notification tapped after the process died (cold start)"
  reinstall; fresh; tap $NOTIFY; ui wait "notifications" 20 > /dev/null; ui tapx Allow > /dev/null
  expect "the notification is shown" "notification shown" 20
  a shell input keyevent KEYCODE_HOME; sleep 2; a shell am kill $PK; sleep 2
  a logcat -c; a shell cmd statusbar expand-notifications; sleep 2; shot cold-shade; ui tap "Tap me or a button" > /dev/null; sleep 8
  expect "a tap that starts the app is delivered" "action pickers-1" 20
  shot cold-after
  a shell cmd statusbar collapse
fi

a logcat -d -v brief > "$OUT/logcat.txt"
grep -E 'Fatal signal' "$OUT/logcat.txt" && bad "the app crashed"
lg > "$OUT/pickers-log.txt"
[ $fails -eq 0 ] && echo "all ok" || { echo "$fails failed"; exit 1; }
