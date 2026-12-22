# Times Enter and paste in a 15,000-line kit Textarea in a real window (a nested compositor of its own), and counts what the window is told changed.
#   measure.sh <artifacts dir> <label> <cpu|gpu>
# Each timed call is a whole `oneapp` process (about the cost of `status`, reported first), so compare the numbers with that baseline.
# The window system's damage per present is read from the protocol trace (WAYLAND_DEBUG) of the app.
set -u
. "$(dirname "$0")/../safe-session.sh"
ART=$1; LABEL=$2; MODE=$3
export PATH=~/dotnet10:$PATH DOTNET_ROOT=~/dotnet10 DOTNET_CLI_TELEMETRY_OPTOUT=1
OUT=$PWD/out/$LABEL; mkdir -p $OUT; N=$(mktemp -d /tmp/ttm.XXXXXX); mkdir -p $N/run $N/home $N/config $N/data $N/state $N/cache; chmod 700 $N/run
cat > $N/inner.sh <<'IN'
set -u
CLI="dotnet $ART/bin/OneApp.Cli/debug/oneapp.dll"
INFO=$OUT/h.info; rm -f $INFO
o() { timeout 60 $CLI "$@" --app $INFO 2>&1 | cut -c1-300; }
ms() { local a=$(date +%s%N); "$@" >/dev/null 2>&1; local b=$(date +%s%N); echo $(( (b-a)/1000000 )); }
stats() { sort -n | awk '{a[NR]=$1; s+=$1} END{printf "n=%d min=%d median=%d max=%d mean=%.1f ms\n", NR, a[1], a[int((NR+1)/2)], a[NR], s/NR}'; }
kwin_wayland --virtual --socket ttk --width 1280 --height 800 --no-lockscreen > $OUT/kwin.log 2>&1 & KW=$!
for i in $(seq 1 100); do [ -S $XDG_RUNTIME_DIR/ttk ] && break; sleep 0.1; done
export WAYLAND_DISPLAY=ttk
[ "$MODE" = cpu ] && export ONEAPP_PRESENTER=cpu
export ONEAPP_HARNESS=unix:$N/h.sock ONEAPP_HARNESS_INFO=$INFO
WAYLAND_DEBUG=client dotnet $ART/bin/TextTiming/debug/TextTiming.dll > $OUT/app.log 2>&1 & AP=$!
for i in $(seq 1 120); do $CLI query body --app $INFO >/dev/null 2>&1 && break; sleep 0.5; done
sleep 2
echo "== presenter: $(o status | sed -n 's/.*"presenter":"\([a-z]*\)".*/\1/p') lines=15000"
echo "== status call (baseline, a process start and a round trip): $(for i in 1 2 3 4 5 6 7 8 9 10; do ms $CLI status --app $INFO; done | stats)"
o click '#ed' >/dev/null; o press 'Ctrl+Home' >/dev/null; sleep 1
echo "== Enter at the top: $(for i in $(seq 1 20); do ms $CLI press Enter --app $INFO; done | stats)"
echo "== Enter mid-text: $(o press 'Ctrl+Home' >/dev/null; o press ArrowDown >/dev/null; for i in $(seq 1 20); do ms $CLI press Enter --app $INFO; done | stats)"
o call clipboard "{\"set\":\"$(printf 'pasted line %s\\n' $(seq 1 200))\"}" >/dev/null
echo "== Ctrl+V of 200 lines: $(for i in $(seq 1 10); do ms $CLI press Ctrl+V --app $INFO; done | stats)"
echo "== typing 'a': $(for i in $(seq 1 20); do ms $CLI type a --app $INFO; done | stats)"
# Caret blink with a focused field: the presents the window gets in 6 s and the area they said changed.
sleep 1; L0=$(wc -l < $OUT/app.log); f0=$(o status | sed -n 's/.*"presentedFrames":\([0-9]*\).*/\1/p'); sleep 6; f1=$(o status | sed -n 's/.*"presentedFrames":\([0-9]*\).*/\1/p')
tail -n +$L0 $OUT/app.log | grep -E 'damage_buffer|damage\(' | head -400 | awk -F'[(,)]' '/damage_buffer/{n++; a+=$4*$5} /wl_surface@[0-9]+\.damage\(/{m++; b+=$4*$5} END{printf "== caret blink, 6 s: %s presents; damage_buffer rects=%d total %d px (%d px/rect), damage rects=%d total %d px\n", "'"$((f1-f0))"'", n, a, (n?a/n:0), m, b}'
echo "== window size: $(o status | sed -n 's/.*"viewport":{\([^}]*\)}.*/\1/p')"
c0=$(awk '{print $14+$15}' /proc/$AP/stat); sleep 10; echo "idle cpu ticks/10s (focused field, blinking caret): $(( $(awk '{print $14+$15}' /proc/$AP/stat)-c0 ))"
o capture --out $OUT/use.png >/dev/null
kill $AP; sleep 1; kill $KW; true
IN
env -i PATH=/usr/local/bin:/usr/bin:/bin:$HOME/dotnet10 LANG=C.UTF-8 HOME=$N/home TMPDIR=$N/run XDG_DATA_DIRS=/usr/local/share:/usr/share XDG_CONFIG_DIRS=/etc/xdg \
  XDG_RUNTIME_DIR=$N/run XDG_CONFIG_HOME=$N/config XDG_DATA_HOME=$N/data XDG_STATE_HOME=$N/state XDG_CACHE_HOME=$N/cache \
  XDG_CURRENT_DESKTOP=KDE XDG_SESSION_TYPE=wayland DOTNET_ROOT=$HOME/dotnet10 KWIN_WAYLAND_NO_PERMISSION_CHECKS=1 \
  ART=$ART OUT=$OUT N=$N MODE=$MODE dbus-run-session -- bash $N/inner.sh 2>&1 | grep -E '^(==|idle)'
session_dir_remove "$N"
