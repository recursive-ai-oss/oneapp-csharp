#!/bin/bash
# Runs AccessScale where an accessibility bus is up, in a nested session of its own (own bus, runtime dir and config; nothing touches a desktop), with
# a real AT-SPI client listening the whole time so the app has events to emit.
#   session.sh <AccessScale dll> <out file> [AccessScale arguments]
set -eu
APP=$1; OUT=$2; shift 2
HERE=$(cd "$(dirname "$0")" && pwd)
. "$HERE/../safe-session.sh"
N=$(mktemp -d /tmp/acs.XXXXXX); mkdir -p $N/run $N/home $N/config $N/data $N/state $N/cache; chmod 700 $N/run
cat > $N/inner.sh <<'IN'
set -u
/usr/libexec/at-spi-bus-launcher --launch-immediately > $N/atspi.log 2>&1 & LP=$!
sleep 2
gdbus call --session --dest org.a11y.Bus --object-path /org/a11y/bus --method org.freedesktop.DBus.Properties.Set org.a11y.Status IsEnabled "<true>" > /dev/null
python3 $HERE/../AtspiRun/events.py 900 > $N/events.log 2>&1 & EV=$!
sleep 2
dotnet $APP "$@" > $OUT 2>&1
echo "events heard: $(grep -c detail1 $N/events.log)" >> $OUT
kill $EV $LP 2>/dev/null; true
IN
env -i PATH=/usr/local/bin:/usr/bin:/bin:$HOME/dotnet10 LANG=C.UTF-8 HOME=$N/home TMPDIR=$N/run XDG_DATA_DIRS=/usr/local/share:/usr/share XDG_CONFIG_DIRS=/etc/xdg \
  XDG_RUNTIME_DIR=$N/run XDG_CONFIG_HOME=$N/config XDG_DATA_HOME=$N/data XDG_STATE_HOME=$N/state XDG_CACHE_HOME=$N/cache \
  XDG_CURRENT_DESKTOP=KDE DOTNET_ROOT=$HOME/dotnet10 HERE=$HERE N=$N OUT=$OUT APP=$APP \
  dbus-run-session -- bash $N/inner.sh "$@"
session_dir_remove "$N"
