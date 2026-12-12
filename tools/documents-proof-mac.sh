#!/bin/sh
# "Open with" on Apple systems. Needs the .NET SDK, Xcode and python3; everything it makes is under the work folder.
#   tools/documents-proof-mac.sh macos [work-dir]   samples/Notes is installed as an ad-hoc signed bundle with `oneapp install`; `open -a` gives it a .note file (cold start),
#                                                   then another while it runs (the same process gets it); the app's log says what it received
#   tools/documents-proof-mac.sh ios [work-dir] [simulator name]
#                                                   the same app is built and installed on a Simulator with `oneapp install --ios`; `simctl openurl` of a .note file
#                                                   starts it with the note, a second one reaches it while it runs; screenshots go to <work-dir>/captures
set -eu

mode=${1:-macos}
root=$(cd "$(dirname "$0")/.." && pwd)
W=${2:-$root/.cache/documents-proof-mac}
mkdir -p "$W/cli" "$W/apps" "$W/captures" "$W/files"
[ -d "$root/.nodefeed" ] && export RestoreAdditionalProjectSources="$root/.nodefeed"
oa() { dotnet "$W/cli/oneapp.dll" "$@"; }
log() { echo "== $*"; }
printf 'first note\n' > "$W/files/one.note"
printf 'second note\n' > "$W/files/two.note"

log "build the tool"
dotnet build "$root/src/OneApp.Cli/OneApp.Cli.csproj" -c Release -o "$W/cli" -v quiet -clp:NoSummary > "$W/build.log" 2>&1 || { tail -20 "$W/build.log"; exit 1; }

if [ "$mode" = macos ]; then
    applog=$W/app.log
    : > "$applog"
    cleanup() { for p in $(sed -n 's/ .*//p' "$applog" | sort -u); do kill "$p" 2>/dev/null || true; done; }
    trap cleanup EXIT
    log "install the bundle"
    oa install "$root/samples/Notes" --prefix "$W/apps" --no-aot
    bundle=$W/apps/OneApp\ Notes.app
    [ -d "$bundle" ] || bundle=$(ls -d "$W"/apps/*.app | head -1)
    echo "bundle: $bundle"
    plutil -p "$bundle/Contents/Info.plist" | grep -A12 CFBundleDocumentTypes | head -16
    plutil -p "$bundle/Contents/Info.plist" | grep -A8 UTExportedTypeDeclarations | head -12
    # LaunchServices learns of a bundle the moment it is registered; do it explicitly so the first open does not race the install.
    /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$bundle" 2>/dev/null || true
    sleep 2
    log "open a note with the app (cold start)"
    # The first launch of a bundle the system has not seen can take a while (it is checked before it runs).
    open -a "$bundle" --env ONEAPP_SAMPLE_LOG="$applog" "$W/files/one.note"
    i=0; until grep -q 'document one.note' "$applog"; do i=$((i + 1)); [ $i -lt 600 ] || { echo "the note did not arrive"; ps -axo pid,etime,command | grep '[M]acOS/Notes' || echo "no Notes process"; exit 1; }; sleep 0.5; done
    echo "arrived after $((i / 2)) s"
    log "open another while it runs"
    open -a "$bundle" "$W/files/two.note"
    i=0; until grep -q 'document two.note' "$applog"; do i=$((i + 1)); [ $i -lt 60 ] || { echo "the second note did not arrive"; exit 1; }; sleep 0.5; done
    cat "$applog"
    echo "processes that logged: $(sed -n 's/ .*//p' "$applog" | sort -u | wc -l | tr -d ' ')"
    log "uninstall"
    oa uninstall dev.oneapp.notes --prefix "$W/apps" || true
else
    sim=${3:-iPhone 16}
    log "install on the Simulator ($sim)"
    oa install "$root/samples/Notes" --ios --simulator "$sim" --no-harness
    udid=$(xcrun simctl list devices | grep -F "$sim (" | head -1 | sed 's/.*(\([0-9A-F-]\{36\}\)).*/\1/')
    echo "simulator $udid"
    xcrun simctl terminate "$udid" dev.oneapp.notes 2>/dev/null || true
    log "open a note: simctl openurl (the system picks the app from its declared document types)"
    xcrun simctl openurl "$udid" "file://$W/files/one.note"
    sleep 6
    xcrun simctl io "$udid" screenshot "$W/captures/ios-one.png"
    log "open another while it runs"
    xcrun simctl openurl "$udid" "file://$W/files/two.note"
    sleep 4
    xcrun simctl io "$udid" screenshot "$W/captures/ios-two.png"
    xcrun simctl terminate "$udid" dev.oneapp.notes 2>/dev/null || true
    xcrun simctl uninstall "$udid" dev.oneapp.notes
fi
