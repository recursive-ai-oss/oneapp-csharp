# Shared settings for the iOS Simulator device checks: source it on a Mac. The native linker steps cannot take a space in a path, so the
# repository is copied to a space-free folder ($T/tree) and everything is built there. DEVICE is the simulator's name.
SRC=$(cd "$(dirname "${BASH_SOURCE[0]:-$0}")/../.." && pwd)
T=${T:-/private/tmp/oneapp-device}
mkdir -p "$T/tmp" "$T/art" "$T/cli" "$T/nuget" "$T/out" "$T/tree"
export DOTNET_ROOT=$T/dotnet PATH=$T/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 MSBUILDDISABLENODEREUSE=1
export NUGET_PACKAGES=$T/nuget DOTNET_CLI_HOME=$T/cli TMPDIR=$T/tmp ONEAPP_ARTIFACTS=$T/art
if [ ! -x "$T/dotnet/dotnet" ]; then
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$T/dotnet-install.sh"
  bash "$T/dotnet-install.sh" --jsonfile "$SRC/global.json" --install-dir "$T/dotnet" > "$T/out/dotnet-install.log" 2>&1
fi
rsync -a --delete --exclude '.cache' --exclude '.nodefeed' "$SRC"/ "$T/tree/"
[ -d "$SRC/.nodefeed" ] && { mkdir -p "$T/feed"; rsync -a "$SRC/.nodefeed"/ "$T/feed"/; export RestoreAdditionalProjectSources=$T/feed; }
cd "$T/tree"
# DEVICE is a simulator's UDID. Without one, a device of this run's own is created (newest iOS runtime, newest iPhone) and shut down and deleted
# when the script ends; a device that already exists is never booted or touched, because a first boot writes gigabytes that stay.
if [ -z "${DEVICE:-}" ]; then
  RT=$(xcrun simctl list runtimes -j | python3 -c 'import json,sys; r=[x for x in json.load(sys.stdin)["runtimes"] if x["platform"]=="iOS" and x["isAvailable"]][-1]; print(r["identifier"], [t["identifier"] for t in r["supportedDeviceTypes"] if "iPhone" in t["name"]][-1])')
  DEVICE=$(xcrun simctl create "oneapp-$$" "${RT#* }" "${RT%% *}")
  export DEVICE
  trap 'xcrun simctl shutdown "$DEVICE" > /dev/null 2>&1; xcrun simctl delete "$DEVICE" > /dev/null 2>&1; echo "deleted simulator $DEVICE"' EXIT
  echo "created simulator $DEVICE"
fi
DESTINATION="id=$DEVICE"
BID=dev.recursiveai.oneapp.pickers
ONEAPP="dotnet $T/art/bin/OneApp.Cli/release/oneapp.dll"
