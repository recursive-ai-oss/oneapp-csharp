# Builds DashFootprint, Footprint and the oneapp CLI into <artifacts dir> (a local folder on the node). build.sh <source root> <artifacts dir> [extra msbuild args]
set -eu
SRC=$1; export ONEAPP_ARTIFACTS=$2; shift 2
export PATH=~/dotnet10:$PATH DOTNET_ROOT=~/dotnet10 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_PROCESSOR_COUNT=4 TMPDIR=$PWD/.cache/tmp NUGET_PACKAGES=$PWD/.cache/nuget DOTNET_CLI_HOME=$PWD/.cache/cli
unset DBUS_SESSION_BUS_ADDRESS WAYLAND_DISPLAY XDG_RUNTIME_DIR DISPLAY
mkdir -p $TMPDIR
S="-p:RestoreAdditionalProjectSources=$PWD/.nodefeed -m:4 -v q -clp:NoSummary -p:UseSharedCompilation=false"
for p in tools/DashFootprint/DashFootprint.csproj tools/Footprint/Footprint.csproj src/OneApp.Cli/OneApp.Cli.csproj; do nice dotnet build $SRC/$p -c Debug $S "$@" 2>&1 | grep -E 'error|warn|rror\(s\)' | head -8 || true; done
ls $ONEAPP_ARTIFACTS/bin
