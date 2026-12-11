# Helpers for the device checks (source after env.sh): a = adb on the emulator, ui = tap and wait by on-screen text, shot, log.
export ADB_VENDOR_KEYS=$ANDROID_USER_HOME/adbkey
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
PK=dev.recursiveai.oneapp.pickers
OUT=${OUT:-$WORK/out}; mkdir -p "$OUT"
a() { "$ADB" -s "$SERIAL" "$@"; }
ui() { ADB=$ADB python3 "$here/ui.py" "$SERIAL" "$@"; }
emu() { HOME=$WORK/emu/home "$ADB" -s "$SERIAL" emu "$@"; }
shot() { a exec-out screencap -p > "$OUT/$1.png"; }
# What the sample printed ("pickers: ..." lines), oldest first.
lg() { a logcat -d -v brief | tr -d '\r' | sed -n 's/.*pickers: //p'; }
wl() { i=0; until lg | grep -q -- "$1"; do i=$((i + 1)); [ $i -gt "${2:-30}" ] && { echo "FAIL waiting for: $1"; return 1; }; sleep 1; done; echo "PASS $1"; }
fresh() { a shell am force-stop $PK; a logcat -c; a shell am start -n $PK/dev.oneplatform.OnePlatformActivity > /dev/null; sleep "${1:-7}"; }
tapxy() { a shell input tap "$1" "$2"; sleep 2; }
