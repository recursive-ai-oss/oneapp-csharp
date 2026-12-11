#!/bin/bash
# Creates an AVD under $WORK and runs a headless emulator in the foreground until the job is cancelled. Run it as its own job and drive
# the device from another job on the same lease (check.sh).
set -eu
. "$(dirname "$0")/env.sh"
export HOME=$WORK/emu/home
[ -f "$ANDROID_USER_HOME/adbkey" ] || "$ADB" keygen "$ANDROID_USER_HOME/adbkey" > /dev/null 2>&1
cp "$ANDROID_USER_HOME/adbkey" "$ANDROID_USER_HOME/adbkey.pub" "$HOME/.android/"
echo no | "$ANDROID_HOME/cmdline-tools/latest/bin/avdmanager" create avd -n check -k "system-images;android-35;google_apis_playstore;x86_64" -d pixel_6 --force > /dev/null
export ADB_VENDOR_KEYS=$ANDROID_USER_HOME/adbkey
exec nice -n 10 "$ANDROID_HOME/emulator/emulator" -avd check -no-window -no-audio -no-boot-anim -no-snapshot -no-metrics -gpu swiftshader_indirect \
  -port "$EMU_PORT" -memory 3072 -camera-back virtualscene
