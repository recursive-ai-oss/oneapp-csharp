# Memory of one app in one mode, read through the harness's `memory` verb and /proc. Run from the repository root after build.sh.
#   measure.sh <artifacts dir> <label> <dash|hello> <headless|gpu|cpu> [rows]
# gpu and cpu open a real window in a nested KWin of their own (own bus, runtime dir and socket); headless needs no window system.
# Prints, at each step (start, after use, after idle), resident size, its anonymous/file split, the managed heap and the largest mappings.
set -u
. "$(dirname "$0")/../safe-session.sh"
ART=$1; LABEL=$2; APP=$3; MODE=$4; ROWS=${5:-50000}
export PATH=~/dotnet10:$PATH DOTNET_ROOT=~/dotnet10 DOTNET_CLI_TELEMETRY_OPTOUT=1
OUT=$PWD/out/$LABEL; mkdir -p $OUT; N=$(mktemp -d /tmp/dfp.XXXXXX); mkdir -p $N/run $N/home $N/config $N/data $N/state $N/cache; chmod 700 $N/run
cat > $N/inner.sh <<'IN'
set -u
CLI="dotnet $ART/bin/OneApp.Cli/debug/oneapp.dll"
INFO=$OUT/h.info; rm -f $INFO
o() { timeout 60 $CLI "$@" --app $INFO 2>&1 | cut -c1-600; }
if [ "$MODE" != headless ]; then
  kwin_wayland --virtual --socket dfpk --width 1280 --height 800 --no-lockscreen > $OUT/kwin.log 2>&1 & KW=$!
  for i in $(seq 1 100); do [ -S $XDG_RUNTIME_DIR/dfpk ] && break; sleep 0.1; done
  export WAYLAND_DISPLAY=dfpk
  [ "$MODE" = cpu ] && export ONEAPP_PRESENTER=cpu
  # The app picks the best GPU's driver itself; FORCEICD=1 pins the loader to one driver file as a tool setting instead (which turns that choice off).
  [ -n "${FORCEICD:-}" ] && export VK_ICD_FILENAMES=$FORCEICD
else
  export ONEAPP_BACKEND=headless
fi
export ONEAPP_HARNESS=unix:$N/h.sock ONEAPP_HARNESS_INFO=$INFO
[ -n "${RTENV:-}" ] && export $RTENV
if [ "$APP" = dash ]; then
  ROWS=$ROWS dotnet $ART/bin/DashFootprint/debug/DashFootprint.dll > $OUT/app.log 2>&1 & AP=$!
else
  PAGE=hello dotnet $ART/bin/Footprint/debug/Footprint.dll > $OUT/app.log 2>&1 & AP=$!
fi
for i in $(seq 1 120); do $CLI query body --app $INFO >/dev/null 2>&1 && break; sleep 0.5; done
snap() {
  j=$(o call memory "{\"collect\":${2:-false}}"); mb() { echo $j | sed -n "s/.*\"$1\":\([0-9]*\).*/\1/p" | awk '{printf "%d", $1/1048576}'; }
  gpu=$(awk '/^[0-9a-f]+-[0-9a-f]+ /{n=$6} /^Rss:/{if(n=="/dev/nvidiactl")r+=$2} END{printf "%d", r/1024}' /proc/$AP/smaps)
  echo "== $1 pid=$AP rss=$(mb rssBytes)MB anon=$(mb anonBytes)MB file=$(mb fileBytes)MB managedLive=$(mb allocatedBytes)MB managedCommitted=$(mb committedBytes)MB gpuDriverMap=${gpu}MB"
  [ -n "${TOP:-}" ] && awk '/^[0-9a-f]+-[0-9a-f]+ /{n=($6==""?"[anon]":$6)} /^Rss:/{r[n]+=$2} END{for(k in r) printf "%8d KB  %s\n", r[k], k}' /proc/$AP/smaps | sort -rn | head -${TOP}
}
sleep 3; snap start
if [ -n "${RESIZES:-}" ]; then for sz in $RESIZES; do o call resize "{\"width\":${sz%x*},\"height\":${sz#*x}}" >/dev/null; sleep 1; snap "resize-$sz" | head -3; done; fi
[ -n "${EXTRA:-}" ] && cp /proc/$AP/maps $OUT/maps-start.txt
if [ "$APP" = dash ]; then
  o click '#search' >/dev/null; o type 'Customer 7' >/dev/null; o type '' >/dev/null
  o call window_state '{"state":"maximized"}' >/dev/null; sleep 1
  for i in 1 2 3 4 5 6; do o call wheel '{"selector":"[role=grid]","dy":2000}' >/dev/null; done
else
  o click '#f' >/dev/null; [ -n "${STEPS:-}" ] && snap click | head -3
  o type 'abc' >/dev/null; [ -n "${STEPS:-}" ] && snap type | head -3
  o call window_state '{"state":"maximized"}' >/dev/null; sleep 1; [ -n "${STEPS:-}" ] && snap maximized | head -3
fi
snap after-use
sleep 12; snap after-idle-12s
snap after-idle-forced-collect true
o capture --out $OUT/use.png >/dev/null; snap after-capture
f0=$(o status | sed -n 's/.*"presentedFrames":\([0-9]*\).*/\1/p'); c0=$(awk '{print $14+$15}' /proc/$AP/stat); sleep 10; f1=$(o status | sed -n 's/.*"presentedFrames":\([0-9]*\).*/\1/p'); echo "idle cpu ticks/10s: $(( $(awk '{print $14+$15}' /proc/$AP/stat)-c0 )) frames drawn: $((f1-f0))"
kill $AP; [ -n "${KW:-}" ] && { sleep 1; kill $KW; }; true
IN
env -i PATH=/usr/local/bin:/usr/bin:/bin:$HOME/dotnet10 LANG=C.UTF-8 HOME=$N/home TMPDIR=$N/run XDG_DATA_DIRS=/usr/local/share:/usr/share XDG_CONFIG_DIRS=/etc/xdg \
  XDG_RUNTIME_DIR=$N/run XDG_CONFIG_HOME=$N/config XDG_DATA_HOME=$N/data XDG_STATE_HOME=$N/state XDG_CACHE_HOME=$N/cache \
  XDG_CURRENT_DESKTOP=KDE XDG_SESSION_TYPE=wayland DOTNET_ROOT=$HOME/dotnet10 KWIN_WAYLAND_NO_PERMISSION_CHECKS=1 \
  ART=$ART OUT=$OUT N=$N MODE=$MODE APP=$APP ROWS=$ROWS TOP=${TOP:-} SPELL=${SPELL:-} RTENV="${RTENV:-}" RESIZES="${RESIZES:-}" STEPS="${STEPS:-}" FORCEICD=${FORCEICD:-} dbus-run-session -- bash $N/inner.sh 2>&1 | grep -E '^(==|  *[0-9]+ KB|idle)'
tail -3 $OUT/app.log >&2
session_dir_remove "$N"
