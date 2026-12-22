#!/bin/sh
# Speaks through the real Speech Dispatcher and eSpeak NG without making a sound: a private daemon on its own socket, configuration and
# runtime folder, ALSA's "null" device as the output, and a headless sample app driven through the harness's `speech` verb.
#   tools/speech-proof.sh
# Needs the speech-dispatcher and espeak-ng packages and the .NET SDK on PATH. Prints each verb's JSON.
set -eu

here=$(cd "$(dirname "$0")/.." && pwd)
. "$here/tools/safe-session.sh"
work=$(mktemp -d /tmp/speech-proof.XXXXXX)
conf=$work/conf
mkdir -p "$work/run" "$work/log" "$work/home" "$conf" "$work/app"
cp -R /etc/speech-dispatcher/. "$conf/"
grep -v -E '^[[:space:]]*(AudioOutputMethod|AudioALSADevice|LogDir)' /etc/speech-dispatcher/speechd.conf > "$conf/speechd.conf"
{
    echo 'AudioOutputMethod "alsa"'
    echo 'AudioALSADevice "null"'
    echo "LogDir \"$work/log\""
    echo 'DefaultModule espeak-ng'
} >> "$conf/speechd.conf"
moddir=/usr/lib/speech-dispatcher-modules
[ -d "$moddir" ] || moddir=$(ls -d /usr/lib/*/speech-dispatcher-modules 2>/dev/null | head -1)
sock=$work/run/speechd.sock

HOME=$work/home XDG_RUNTIME_DIR=$work/run XDG_CONFIG_HOME=$work/home/.config XDG_CACHE_HOME=$work/home/.cache \
    XDG_DATA_HOME=$work/home/.local/share XDG_STATE_HOME=$work/home/.state \
    env -u DBUS_SESSION_BUS_ADDRESS -u DISPLAY -u WAYLAND_DISPLAY -u PULSE_SERVER \
    speech-dispatcher -s -l 4 -c unix_socket -S "$sock" -C "$conf" -m "$moddir" -t 0 -P "$work/run/pid" -L "$work/log" \
    > "$work/log/daemon.out" 2>&1 &
daemon=$!
app=
cleanup() {
    [ -z "$app" ] || kill "$app" 2>/dev/null || true
    kill "$daemon" 2>/dev/null || true
    sleep 0.3
    session_dir_remove "$work" || exit 1
}
trap cleanup EXIT
i=0
while [ ! -S "$sock" ] && [ "$i" -lt 50 ]; do sleep 0.1; i=$((i + 1)); done
[ -S "$sock" ] || { echo "the daemon did not open $sock"; cat "$work/log/daemon.out" || true; exit 3; }

# One line per utterance: its events in order, boundaries counted.
summary='import json,sys
t=json.load(sys.stdin)
print("speaking=%s pending=%s paused=%s" % (t["speaking"], t["pending"], t["paused"]))
last=None
for e in t["trace"]:
    k=(e["utterance"],e["type"])
    if k==last and e["type"]=="boundary": cnt+=1; continue
    if last: print("  u%d %s%s" % (last[0],last[1]," x%d"%cnt if cnt>1 else "")+(" "+err if err else ""))
    last=k; cnt=1; err=e["error"]
if last: print("  u%d %s%s" % (last[0],last[1]," x%d"%cnt if cnt>1 else "")+(" "+err if err else ""))'
show() { python3 -c "$summary"; }
export SPEECHD_ADDRESS=unix_socket:$sock
cli="dotnet run --project $here/src/OneApp.Cli --"
$cli run "$here/samples/Hello" --headless --detach --timeout 240 > "$work/app/run.json"
cat "$work/app/run.json"
export ONEAPP_HARNESS_INFO=$(sed -n 's/.*"info":"\([^"]*\)".*/\1/p' "$work/app/run.json" | head -1)
app=$(sed -n 's/.*"pid":\([0-9]*\).*/\1/p' "$work/app/run.json" | head -1)

echo "--- voices (first 3 English)"
$cli call speech '{"voiceLang":"en","voiceLimit":3}' | head -c 400; echo
echo "--- speak, run to the end"
$cli call speech '{"speak":"Hello brave new world","waitMs":10000,"voiceLimit":0,"sinceUtterance":1}' | show
echo "--- speak a long text with a second queued behind it, cancel at once"
long=$(yes 'lorem ipsum dolor sit amet' | head -1200 | tr '\n' ' ')
$cli call speech "{\"speak\":\"$long\",\"voiceLimit\":0}" | show
$cli call speech '{"speak":"And this one waits behind it","cancel":true,"waitMs":5000,"voiceLimit":0,"sinceUtterance":2}' | show
echo "--- speak again after the cancel"
$cli call speech '{"speak":"Back again","waitMs":10000,"voiceLimit":0,"sinceUtterance":3}' | show
$cli call quit '{}' || true
