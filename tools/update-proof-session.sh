#!/bin/sh
# The part of update-proof.sh that runs inside the nested session's own D-Bus.
set -eu
W=$WORK
oa() { dotnet "$W/cli/oneapp.dll" "$@" --app "$INFO"; }
ROOT=$ROOT
sock=oneapp-update-proof
PY=/usr/bin/python3
IN="$PY $ROOT/tools/linux-input.py"
ONEAPP="dotnet $W/cli/oneapp.dll"
# KWin hands its fake-input interface only to a program a desktop entry names; the entry cache is built before the compositor starts.
$PY "$ROOT/tools/linux-input.py" grant
command -v kbuildsycoca6 > /dev/null && kbuildsycoca6 --noincremental > "$W/logs/sycoca.log" 2>&1 || true
# KWin offers that interface by its desktop entry cache, which is not reliably built in a new session; this compositor is private to the script.
export KWIN_WAYLAND_NO_PERMISSION_CHECKS=1
kwin_wayland --virtual --socket $sock --width 1100 --height 700 --no-lockscreen > "$W/logs/kwin.log" 2>&1 &
KW=$!
trap 'kill $KW 2>/dev/null || true' EXIT
i=0; while [ ! -S "$XDG_RUNTIME_DIR/$sock" ] && [ $i -lt 100 ]; do sleep 0.1; i=$((i + 1)); done
[ -S "$XDG_RUNTIME_DIR/$sock" ] || { echo "no compositor socket"; cat "$W/logs/kwin.log"; exit 1; }
export WAYLAND_DISPLAY=$sock
# KWin 6 sometimes starts with its entry cache unusable; asking for a rebuild makes it re-read.
n=0; until $PY "$ROOT/tools/linux-input.py" offered; do n=$((n + 1)); [ $n -lt 6 ] || { echo "fake input is not offered"; exit 1; }; kbuildsycoca6 > /dev/null 2>&1 || true; sleep 1.5; done
echo "fake input offered after $n rebuild(s)"

click() { $IN click-on "$INFO" "$ONEAPP" "$1"; }

echo "== start the app through its installed desktop entry (gio launch)"
rm -f "$INFO"
export ONEAPP_HARNESS=unix:auto ONEAPP_HARNESS_INFO=$INFO APPIMAGE_EXTRACT_AND_RUN=1 UPDATABLE_AUTOCHECK=0
gio launch "$DESKTOP" > "$W/logs/app1.log" 2>&1 &
i=0; while [ ! -s "$INFO" ] && [ $i -lt 300 ]; do sleep 0.1; i=$((i + 1)); done
[ -s "$INFO" ] || { echo "the app did not start"; tail -20 "$W/logs/app1.log"; exit 1; }
oa wait "#version" --text "Version 1.0.0" --timeout 20000
oa capture --out "$W/captures/1-v1-start.png" > /dev/null
oa call update

echo "== real pointer: Check for updates"
click "#page .row button"
n=0; until oa call update | grep -q '"state":"available"'; do n=$((n + 1)); [ $n -lt 60 ] || { echo "no offer"; oa call update; exit 1; }; sleep 0.5; done
oa call update
oa wait "[data-slot=update-banner]" --timeout 10000
oa capture --out "$W/captures/2-available.png" > /dev/null

echo "== real pointer: Download"
click "[data-slot=update-banner] button"
n=0; until oa call update | grep -q '"state":"ready"'; do n=$((n + 1)); [ $n -lt 120 ] || { echo "not ready"; oa call update; exit 1; }; sleep 0.5; done
oa call update
oa wait "[data-slot=update-banner-title]" --contains "Restart to update" --timeout 10000
oa capture --out "$W/captures/3-ready.png" > /dev/null

echo "== real pointer: Restart"
oldpid=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["pid"])' "$INFO")
click "[data-slot=update-banner] button"
n=0; while kill -0 "$oldpid" 2>/dev/null && [ $n -lt 100 ]; do n=$((n + 1)); sleep 0.2; done
echo "old process $oldpid ended: $(kill -0 "$oldpid" 2>/dev/null && echo no || echo yes)"
sleep 1
i=0; until [ -s "$INFO" ] && newpid=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["pid"])' "$INFO") && [ "$newpid" != "$oldpid" ]; do i=$((i + 1)); [ $i -lt 300 ] || { echo "the new version did not start"; exit 1; }; sleep 0.2; done
echo "new process $newpid"
oa wait "#version" --text "Version 2.0.0" --timeout 30000
oa capture --out "$W/captures/4-v2-running.png" > /dev/null
oa call update
echo "installed file changed: $([ "$(sha256sum "$INSTALLED" | cut -d' ' -f1)" != "$BEFORE" ] && echo yes || echo NO)"
ls -l "$(dirname "$INSTALLED")"
oa call quit > /dev/null 2>&1 || kill "$newpid" 2>/dev/null || true
echo "PASS"
