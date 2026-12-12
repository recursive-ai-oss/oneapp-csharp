#!/bin/sh
# "Open with" on Apple systems. Needs the .NET SDK, Xcode and python3; everything it makes is under the work folder.
#   tools/documents-proof-mac.sh macos [work-dir] [rounds]
#       samples/Notes is installed as an ad-hoc signed bundle with `oneapp install`; each round stops the app, `open -a` gives it a .note file (cold start), then another
#       while it runs (the same process must get it); the app's log says what it received. The bundle is registered with and unregistered from LaunchServices by this script.
#   tools/documents-proof-mac.sh ios [work-dir] [simulator name]
#       the same app is built and installed on a Simulator with `oneapp install --ios`; `simctl openurl` of a .note file starts it with the note, a second one reaches it
#       while it runs; screenshots go to <work-dir>/captures
set -eu

mode=${1:-macos}
root=$(cd "$(dirname "$0")/.." && pwd)
W=${2:-$root/.cache/documents-proof-mac}
mkdir -p "$W/cli" "$W/apps" "$W/captures" "$W/files"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
oa() { dotnet "$W/cli/oneapp.dll" "$@"; }
log() { echo "== $*"; }
LSR=/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister

log "build the tool"
dotnet build "$root/src/OneApp.Cli/OneApp.Cli.csproj" -c Release -o "$W/cli" -v quiet -clp:NoSummary > "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }

if [ "$mode" = macos ]; then
    rounds=${3:-3}
    applog=$W/app.log
    : > "$applog"
    bundle=
    stop_app() { for p in $(ps -axo pid,command | grep "$W/apps" | grep 'MacOS/Notes' | grep -v grep | sed 's/^ *//; s/ .*//'); do kill "$p" 2>/dev/null || true; done; sleep 1; }
    cleanup() {
        stop_app
        if [ -n "$bundle" ]; then "$LSR" -u "$bundle" 2>/dev/null || true; fi
        oa uninstall dev.oneapp.notes --prefix "$W/apps" > /dev/null 2>&1 || true
    }
    trap cleanup EXIT
    log "install the bundle"
    oa install "$root/samples/Notes" --prefix "$W/apps" --no-aot > "$W/install.log" 2>&1 || { tail -5 "$W/install.log"; exit 1; }
    bundle=$(ls -d "$W"/apps/*.app | head -1)
    echo "bundle: $bundle"
    plutil -p "$bundle/Contents/Info.plist" | grep -A8 CFBundleDocumentTypes | head -10
    "$LSR" -f "$bundle"
    wait_for() { # <text> <seconds>
        i=0; until grep -q "$1" "$applog"; do i=$((i + 1)); [ $i -lt $(($2 * 2)) ] || return 1; sleep 0.5; done
    }
    pid_of() { sed -n "s/^\([0-9]*\) document $1 .*/\1/p" "$applog" | head -1; }
    r=1
    while [ $r -le "$rounds" ]; do
        log "round $r: cold start"
        printf 'first note %s\n' "$r" > "$W/files/one-$r.note"
        printf 'second note %s\n' "$r" > "$W/files/two-$r.note"
        stop_app
        # `open` hands its own environment to the app: a long TMPDIR would put the single-instance socket past the system's path limit.
        env -u TMPDIR open -a "$bundle" --stdout "$W/app.out" --stderr "$W/app.err" --env ONEAPP_SAMPLE_LOG="$applog" "$W/files/one-$r.note"
        if ! wait_for "document one-$r.note" 60; then
            echo "round $r: the first note did not arrive"; ps -axo pid,etime,command | grep 'Notes' | grep -v grep | cut -c1-120 || echo "no Notes process"; echo "--- app.out"; head -20 "$W/app.out" 2>&1; echo "--- app.err"; head -20 "$W/app.err" 2>&1
            /usr/bin/log show --last 2m --style compact --predicate 'process == "launchservicesd" OR process == "lsd" OR process == "open"' 2>&1 | tail -25 | cut -c1-240 || true
            exit 1
        fi
        log "round $r: second note while it runs"
        env -u TMPDIR open -a "$bundle" "$W/files/two-$r.note"
        wait_for "document two-$r.note" 30 || { echo "round $r: the second note did not arrive"; exit 1; }
        a=$(pid_of "one-$r.note"); b=$(pid_of "two-$r.note")
        echo "round $r: pids $a $b $([ "$a" = "$b" ] && echo 'same process' || echo 'DIFFERENT processes')"
        [ "$a" = "$b" ] || exit 1
        r=$((r + 1))
    done
    cat "$applog"
    log "uninstall (the trap unregisters the bundle and removes the install)"
else
    sim=${3:-iPhone 17}
    cleanup() { xcrun simctl terminate "$udid" dev.oneapp.notes 2>/dev/null || true; xcrun simctl uninstall "$udid" dev.oneapp.notes 2>/dev/null || true; }
    log "install on the Simulator ($sim)"
    printf 'first note\n' > "$W/files/one.note"
    printf 'second note\n' > "$W/files/two.note"
    udid=$(xcrun simctl list devices | grep -F "$sim (" | head -1 | sed 's/.*(\([0-9A-F-]\{36\}\)).*/\1/')
    echo "simulator $udid"
    trap cleanup EXIT
    xcrun simctl boot "$udid" 2>/dev/null || true
    oa install "$root/samples/Notes" --ios --simulator "$udid" --no-harness
    xcrun simctl terminate "$udid" dev.oneapp.notes 2>/dev/null || true
    log "open a note: simctl openurl (the system picks the app from its declared document types)"
    xcrun simctl openurl "$udid" "file://$W/files/one.note"
    sleep 6
    xcrun simctl io "$udid" screenshot "$W/captures/ios-one-6s.png"
    sleep 14
    xcrun simctl io "$udid" screenshot "$W/captures/ios-one.png"
    log "open another while it runs"
    xcrun simctl openurl "$udid" "file://$W/files/two.note"
    sleep 5
    xcrun simctl io "$udid" screenshot "$W/captures/ios-two.png"
fi
