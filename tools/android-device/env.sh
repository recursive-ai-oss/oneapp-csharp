# Shared settings for the Android device checks: source it from the repository root. Needs a Linux machine with KVM, the Android SDK
# (ANDROID_HOME, with an NDK under ndk/ and a system image), a JDK and .NET 10. Everything the emulator and adb write goes under $WORK.
R=$(cd "$(dirname "${BASH_SOURCE[0]:-$0}")/../.." && pwd)
WORK=${WORK:-$R/.cache/android}
mkdir -p "$WORK/tmp" "$WORK/cli" "$WORK/emu/avd" "$WORK/emu/user" "$WORK/emu/home/.android"
unset DBUS_SESSION_BUS_ADDRESS DISPLAY WAYLAND_DISPLAY XDG_RUNTIME_DIR
export PATH=$HOME/dotnet10:$PATH DOTNET_ROOT=$HOME/dotnet10 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export NUGET_PACKAGES=${NUGET_PACKAGES:-$HOME/ci-dotnet/nuget} NUGET_HTTP_CACHE_PATH=${NUGET_HTTP_CACHE_PATH:-$HOME/ci-dotnet/nuget-http}
export TMPDIR=$WORK/tmp ONEAPP_ARTIFACTS=$WORK/art
export ANDROID_HOME=${ANDROID_HOME:-/home/kurtis/android-sdk} ANDROID_SDK_ROOT=${ANDROID_HOME:-/home/kurtis/android-sdk}
export ANDROID_NDK=${ANDROID_NDK:-$(ls -d "$ANDROID_HOME"/ndk/* | tail -1)}
J=$(ls -d "$HOME"/ci-android/jdk "$HOME"/.jdks/jdk-21* /usr/lib/jvm/java-21* /usr/lib/jvm/java-17* 2>/dev/null | head -1)
[ -n "$J" ] && export JAVA_HOME=$J PATH=$J/bin:$PATH
# A private adb server and key, so adb never reaches the machine's shared server.
export ANDROID_AVD_HOME=$WORK/emu/avd ANDROID_USER_HOME=$WORK/emu/user ANDROID_EMULATOR_HOME=$WORK/emu/user
export ANDROID_ADB_SERVER_PORT=${ADB_PORT:-5171} EMU_PORT=${EMU_PORT:-5576}
export REAL_HOME=$HOME
ADB=$ANDROID_HOME/platform-tools/adb
SERIAL=emulator-$EMU_PORT
