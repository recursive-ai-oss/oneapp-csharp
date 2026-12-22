#!/bin/sh
# A person's path through "Open with" on Linux, with nothing of the real desktop touched: samples/Notes is installed with `oneapp install` (or packaged as an
# AppImage and installed from it), the desktop's own launcher (`gio open`) opens a .note file, then a second one while the app runs, all inside a nested KWin
# session of its own with its own bus and home. The app writes what it received to a log; the script prints it and what the install wrote.
#   tools/documents-proof.sh [install|appimage] [work-dir]
# Needs the .NET SDK on PATH, gio, kwin_wayland and dbus-run-session. Restore uses the folder .nodefeed when it exists. Captures go to <work-dir>/captures.
set -eu

mode=${1:-install}
root=$(cd "$(dirname "$0")/.." && pwd)
. "$root/tools/safe-session.sh"
W=${2:-$root/.cache/documents-proof}
R=$(mktemp -d /tmp/odp.XXXXXX)   # the compositor socket path must stay under 108 bytes
mkdir -p "$W/home" "$W/captures" "$W/cli" "$W/logs" "$W/files" "$W/pkg"
mkdir "$R/run"
chmod 700 "$R" "$R/run"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 NUGET_PACKAGES="${NUGET_PACKAGES:-$root/.cache/nuget}"
oa() { dotnet "$W/cli/oneapp.dll" "$@"; }
log() { echo "== $*"; }
trap 'session_dir_remove "$R" || exit 1' EXIT

log "build the tool"
dotnet build "$root/src/OneApp.Cli/OneApp.Cli.csproj" -c Release -o "$W/cli" -v quiet -clp:NoSummary > "$W/logs/cli-build.log" 2>&1 || { tail -20 "$W/logs/cli-build.log"; exit 1; }

export HOME=$W/home XDG_DATA_HOME=$W/home/.local/share XDG_CONFIG_HOME=$W/home/.config XDG_CACHE_HOME=$W/home/.cache XDG_STATE_HOME=$W/home/.state
unset WAYLAND_DISPLAY DISPLAY DBUS_SESSION_BUS_ADDRESS XDG_SESSION_TYPE XDG_CURRENT_DESKTOP
[ -f "$root/.nodefeed/appimage-runtime" ] && export ONEAPP_APPIMAGE_RUNTIME="$root/.nodefeed/appimage-runtime"
export OneAppHarness=true

log "install ($mode)"
if [ "$mode" = appimage ]; then
  oa package "$root/samples/Notes" --format appimage --no-aot --output "$W/pkg" > "$W/logs/package.json"
  oa install "$W/pkg"/*.AppImage
else
  oa install "$root/samples/Notes" --no-aot
fi
desktop=$XDG_DATA_HOME/applications/dev.oneapp.notes.desktop
echo "--- $desktop"; cat "$desktop"
echo "--- mime package"; cat "$XDG_DATA_HOME/mime/packages/dev.oneapp.notes.xml"
echo "--- mimeapps.list"; cat "$XDG_CONFIG_HOME/mimeapps.list"

printf 'first note\n' > "$W/files/one.note"
printf 'second note\n' > "$W/files/two.note"
export ONEAPP_SAMPLE_LOG=$W/app.log WORK=$W CLI=$W/cli/oneapp.dll
export ONEAPP_HARNESS=unix:auto ONEAPP_HARNESS_INFO=$W/harness.json
: > "$ONEAPP_SAMPLE_LOG"
export XDG_RUNTIME_DIR=$R/run
dbus-run-session -- sh -c '
  SOCK=docs-$$
  kwin_wayland --virtual --socket $SOCK --width 700 --height 500 --no-lockscreen > $WORK/logs/kwin.log 2>&1 & K=$!
  for i in $(seq 40); do [ -S $XDG_RUNTIME_DIR/$SOCK ] && break; sleep 0.25; done
  export WAYLAND_DISPLAY=$SOCK
  echo "mime of a note: $(gio info -a standard::content-type $WORK/files/one.note | grep content-type)"
  echo "default handler: $(gio mime application/x-oneapp-note | head -2 | tr "\n" " ")"
  echo "== cold start: gio open"
  gio open $WORK/files/one.note
  for i in $(seq 60); do grep -q "document one.note" $ONEAPP_SAMPLE_LOG && break; sleep 0.5; done
  sleep 2
  echo "== second open while the app runs"
  gio open $WORK/files/two.note
  for i in $(seq 60); do grep -q "document two.note" $ONEAPP_SAMPLE_LOG && break; sleep 0.5; done
  sleep 2
  dotnet $CLI wait "#hint" --contains "2 notes" --timeout 10000 || true
  dotnet $CLI capture --out $WORK/captures/two-notes.png > /dev/null || true
  echo "== app log"; cat $ONEAPP_SAMPLE_LOG
  echo "processes that logged: $(cut -d" " -f1 $ONEAPP_SAMPLE_LOG | sort -u | wc -l)"
  for p in $(cut -d" " -f1 $ONEAPP_SAMPLE_LOG | sort -u); do kill $p 2>/dev/null || true; done
  kill $K; wait $K 2>/dev/null || true
'
log "uninstall"
oa uninstall dev.oneapp.notes
ls "$XDG_DATA_HOME/applications" "$XDG_DATA_HOME/mime/packages" 2>&1 || true
grep -c notes "$XDG_CONFIG_HOME/mimeapps.list" || true
