#!/bin/bash
# Installs the AndroidHttp sample built three ways (off, all, list: see the sample's project file) on a running emulator and prints what each asked of
# the server that http-server.py runs on this machine (its output is in $SERVER_LOG). Build the APKs into $WORK/apk-off, apk-all and apk-list first.
. "$(dirname "$0")/env.sh"; . "$(dirname "$0")/lib.sh"
PK=dev.recursiveai.oneapp.androidhttp
a shell input keyevent KEYCODE_WAKEUP; a shell wm dismiss-keyguard
for v in off all list; do
  echo "== cleartext: $v"
  a uninstall $PK > /dev/null 2>&1
  a install -r -t "$WORK/apk-$v/AndroidHttp-0.1.0-android.apk" | tail -1
  a logcat -c
  a shell am start -n $PK/dev.oneplatform.OnePlatformActivity > /dev/null
  i=0; until a logcat -d -v brief | tr -d '\r' | grep -q 'net: done'; do i=$((i + 1)); [ $i -gt 60 ] && { echo "no result in 60 s"; break; }; sleep 1; done
  a logcat -d -v brief | tr -d '\r' | sed -n 's/.*net: /net: /p'
  shot "http-$v"
  a shell am force-stop $PK
done
echo "== server saw"; cat "${SERVER_LOG:-/dev/null}" 2> /dev/null
