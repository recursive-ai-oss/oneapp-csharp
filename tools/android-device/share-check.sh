#!/bin/bash
# Builds samples/Share twice (the sender, and a second copy with another id that receives what is shared; both show as "OneApp Share" in the chooser), installs both on a running emulator
# and drives the chooser: text with an address, two files, and a dismissed chooser. Prints PASS/FAIL per expectation; screenshots go to $OUT.
# Usage: share-check.sh [build] [run]   (default: both). Needs the emulator.sh job running on the same lease.
. "$(dirname "$0")/env.sh"; . "$(dirname "$0")/lib.sh"
PK=dev.recursiveai.oneapp.share; PKR=dev.recursiveai.oneapp.shareto
lg() { a logcat -d -v brief | tr -d '\r' | sed -n 's/.*share: //p'; }
fails=0
ok() { echo "PASS $1"; }
bad() { echo "FAIL $1"; fails=$((fails + 1)); }
expect() { wl "$2" "${3:-30}" > /dev/null && ok "$1" || { bad "$1 (wanted: $2)"; lg | tail -5; }; }
S="$*"; : "${S:=build run}"
sections() { for s in $S; do [ "$s" = "$1" ] && return 0; done; return 1; }

if sections build; then
  cd "$R"
  F=; [ -d "$R/.nodefeed" ] && F="-p:RestoreAdditionalProjectSources=$R/.nodefeed"
  export RestoreAdditionalProjectSources=$R/.nodefeed
  nice dotnet build src/OneApp.Cli/OneApp.Cli.csproj -c Release -m:4 -v q -clp:NoSummary $F ${EXTRA_MSBUILD:-}
  rm -rf -- "$WORK/apk" "$WORK/apk2"
  nice dotnet "$ONEAPP_ARTIFACTS/bin/OneApp.Cli/release/oneapp.dll" package samples/Share --format apk --debug-key --abi x86_64 --output "$WORK/apk" > "$WORK/package.json"
  OneAppId=$PKR nice dotnet "$ONEAPP_ARTIFACTS/bin/OneApp.Cli/release/oneapp.dll" package samples/Share --format apk --debug-key --abi x86_64 --output "$WORK/apk2" > "$WORK/package2.json"
  ls -la "$WORK/apk" "$WORK/apk2"
fi

if sections run; then
  a shell input keyevent KEYCODE_WAKEUP; a shell wm dismiss-keyguard
  for p in $PK $PKR; do a uninstall $p > /dev/null 2>&1; done
  a install -r -t "$WORK"/apk/*.apk | tail -1
  a install -r -t "$WORK"/apk2/*.apk | tail -1
  fresh() { a shell am force-stop $PK; a shell am force-stop $PKR; a logcat -c; a shell am start -n $PK/dev.oneplatform.OnePlatformActivity > /dev/null; sleep 8; }
  tap() { ui tap "$1" > /dev/null; sleep 2; }

  echo "== text and an address"; fresh; tap "Share text and link"; ui wait "Sharing text" 20 > /dev/null; shot text-chooser
  ui tapx "Messages" > /dev/null
  expect "the chooser reported the target" "share Completed"
  shot text-after

  echo "== two files"; fresh; tap "Share two files"; ui wait "Sharing 2 files" 20 > /dev/null; shot files-chooser
  ui tapx "OneApp Share" > /dev/null
  expect "the sender heard the choice" "share Completed"
  sleep 4
  a logcat -d -v brief | tr -d '\r' | sed -n 's/.*share: //p' | grep received || true
  shot files-after
  expect "the receiver got notes.txt" "received notes.txt 29 characters: Notes from the share sample." 20
  expect "the receiver got table.csv" "received table.csv" 20

  echo "== a dismissed chooser"; fresh; tap "Share text and link"; ui wait "Sharing text" 20 > /dev/null
  a shell input keyevent KEYCODE_BACK; sleep 3
  expect "a dismissed chooser is Cancelled" "share Cancelled" 15
  shot cancelled
fi
echo "failures: $fails"; [ "$fails" = 0 ]
