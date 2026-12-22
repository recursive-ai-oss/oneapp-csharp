# Runs measure.py in a window of a nested KWin session of its own (own bus, runtime dir, config and socket), so nothing touches a desktop.
#   session.sh <Contacts executable or dll> <out.json> [measure.py options]
set -eu
APP=$1; OUT=$2; shift 2
HERE=$(cd "$(dirname "$0")" && pwd)
. "$HERE/../safe-session.sh"
N=$(mktemp -d /tmp/isc.XXXXXX); mkdir -p $N/run $N/home $N/config $N/data $N/state $N/cache; chmod 700 $N/run
cat > $N/inner.sh <<'IN'
set -u
kwin_wayland --virtual --socket iscw --width 1280 --height 800 --no-lockscreen > $N/kwin.log 2>&1 & KW=$!
for i in $(seq 1 100); do [ -S $XDG_RUNTIME_DIR/iscw ] && break; sleep 0.1; done
export WAYLAND_DISPLAY=iscw
dotnet $HERE/Measure.cs -- $APP $OUT "$@"
kill $KW 2>/dev/null; true
IN
env -i PATH=/usr/local/bin:/usr/bin:/bin:$HOME/dotnet10 LANG=C.UTF-8 HOME=$N/home TMPDIR=$N/run XDG_DATA_DIRS=/usr/local/share:/usr/share XDG_CONFIG_DIRS=/etc/xdg \
  XDG_RUNTIME_DIR=$N/run XDG_CONFIG_HOME=$N/config XDG_DATA_HOME=$N/data XDG_STATE_HOME=$N/state XDG_CACHE_HOME=$N/cache \
  XDG_CURRENT_DESKTOP=KDE XDG_SESSION_TYPE=wayland DOTNET_ROOT=$HOME/dotnet10 KWIN_WAYLAND_NO_PERMISSION_CHECKS=1 \
  ${VK_ICD_FILENAMES:+VK_ICD_FILENAMES=$VK_ICD_FILENAMES} HERE=$HERE APP=$APP OUT=$OUT N=$N ${U303_TIMING:+U303_TIMING=$U303_TIMING} \
  dbus-run-session -- bash $N/inner.sh "$@"
session_dir_remove "$N"
