#!/bin/bash
# Drives samples/Notes on a running emulator: the package's intent filters make the system offer the app for its file type, a VIEW intent with a content address
# (no component named: the system picks the app from the manifest) shows the note, a second one reaches the running app, and a share (SEND) shows a third.
# Usage: documents-check.sh    (build the APK first: build-notes.sh; the emulator runs from emulator.sh in its own job)
. "$(dirname "$0")/env.sh"; . "$(dirname "$0")/lib.sh"
PK=dev.oneapp.notes
APK=${APK:-$(ls "$WORK"/apk/*.apk | head -1)}
MIME=application/x-oneapp-note
fails=0
ok() { echo "PASS $1"; }
bad() { echo "FAIL $1"; fails=$((fails + 1)); }

a shell input keyevent KEYCODE_WAKEUP; a shell wm dismiss-keyguard
a uninstall $PK > /dev/null 2>&1
a install -r -t "$APK" | tail -1

# A content address for a file, as a sending app would give: the file goes into the shared Download folder and the media store indexes it.
address() {
  printf '%s\n' "$2" > "$WORK/$1"
  a push "$WORK/$1" "/sdcard/Download/$1" > /dev/null
  a shell am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d "file:///sdcard/Download/$1" > /dev/null
  local id= i=0
  while [ -z "$id" ] && [ $i -lt 20 ]; do
    id=$(a shell "content query --uri content://media/external/file --projection _id --where \"_display_name='$1'\"" | tr -d '\r' | sed -n 's/.*_id=\([0-9]*\).*/\1/p' | head -1)
    i=$((i + 1)); [ -z "$id" ] && sleep 1
  done
  echo "content://media/external/file/$id"
}

echo "== what the system offers for a note"
offered=$(a shell cmd package query-activities --brief -a android.intent.action.VIEW -d content://media/external/file/1 -t $MIME | tr -d '\r')
echo "$offered" | head -5
echo "$offered" | grep -q "$PK" && ok "VIEW of $MIME resolves to $PK" || bad "the app is not offered for VIEW"
sendOffered=$(a shell cmd package query-activities --brief -a android.intent.action.SEND -t $MIME | tr -d '\r')
echo "$sendOffered" | grep -q "$PK" && ok "SEND of $MIME resolves to $PK" || bad "the app is not offered for SEND"
other=$(a shell cmd package query-activities --brief -a android.intent.action.VIEW -d content://media/external/file/1 -t image/png | tr -d '\r')
echo "$other" | grep -q "$PK" && bad "the app is offered for images" || ok "the app is not offered for other types"

one=$(address one.note "first note"); two=$(address two.note "second note"); three=$(address three.note "third note")
echo "addresses: $one $two $three"

echo "== cold start: VIEW intent with a content address"
a logcat -c
a shell am force-stop $PK
a shell am start -W --grant-read-uri-permission -a android.intent.action.VIEW -d "$one" -t $MIME | tr -d '\r' | head -4
ui wait "first note" 30 > /dev/null && ok "the note is on screen" || bad "the first note did not show"
shot view-cold

echo "== second VIEW while the app runs"
a shell am start --grant-read-uri-permission -a android.intent.action.VIEW -d "$two" -t $MIME > /dev/null
ui wait "second note" 30 > /dev/null && ok "the second note reached the running app" || bad "the second note did not show"
shot view-running
echo "app processes: $(a shell pidof $PK | tr -d '\r')"

echo "== share (SEND with a stream)"
a shell am start --grant-read-uri-permission -a android.intent.action.SEND -t $MIME --eu android.intent.extra.STREAM "$three" > /dev/null
# The system lists the apps that take it; the person picks this one.
shot send-chooser
ui wait "OneApp Notes" 20 > /dev/null && ui tap "OneApp Notes" > /dev/null && sleep 1 && ui tap "Just once" > /dev/null
ui wait "third note" 30 > /dev/null && ok "the shared note shows" || bad "the shared note did not show"
ui wait "3 notes opened." 5 > /dev/null && ok "three notes in all" || bad "count is not 3"
shot send

a shell am force-stop $PK
a uninstall $PK | tail -1
a shell rm -f /sdcard/Download/one.note /sdcard/Download/two.note /sdcard/Download/three.note
echo "failures: $fails"
exit $fails
