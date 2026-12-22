#!/bin/bash
# Runs a sample in a nested KWin session of its own (own bus, runtime dir and config; nothing touches a desktop) with the accessibility bus switched on,
# listens with a real AT-SPI client the whole time (events.py) and drives the sample through drive.py.
#   session.sh <sample dll> <out dir> [sample arguments]
set -eu
APP=$1; OUT=$2; shift 2
HERE=$(cd "$(dirname "$0")" && pwd)
. "$HERE/../safe-session.sh"
mkdir -p "$OUT"
N=$(mktemp -d /tmp/atp.XXXXXX); mkdir -p $N/run $N/home $N/config $N/data $N/state $N/cache; chmod 700 $N/run
cat > $N/inner.sh <<'IN'
set -u
kwin_wayland --virtual --socket atpw --width 1280 --height 800 --no-lockscreen > $OUT/kwin.log 2>&1 & KW=$!
for i in $(seq 1 100); do [ -S $XDG_RUNTIME_DIR/atpw ] && break; sleep 0.1; done
export WAYLAND_DISPLAY=atpw
/usr/libexec/at-spi-bus-launcher --launch-immediately > $OUT/atspi-launcher.log 2>&1 & LP=$!
sleep 2
gdbus call --session --dest org.a11y.Bus --object-path /org/a11y/bus --method org.freedesktop.DBus.Properties.Set org.a11y.Status IsEnabled "<true>" > /dev/null
python3 $HERE/events.py 60 > $OUT/events.log 2>&1 & EV=$!
sleep 2
dotnet $APP "$@" > $OUT/app.log 2>&1 & AP=$!
python3 $HERE/${DRIVER:-drive.py} "${APPNAME}" > $OUT/drive.log 2>&1; echo "drive exit $?" >> $OUT/drive.log
sleep 2
kill $AP $EV $LP $KW 2>/dev/null; sleep 1; true
IN
env -i PATH=/usr/local/bin:/usr/bin:/bin:$HOME/dotnet10 LANG=C.UTF-8 HOME=$N/home TMPDIR=$N/run XDG_DATA_DIRS=/usr/local/share:/usr/share XDG_CONFIG_DIRS=/etc/xdg \
  XDG_RUNTIME_DIR=$N/run XDG_CONFIG_HOME=$N/config XDG_DATA_HOME=$N/data XDG_STATE_HOME=$N/state XDG_CACHE_HOME=$N/cache \
  XDG_CURRENT_DESKTOP=KDE XDG_SESSION_TYPE=wayland DOTNET_ROOT=$HOME/dotnet10 KWIN_WAYLAND_NO_PERMISSION_CHECKS=1 \
  HERE=$HERE DRIVER=${DRIVER:-drive.py} APP=$APP OUT=$OUT APPNAME="${APPNAME:-Jotter}" dbus-run-session -- bash $N/inner.sh "$@"
session_dir_remove "$N"
