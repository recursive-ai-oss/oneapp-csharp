#!/bin/bash
# Runs the AccessibleData sample (built, as a dll) headless with the accessibility bridge on, in a nested session of its own (own bus, runtime dir and
# config; nothing touches a desktop), and drives it with a real AT-SPI client (data.py) while another client (events.py) listens for events.
#   data-session.sh <AccessibleData dll> <out dir> <rows>
set -eu
APP=$1; OUT=$2; ROWS=$3
HERE=$(cd "$(dirname "$0")" && pwd)
. "$HERE/../safe-session.sh"
mkdir -p "$OUT"
N=$(mktemp -d /tmp/atd.XXXXXX); mkdir -p $N/run $N/home $N/config $N/data $N/state $N/cache; chmod 700 $N/run
cat > $N/inner.sh <<'IN'
set -u
/usr/libexec/at-spi-bus-launcher --launch-immediately > $OUT/atspi-launcher.log 2>&1 & LP=$!
sleep 2
gdbus call --session --dest org.a11y.Bus --object-path /org/a11y/bus --method org.freedesktop.DBus.Properties.Set org.a11y.Status IsEnabled "<true>" > /dev/null
python3 $HERE/events.py 600 > $OUT/events.log 2>&1 & EV=$!
sleep 1
START=$(date +%s.%N)
dotnet $APP --serve --rows $ROWS > $OUT/app.log 2>&1 & AP=$!
python3 $HERE/data.py $START > $OUT/client.log 2>&1; echo "client exit $?" >> $OUT/client.log
sleep 1
echo "children-changed add: $(grep -c 'children-changed:add' $OUT/events.log), remove: $(grep -c 'children-changed:remove' $OUT/events.log)" >> $OUT/client.log
echo "app CPU seconds: $(ps -o cputime= -p $AP)" >> $OUT/client.log
kill $AP $EV $LP 2>/dev/null; sleep 1; true
IN
env -i PATH=/usr/local/bin:/usr/bin:/bin:$HOME/dotnet10 LANG=C.UTF-8 HOME=$N/home TMPDIR=$N/run XDG_DATA_DIRS=/usr/local/share:/usr/share XDG_CONFIG_DIRS=/etc/xdg \
  XDG_RUNTIME_DIR=$N/run XDG_CONFIG_HOME=$N/config XDG_DATA_HOME=$N/data XDG_STATE_HOME=$N/state XDG_CACHE_HOME=$N/cache \
  XDG_CURRENT_DESKTOP=KDE DOTNET_ROOT=$HOME/dotnet10 HERE=$HERE OUT=$OUT APP=$APP ROWS=$ROWS \
  dbus-run-session -- bash $N/inner.sh
session_dir_remove "$N"
