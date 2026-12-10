#!/bin/sh
# One go on a Linux machine with KVM: builds the sample's APK and the stand-in password manager, boots a headless emulator in a private folder,
# runs autofill.sh and shuts the emulator down.   ANDROID_HOME  ANDROID_NDK  WORK (default ./.cache/android)  ONEAPP (the oneapp command, default `dotnet run --project src/OneApp.Cli --`)
set -u
here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../.." && pwd)
: "${ANDROID_HOME:?}" "${ANDROID_NDK:?}"
work=${WORK:-$repo/.cache/android}
mkdir -p "$work"
export WORK=$work OUT=$work/svc
export ANDROID_SDK_ROOT=$ANDROID_HOME
sh "$here/build-autofill-service.sh" || exit 1
cd "$repo" || exit 1
dotnet run --project src/OneApp.Cli -c Release -- package samples/SignIn --format apk --debug-key --abi x86_64 --output "$work/apk" || exit 1
apk=$(ls "$work"/apk/*.apk | head -1)
sh "$here/create-avd.sh" || exit 1
AVD_NAME=probe sh "$here/run-emulator.sh" > "$work/serial.txt" || { cat "$work/emulator.log" | tail -20; exit 1; }
serial=$(tail -1 "$work/serial.txt")
# A fresh emulator pushes new autofill settings from Google Play services in its first minute, which ends a session that is open at that moment.
sleep "${SETTLE:-60}"
# RUNS repeats the whole walk-through on the same emulator, to see whether it is steady.
status=0
n=1
while [ "$n" -le "${RUNS:-1}" ]; do
  APK=$apk SERVICE_APK=$work/svc/testautofill.apk SERIAL=$serial OUT=${CAPTURES:-$work/captures}/run$n sh "$here/autofill.sh" || status=1
  n=$((n + 1))
done
kill "$(cat "$work/emulator.pid")" 2>/dev/null
exit $status
