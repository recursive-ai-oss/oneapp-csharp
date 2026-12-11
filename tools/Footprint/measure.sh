# Measures one page through the harness. Run from the repository root, after building tools/Footprint and src/OneApp.Cli.
#   measure.sh <artifacts dir> <label> <page spec> [idle trim ms]
# Prints one line per number: start (to the first answered query), RSS at each step, a keystroke end to end, idle CPU with a field focused.
set -u
ART=$1; LABEL=$2; PAGE=$3; TRIM=${4:-}
export PATH=~/dotnet10:$PATH DOTNET_ROOT=~/dotnet10 DOTNET_CLI_TELEMETRY_OPTOUT=1
unset DBUS_SESSION_BUS_ADDRESS WAYLAND_DISPLAY XDG_RUNTIME_DIR DISPLAY
OUT=$PWD/out; mkdir -p $OUT; INFO=$OUT/$LABEL.info; rm -f $INFO
CLI="dotnet $ART/bin/OneApp.Cli/debug/oneapp.dll"
now() { date +%s%N; }
ms() { echo $(( ($(now) - $1) / 1000000 )); }
cpu() { awk '{print $14+$15}' /proc/$P/stat; }
rss() { echo $(( $(awk '/VmRSS/{print $2}' /proc/$P/status) / 1024 )); }
o() { $CLI "$@" --app $INFO 2>&1; }
T() { t=$(now); o "$@" >$OUT/last.txt; echo $(ms $t); }
echo "run label=$LABEL page=$PAGE trim=${TRIM:-default} host=$(hostname -s | tr a-z A-Z | sed 's/.*/node/') cores=$(nproc) load_before=$(cut -d' ' -f1-3 /proc/loadavg) date=$(date -u +%FT%TZ)"
t0=$(now)
env ONEAPP_BACKEND=headless ONEAPP_HARNESS=unix:/tmp/fp$LABEL.sock ONEAPP_HARNESS_INFO=$INFO PAGE=$PAGE ${TRIM:+IDLETRIM=$TRIM} nohup dotnet $ART/bin/Footprint/debug/Footprint.dll > $OUT/$LABEL.log 2>&1 &
P=$!
for i in $(seq 1 600); do o query body >/dev/null 2>&1 && break; sleep 0.1; done
echo "pid=$P start_to_query_ms=$(ms $t0) rss_mb_start=$(rss)"
base=$(T status); echo "cli_roundtrip_ms(status)=$base"
case "${PAGE%%:*}" in
  rows) o click '#f' >/dev/null; echo "type_ms=$(T type 'abc') (minus cli $base)"; o call wheel '{"selector":"#sc","dy":300}' >/dev/null; echo "wheel_ms=$(T call wheel '{"selector":"#sc","dy":300}')";;
  doc) o click 'p' >/dev/null; o press ctrl+End >/dev/null; echo "type_ms=$(T type 'x')"; echo "type2_ms=$(T type 'y')";;
  area) o click '#ta' >/dev/null; o press ctrl+End >/dev/null; echo "type_ms=$(T type 'x')"; echo "type2_ms=$(T type 'y')";;
  *) o click '#f' >/dev/null; echo "type_ms=$(T type 'abc')";;
esac
echo "rss_mb_after_interaction=$(rss)"
o capture --out $OUT/$LABEL.png >/dev/null
sleep 2; c0=$(cpu); sleep 10; c1=$(cpu); echo "idle_cpu_ticks_10s_focused=$((c1-c0)) (100/s) rss_mb=$(rss) cpu_total_ticks=$(cpu)"
# Wait past the default trim delay, then look again.
sleep 8; echo "rss_mb_after_wait=$(rss)"; c0=$(cpu); sleep 10; echo "idle_cpu_ticks_10s_after_trim=$(( $(cpu)-c0 ))"
echo "type_after_trim_ms=$(T type 'z') rss_mb=$(rss)"
echo "load_after=$(cut -d' ' -f1-3 /proc/loadavg)"
kill $P 2>/dev/null; wait $P 2>/dev/null; true
