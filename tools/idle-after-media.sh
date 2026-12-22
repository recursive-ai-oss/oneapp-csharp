#!/bin/sh
# Idle cost of a window before media has played and after it was played and paused: starts samples/Media (a video and an audio file) in a nested compositor of its
# own, gives ALSA a null output so a sound device opens, and prints the process's CPU ticks (1/100 s) and wake-ups (voluntary context switches over all threads)
# over a quiet minute each time.
#   tools/idle-after-media.sh <samples/Media build folder> <cli folder> <clip.mp4> <sound.mp3> [seconds]
set -eu
. "$(dirname "$0")/safe-session.sh"
BIN=$1; CLI=$2; VIDEO=$3; AUDIO=$4; SECS=${5:-60}
N=$(mktemp -d /tmp/iam.XXXXXX); mkdir -p $N/run $N/home $N/config $N/data $N/state $N/cache; chmod 700 $N/run
printf 'pcm.!default { type null }\nctl.!default { type null }\n' > $N/home/.asoundrc
cat > $N/inner.sh <<'IN'
set -u
kwin_wayland --virtual --socket iamw --width 900 --height 700 --no-lockscreen > $N/kwin.log 2>&1 & KW=$!
i=0; while [ ! -S $XDG_RUNTIME_DIR/iamw ] && [ $i -lt 100 ]; do sleep 0.1; i=$((i+1)); done
export WAYLAND_DISPLAY=iamw ONEAPP_HARNESS=unix:$N/h.sock ONEAPP_HARNESS_INFO=$N/info.json
$BIN/media-demo $VIDEO $AUDIO > $N/app.log 2>&1 & APP=$!
i=0; while [ ! -s $N/info.json ] && [ $i -lt 300 ]; do sleep 0.1; i=$((i+1)); done
oa() { dotnet $CLI/oneapp.dll "$@" --app $N/info.json; }
sw() { for t in /proc/$APP/task/*; do echo "$(basename $t) $(awk '/^voluntary_ctxt_switches/{print $2}' $t/status 2>/dev/null)"; done > $N/sw.$$; cat $N/sw.$$; }
sample() { # label
  a=$(awk '{print $14+$15}' /proc/$APP/stat); sw > $N/sw1
  sleep $SECS
  c=$(awk '{print $14+$15}' /proc/$APP/stat); sw > $N/sw2
  d=$(awk 'NR==FNR{m[$1]=$2; next} ($1 in m){s+=$2-m[$1]} END{print s+0}' $N/sw1 $N/sw2)
  echo "$1: pid $APP, $SECS s: cpu ticks $((c-a)), wake-ups $d, threads $(ls /proc/$APP/task | wc -l); load $(cut -d' ' -f1-3 /proc/loadavg) on $(nproc) cores"
}
sleep 4
tail -3 $N/app.log; tail -3 $N/kwin.log; oa call windows | head -c 200; echo
sample "before any media"
oa call media '{"selector":"#video","play":true}' > /dev/null; oa call media '{"selector":"#audio","play":true}' > /dev/null
sleep 3
oa call media | head -c 700 | grep -o '"soundDevice":[a-z]*\|"paused":[a-z]*\|"currentTime":[0-9.]*' | tr '\n' ' '; echo
oa call media '{"selector":"#video","play":false}' > /dev/null; oa call media '{"selector":"#audio","play":false}' > /dev/null
sleep 6
tail -3 $N/app.log
oa call media | grep -o '"soundDevice":[a-z]*\|"paused":[a-z]*' | tr '\n' ' '; echo
sample "after play and pause"
oa call quit > /dev/null 2>&1 || kill $APP 2>/dev/null
kill $KW 2>/dev/null; true
IN
env -i PATH=/usr/local/bin:/usr/bin:/bin:$HOME/dotnet10 LANG=C.UTF-8 HOME=$N/home TMPDIR=$N/run XDG_DATA_DIRS=/usr/local/share:/usr/share XDG_CONFIG_DIRS=/etc/xdg \
  XDG_RUNTIME_DIR=$N/run XDG_CONFIG_HOME=$N/config XDG_DATA_HOME=$N/data XDG_STATE_HOME=$N/state XDG_CACHE_HOME=$N/cache DOTNET_ROOT=$HOME/dotnet10 \
  XDG_CURRENT_DESKTOP=KDE XDG_SESSION_TYPE=wayland KWIN_WAYLAND_NO_PERMISSION_CHECKS=1 BIN=$BIN CLI=$CLI VIDEO=$VIDEO AUDIO=$AUDIO SECS=$SECS N=$N \
  dbus-run-session -- sh $N/inner.sh 2>&1 | grep -v -i "dbus-daemon\|^$"
session_dir_remove "$N"
