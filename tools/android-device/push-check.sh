#!/bin/bash
# Drives samples/Push on a running emulator that has Google Play services: the Firebase registration returns a token, and messages sent through
# the FCM HTTP API reach the app in front, away (the system shows them, a tap opens the app), after the process was killed, and data-only.
# Usage: push-check.sh      (APK, GS_SENDER, GS_APP_ID, GS_API_KEY, GS_PROJECT, FCM_SA_FILE, PUSH_APP_ID and SEND are read from the environment)
. "$(dirname "$0")/env.sh"; . "$(dirname "$0")/lib.sh"
PK=${PUSH_APP_ID:?set PUSH_APP_ID to the Firebase package name}
: "${APK:?set APK}" "${GS_SENDER:?}" "${GS_APP_ID:?}" "${GS_API_KEY:?}" "${GS_PROJECT:?}" "${SEND:?set SEND to a command taking: <token> <title|-> <body|-> [key=value ...]}"
fails=0
ok() { echo "PASS $1"; }
bad() { echo "FAIL $1"; fails=$((fails + 1)); }
pl() { a logcat -d -v brief | tr -d '\r' | sed -n 's/.*push: //p'; }
pwl() { i=0; until pl | grep -q -- "$1"; do i=$((i + 1)); [ $i -gt "${2:-30}" ] && return 1; sleep 1; done; return 0; }
expect() { pwl "$2" "${3:-30}" && ok "$1" || { bad "$1 (wanted: $2)"; pl | sed 's/Fcm [^ ]*/Fcm <token>/' | tail -5; }; }
act=$PK/dev.oneplatform.OnePlatformActivity
send() { $SEND "$token" "$@" | sed 's/id=[^ ]*/id=<id>/'; }
start() { a logcat -c; a shell "am start -W -n $act -e oneplatform.args '$*'" > /dev/null; }

a shell input keyevent KEYCODE_WAKEUP; a shell wm dismiss-keyguard
a uninstall "$PK" > /dev/null 2>&1
a install -r -t "$APK" | tail -1
a shell pm grant "$PK" android.permission.POST_NOTIFICATIONS > /dev/null 2>&1

echo "== registration through Firebase"
start --register --firebase "$GS_APP_ID" "$GS_API_KEY" "$GS_PROJECT" "$GS_SENDER"
i=0; until pl | grep -qE "^(registered|register failed)"; do i=$((i + 1)); [ $i -gt 90 ] && break; sleep 1; done
token=$(pl | sed -n 's/^registered Fcm //p' | head -1)
if [ -n "$token" ]; then ok "RegisterForPushAsync returned an FCM token (${#token} characters, starts ${token%"${token#????????}"})"; else bad "no token"; pl | tail -3; fi
shot register
expect "PushTokenChanged fired with it" "^token Fcm "

echo "== in front"
sleep 3; send Hello World room=blue
expect "a notification message reaches PushReceived" "received title=Hello body=World silent=False data=room=blue"
send - - job=sync
expect "a data-only message is silent" "received title=- body=- silent=True data=job=sync"
shot front

echo "== away: the system shows it, and the tap opens the app"
a shell input keyevent KEYCODE_HOME; sleep 3; a logcat -c
send Away Tap room=red
sleep 6; a shell cmd statusbar expand-notifications; sleep 4; shot away-shade
pl | grep -q "received.*Away" && bad "an away notification was handed to the app" || ok "not delivered to the app while away"
ui wait "Tap" 15 > /dev/null && ok "it is in the shade" || bad "not in the shade"
ui tapx "Tap" > /dev/null; sleep 5
expect "the tap raises PushOpened" "opened title=.* body=.* data=room=red"
shot away-after
a shell cmd statusbar collapse

echo "== cold start: the process is gone, the tap starts the app"
a shell input keyevent KEYCODE_HOME; sleep 2; a shell am kill "$PK"; sleep 2
a shell pidof "$PK" > /dev/null 2>&1 && bad "the app is still running" || ok "the process is gone"
a logcat -c
send Cold Start room=green
sleep 8; a shell cmd statusbar expand-notifications; sleep 3; shot cold-shade
ui wait "Start" 15 > /dev/null && ok "it is in the shade" || bad "not in the shade"
ui tapx "Start" > /dev/null; sleep 8
expect "the tap that started the app raises PushOpened" "opened title=.* body=.* data=room=green"
shot cold-after
a shell cmd statusbar collapse

a logcat -d -v brief > "$OUT/logcat.txt"
grep -E 'Fatal signal|FATAL EXCEPTION' "$OUT/logcat.txt" > /dev/null && bad "the app crashed"
[ $fails -eq 0 ] && echo "all ok" || { echo "$fails failed"; exit 1; }
