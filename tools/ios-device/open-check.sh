#!/bin/bash
# Installs samples/Notes on a simulator of its own and hands it a .note file the way the system does: `simctl openurl` with a file address,
# to an app that is not running (cold start) and to one that is. Prints PASS/FAIL per expectation. Run setup.sh's steps first, or let run.sh do it.
set -u
. "$(dirname "$0")/env.sh"
BID=dev.oneapp.notes
fails=0
ok() { echo "PASS $1"; }
bad() { echo "FAIL $1"; fails=$((fails + 1)); }
data() { xcrun simctl get_app_container "$DEVICE" $BID data; }
lg() { grep 'notes:' "$(data)/Documents/oneplatform-stdout.txt" 2> /dev/null | sed 's/.*notes: //'; }
expect() { i=0; until lg | grep -q -- "$2"; do i=$((i + 1)); [ $i -gt "${3:-15}" ] && { bad "$1 (wanted: $2)"; lg | tail -4; return; }; sleep 1; done; ok "$1"; }
xcrun simctl boot "$DEVICE" 2>&1 | head -1 || true
xcrun simctl bootstatus "$DEVICE" -b > /dev/null 2>&1
dotnet build src/OneApp.Cli/OneApp.Cli.csproj -c Release -m:4 -v q -clp:NoSummary > "$T/out/cli-build.log" 2>&1 || { tail -20 "$T/out/cli-build.log"; exit 1; }
xcrun simctl uninstall "$DEVICE" $BID 2> /dev/null
dotnet "$T/art/bin/OneApp.Cli/release/oneapp.dll" install samples/Notes --ios --simulator "$DEVICE" --no-harness > "$T/out/install.json" 2> "$T/out/install.err" || { tail -20 "$T/out/install.err"; exit 1; }
mkdir -p "$T/out/shots"
printf 'hello from cold start' > "$T/out/cold.note"; printf 'hello while running' > "$T/out/warm.note"
xcrun simctl terminate "$DEVICE" $BID 2> /dev/null; rm -f "$(data)/Documents/oneplatform-stdout.txt"
echo "== cold start"; xcrun simctl openurl "$DEVICE" "file://$T/out/cold.note"; sleep 8
xcrun simctl io "$DEVICE" screenshot "$T/out/shots/open-cold.png" > /dev/null 2>&1
expect "the document reaches an app that was not running" "document cold.note hello from cold start"
echo "== while running"; xcrun simctl openurl "$DEVICE" "file://$T/out/warm.note"; sleep 5
xcrun simctl io "$DEVICE" screenshot "$T/out/shots/open-warm.png" > /dev/null 2>&1
expect "the document reaches a running app" "document warm.note hello while running"
echo "failed: $fails"
