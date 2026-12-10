#!/bin/sh
# Drives the SignIn sample on an emulator against the stand-in password manager the way a person would: tap the email field, see the manager's
# suggestion, tap it, check the page took both fields, edit them, press Enter to sign in, and accept the system's offer to save.
# Needs the sample's APK (oneapp package samples/SignIn --format apk --debug-key --abi x86_64) and testautofill.apk (build-autofill-service.sh).
#   ANDROID_HOME  SDK   APK  sample APK   SERVICE_APK  testautofill.apk   OUT  folder for screenshots and results.txt
#   SERIAL  default emulator-5594   EMAIL_XY / PASS_XY / SIGNIN_XY  where to tap, in screen pixels (default from a 1080x2400 screen)
set -u
ANDROID_HOME=${ANDROID_HOME:?set ANDROID_HOME}
APK=${APK:?set APK}
SERVICE_APK=${SERVICE_APK:?set SERVICE_APK}
OUT=${OUT:-$PWD/captures}
serial=${SERIAL:-emulator-5594}
email_xy=${EMAIL_XY:-"540 350"}
pass_xy=${PASS_XY:-"540 585"}
signin_xy=${SIGNIN_XY:-"540 780"}
pkg=dev.example.signin
svc=dev.oneplatform.testautofill
mkdir -p "$OUT"
: > "$OUT/results.txt"
failed=0
adb() { timeout 60 "$ANDROID_HOME/platform-tools/adb" -s "$serial" "$@"; }
svclog() { adb logcat -d -v brief -s testautofill:I | tr -d '\r'; }
shot() { adb exec-out screencap -p > "$OUT/$1.png"; }
say() { echo "$*" | tee -a "$OUT/results.txt"; }
check() { name=$1; shift; if "$@"; then say "PASS $name"; else say "FAIL $name"; failed=1; fi; }
waitsvc() { i=0; while [ $i -lt "$2" ]; do svclog | grep -q -- "$1" && return 0; sleep 1; i=$((i + 1)); done; return 1; }
# The centre of the first on-screen node whose text contains $1, from a UI dump (the manager's suggestion and the system's save offer are views).
find_text() {
  adb shell uiautomator dump /sdcard/ui.xml >/dev/null 2>&1
  adb exec-out cat /sdcard/ui.xml | sed 's/<node /\n<node /g' | grep -i -- "$1" | head -1 | sed -n 's/.*bounds="\[\([0-9]*\),\([0-9]*\)\]\[\([0-9]*\),\([0-9]*\)\]".*/\1 \2 \3 \4/p' | awk '{printf "%d %d", ($1+$3)/2, ($2+$4)/2}'
}
tap_text() { c=$(find_text "$1"); [ -n "$c" ] || return 1; adb shell input tap $c; }

adb shell logcat -c
adb uninstall $pkg >/dev/null 2>&1
adb uninstall $svc >/dev/null 2>&1
adb install -r -t "$APK" > "$OUT/install.txt" 2>&1
adb install -r -t "$SERVICE_APK" >> "$OUT/install.txt" 2>&1
check "both APKs installed" [ "$(grep -c Success "$OUT/install.txt")" = 2 ]
# The stand-in is the autofill service of this emulator only; it is removed at the end.
adb shell settings put secure autofill_service "$svc/.TestAutofillService" >/dev/null
adb shell settings put secure immersive_mode_confirmations confirmed >/dev/null 2>&1
adb shell input keyevent KEYCODE_WAKEUP
adb shell wm dismiss-keyguard >/dev/null 2>&1
adb shell am start -W -n "$pkg/dev.oneplatform.OnePlatformActivity" > "$OUT/start.txt" 2>&1
sleep 12
shot 01-launched

adb shell input tap $email_xy
check "the manager was asked for the form" waitsvc 'fill request: usernames=1 passwords=1' 25
sleep 2
shot 02-suggestion
check "the suggestion is on screen" tap_text "tester"
sleep 5
shot 03-filled

# The system offers to save what the person changed, not a dataset it filled in unchanged: add one character to the email, then press Sign in.
adb shell input text x
sleep 1
shot 03b-typed
adb shell input tap $signin_xy
sleep 5
shot 04-after-signin
adb shell uiautomator dump /sdcard/ui.xml >/dev/null 2>&1; adb exec-out cat /sdcard/ui.xml | sed 's/<node /\n<node /g' | grep -o 'text="[^"]\+"' | head -20 > "$OUT/screen-texts.txt"
check "the system offered to save" tap_text 'text="\(Save\|Update\)"'
sleep 2
shot 05-after-save
check "the manager got the save request" waitsvc 'save request: fields with text=2 password fields with text=1' 25
svclog | grep testautofill | tee -a "$OUT/results.txt"

adb logcat -d -v time | tr -d '\r' > "$OUT/logcat-full.txt"
grep -E "oneplatform|oneapp|testautofill|AutofillManager|AutofillSession|AndroidRuntime| F DEBUG " "$OUT/logcat-full.txt" | tail -300 > "$OUT/logcat.txt"
adb shell settings delete secure autofill_service >/dev/null
adb uninstall $svc >/dev/null 2>&1
adb uninstall $pkg >/dev/null 2>&1
[ $failed = 0 ] && say "ALL PASS" || say "SOME FAILED"
exit $failed
