#!/bin/bash
# Builds the oneapp tool and the Pickers sample's x86_64 APK into $WORK/apk.
set -eu
. "$(dirname "$0")/env.sh"
cd "$R"
F=
[ -d "$R/.nodefeed" ] && F="-p:RestoreAdditionalProjectSources=$R/.nodefeed"
export RestoreAdditionalProjectSources=$R/.nodefeed
nice dotnet build src/OneApp.Cli/OneApp.Cli.csproj -c Release -m:6 -v q -clp:NoSummary $F
rm -rf -- "$WORK/apk"
nice dotnet "$ONEAPP_ARTIFACTS/bin/OneApp.Cli/release/oneapp.dll" package samples/Pickers --format apk --debug-key --abi x86_64 --output "$WORK/apk" > "$WORK/package.json"
ls -la "$WORK/apk"
