#!/bin/sh
# A person's path through an in-app update, on Linux, with nothing of the real desktop touched: samples/Updatable is packaged as version 1 and
# version 2 AppImages, version 1 is installed with `oneapp install` (menu entry in a private data folder), a local web server serves the signed
# manifest and version 2, and the app is started the way a launcher does (gio launch on the installed .desktop entry) inside a nested KWin session of its own.
# Check, Download and Restart are pressed with real pointer input injected into that compositor (fake input); the harness only reads state; the script waits for version 2 to come up and checks the installed file.
#   tools/update-proof.sh [work-dir]
# Needs the .NET SDK on PATH, /usr/bin/python3, gio, kwin_wayland and dbus-run-session. Restore uses the folder .nodefeed when it exists. Captures go to <work-dir>/captures.
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
. "$root/tools/safe-session.sh"
W=${1:-$root/.cache/update-proof}
R=$(mktemp -d /tmp/oup.XXXXXX)   # the compositor socket path must stay under 108 bytes
mkdir -p "$W/home" "$W/captures" "$W/cli" "$W/serve" "$W/v1" "$W/signing" "$W/logs"
mkdir "$R/run"
chmod 700 "$R" "$R/run"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 NUGET_PACKAGES="${NUGET_PACKAGES:-$root/.cache/nuget}"

oa() { dotnet "$W/cli/oneapp.dll" "$@"; }
log() { echo "== $*"; }

log "build the tool"
dotnet build "$root/src/OneApp.Cli/OneApp.Cli.csproj" -c Release -o "$W/cli" -v quiet -clp:NoSummary > "$W/logs/cli-build.log" 2>&1 || { tail -20 "$W/logs/cli-build.log"; exit 1; }

export HOME=$W/home XDG_DATA_HOME=$W/home/.local/share XDG_CONFIG_HOME=$W/home/.config XDG_CACHE_HOME=$W/home/.cache XDG_STATE_HOME=$W/home/.state
export ONEAPP_SIGNING_CONFIG=$W/signing/signing.json
unset WAYLAND_DISPLAY DISPLAY DBUS_SESSION_BUS_ADDRESS XDG_SESSION_TYPE XDG_CURRENT_DESKTOP
[ -f "$root/.nodefeed/appimage-runtime" ] && export ONEAPP_APPIMAGE_RUNTIME="$root/.nodefeed/appimage-runtime"

log "make the update key"
key=$(oa update-key)
echo "$key" | sed 's/"publicKey":"\([^"]\{12\}\)[^"]*"/"publicKey":"\1..."/'
pub=$(echo "$key" | python3 -c 'import json,sys; print(json.load(sys.stdin)["publicKey"])')

port=$((20000 + $$ % 20000))
url=http://127.0.0.1:$port/update.json
export OneAppUpdateUrl=$url OneAppUpdateKey=$pub OneAppHarness=true

log "package version 1 and version 2 (the manifest is written beside version 2)"
OneAppVersion=1.0.0 oa package "$root/samples/Updatable" --format appimage --no-aot --output "$W/v1" > "$W/logs/pack1.json"
OneAppVersion=2.0.0 oa package "$root/samples/Updatable" --format appimage --no-aot --update-manifest --notes "Second version" --output "$W/serve" > "$W/logs/pack2.json"
cat "$W/logs/pack1.json" "$W/logs/pack2.json"
ls -l "$W/serve"

log "install version 1"
oa install "$W/v1"/*.AppImage
desktop=$(ls "$XDG_DATA_HOME"/applications/*.desktop | head -1)
exec_line=$(sed -n 's/^Exec=//p' "$desktop" | head -1 | sed 's/ %[a-zA-Z]//g')
echo "entry: $desktop"; echo "Exec: $exec_line"
installed=$(echo "$exec_line" | tr -d '"')
before=$(sha256sum "$installed" | cut -d' ' -f1)

log "serve the manifest on $url"
python3 -m http.server "$port" --bind 127.0.0.1 --directory "$W/serve" > "$W/logs/http.log" 2>&1 &
HP=$!
echo "$HP" > "$W/http.pid"
trap 'kill $HP 2>/dev/null || true; session_dir_remove "$R" || exit 1' EXIT

info=$W/info.json
export ROOT=$root DESKTOP=$desktop WORK=$W INFO=$info EXEC_LINE="$exec_line" INSTALLED=$installed BEFORE=$before PUB=$pub
# The bus gets its own runtime directory too: the services it starts mount and put their sockets there.
export XDG_RUNTIME_DIR=$R/run
dbus-run-session -- sh "$root/tools/update-proof-session.sh"
