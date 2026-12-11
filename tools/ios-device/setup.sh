#!/bin/bash
# Builds the oneapp tool, installs samples/Pickers on the simulator and builds the touch-driving runner. Prints the lines that matter.
set -eu
. "$(dirname "$0")/env.sh"
say() { echo "[$(date +%T)] $*" | tee -a "$T/out/proof.log"; }
xcrun simctl boot "$DEVICE" 2>&1 | head -1 || true
xcrun simctl bootstatus "$DEVICE" -b > /dev/null 2>&1
dotnet build src/OneApp.Cli/OneApp.Cli.csproj -c Release -m:4 -v q -clp:NoSummary > "$T/out/cli-build.log" 2>&1 || { tail -20 "$T/out/cli-build.log"; exit 1; }
say "cli built"
[ -d "$T/dd" ] || xcodebuild build-for-testing -project tools/ios-drive/Drive.xcodeproj -scheme DriveUITests -destination "platform=iOS Simulator,name=$DEVICE" -derivedDataPath "$T/dd" CODE_SIGN_IDENTITY=- CODE_SIGNING_REQUIRED=NO > "$T/out/drive-build.log" 2>&1
say "drive runner built rc=$?"
$ONEAPP install samples/Pickers --ios --simulator "$DEVICE" --no-harness > "$T/out/install.json" 2> "$T/out/install.err" || { tail -20 "$T/out/install.err"; exit 1; }
say "installed: $(head -c 300 "$T/out/install.json" | tr '\n' ' ')"
