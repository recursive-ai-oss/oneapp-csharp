#!/bin/sh
# Real pointer input into a window of a nested KWin session of its own: starts the Contacts sample (the GPU presenter unless CPU=1) with
# more than 200 rows built, finds the page's origin with tools/linux-input.py and clicks a button by selector with the compositor's pointer.
#   tools/real-pointer-check.sh <build output folder holding Contacts and cli/oneapp.dll> <out folder>
# Needs kwin_wayland, dbus-run-session and python3; nothing here touches another desktop.
set -eu
BIN=$1; OUT=$2
HERE=$(cd "$(dirname "$0")" && pwd)
. "$HERE/safe-session.sh"
mkdir -p "$OUT"
N=$(mktemp -d /tmp/rpc.XXXXXX); mkdir -p $N/run $N/home $N/config $N/data $N/state $N/cache; chmod 700 $N/run
cat > $N/inner.sh <<'IN'
set -u
PY=/usr/bin/python3
IN_PY="$PY $HERE/linux-input.py"
ONEAPP="dotnet $CLI"
$PY $HERE/linux-input.py grant
command -v kbuildsycoca6 > /dev/null && kbuildsycoca6 --noincremental > $OUT/sycoca.log 2>&1 || true
kwin_wayland --virtual --socket rpcw --width 1100 --height 800 --no-lockscreen > $OUT/kwin.log 2>&1 & KW=$!
i=0; while [ ! -S $XDG_RUNTIME_DIR/rpcw ] && [ $i -lt 100 ]; do sleep 0.1; i=$((i+1)); done
export WAYLAND_DISPLAY=rpcw
n=0; until $PY $HERE/linux-input.py offered; do n=$((n+1)); [ $n -lt 6 ] || { echo "fake input is not offered"; kill $KW; exit 1; }; kbuildsycoca6 > /dev/null 2>&1 || true; sleep 1.5; done
INFO=$N/info.json
export ONEAPP_HARNESS=unix:$N/h.sock ONEAPP_HARNESS_INFO=$INFO
ARGS="--rows 400 --mode plain"; [ "${CPU:-0}" = 1 ] && ARGS="$ARGS --cpu"
$BIN/Contacts $ARGS > $OUT/app.log 2>&1 & APP=$!
i=0; while [ ! -s $INFO ] && [ $i -lt 300 ]; do sleep 0.1; i=$((i+1)); done
[ -s $INFO ] || { echo "the app did not start"; tail -20 $OUT/app.log; kill $KW; exit 1; }
sleep 2
echo "elements on the page: $($ONEAPP query '*' --limit 0 --app $INFO | head -c 60)"
$ONEAPP capture --source raster --out $OUT/before.png --app $INFO > /dev/null || true
ONEAPP_INPUT_DEBUG=1 $IN_PY origin $INFO "$ONEAPP" 2> $OUT/origin.err || { tail -3 $OUT/origin.err; }
echo "origin: $(tail -1 $OUT/origin.err | head -c 100)"
# A pointer over a row far down the document: the first 200 elements in document order no longer hold it, which is where a probe that read them missed the page.
$ONEAPP click '#go-middle' --app $INFO > /dev/null || true
sleep 1
$IN_PY move 550 400
sleep 0.5
echo "pointer over a deep row: first 200 elements flag hovered $($ONEAPP query '*' --limit 200 --app $INFO | grep -o '"hovered":true' | wc -l) time(s); hovered query finds $($ONEAPP query '*' --hovered --limit 1 --app $INFO | head -c 40)"
$IN_PY click-on $INFO "$ONEAPP" "${SELECTOR:-button}" || true
sleep 1
$ONEAPP capture --source raster --out $OUT/after.png --app $INFO > /dev/null || true
$ONEAPP call quit --app $INFO > /dev/null 2>&1 || kill $APP 2>/dev/null || true
kill $KW 2>/dev/null || true
IN
env -i PATH=/usr/local/bin:/usr/bin:/bin:$HOME/dotnet10 LANG=C.UTF-8 HOME=$N/home TMPDIR=$N/run XDG_DATA_DIRS=/usr/local/share:/usr/share XDG_CONFIG_DIRS=/etc/xdg \
  XDG_RUNTIME_DIR=$N/run XDG_CONFIG_HOME=$N/config XDG_DATA_HOME=$N/data XDG_STATE_HOME=$N/state XDG_CACHE_HOME=$N/cache \
  XDG_CURRENT_DESKTOP=KDE XDG_SESSION_TYPE=wayland DOTNET_ROOT=$HOME/dotnet10 KWIN_WAYLAND_NO_PERMISSION_CHECKS=1 \
  ${VK_ICD_FILENAMES:+VK_ICD_FILENAMES=$VK_ICD_FILENAMES} HERE=$HERE BIN=$BIN CLI=$BIN/cli/oneapp.dll OUT=$OUT N=$N CPU=${CPU:-0} SELECTOR="${SELECTOR:-button}" \
  dbus-run-session -- sh $N/inner.sh
session_dir_remove "$N"
