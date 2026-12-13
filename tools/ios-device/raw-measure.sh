#!/bin/bash
# Measures a page of raw form controls twice on one simulator device: in the OneApp build of samples/RawControls (with the page swapped in) through its harness, and
# in the simulator's own Safari, and prints both beside each other with the font each one used.
#   tools/ios-device/raw-measure.sh PAGE.html [name ...]      names are the page's data-n values (default text16 date16 select16 text24)
set -u
PAGE=$(cd "$(dirname "$1")" && pwd)/$(basename "$1"); shift
. "$(dirname "$0")/env.sh"
NAMES=${*:-text16 date16 select16 text24}
dotnet build src/OneApp.Cli/OneApp.Cli.csproj -c Release -m:4 -v q -clp:NoSummary > "$T/out/cli-build.log" 2>&1 || { tail -20 "$T/out/cli-build.log"; exit 1; }
cp "$PAGE" samples/RawControls/Page.html
xcrun simctl boot "$DEVICE" 2> /dev/null; xcrun simctl bootstatus "$DEVICE" -b > /dev/null 2>&1
$ONEAPP install samples/RawControls --ios --simulator "$DEVICE" > "$T/out/install.json" 2> "$T/out/install.err" || { tail -20 "$T/out/install.err"; exit 1; }
BID=dev.recursiveai.oneapp.rawcontrols
xcrun simctl launch "$DEVICE" $BID > /dev/null; sleep 8
INFO=$(xcrun simctl get_app_container "$DEVICE" $BID data)/Documents/oneapp-harness.json
ls -la "$INFO"
echo "=== in the app"
for n in $NAMES; do
  echo "--- $n"
  $ONEAPP query "[data-n=$n]" --app "$INFO" | python3 -c 'import json,sys; m=json.load(sys.stdin)["matches"][0]; print("bounds", m["bounds"])'
  $ONEAPP computed-style --selector "[data-n=$n]" --properties '["font-family","font-size","line-height","padding-top","padding-left","border-top-width","width","height"]' --app "$INFO" | head -c 600; echo
  $ONEAPP fonts --selector "[data-n=$n]" --app "$INFO" | head -c 600; echo
done
echo "=== Safari"
python3 - "$PAGE" "$DEVICE" <<'PY'
import http.server, json, subprocess, sys, threading
page = open(sys.argv[1], encoding="utf-8").read(); udid = sys.argv[2]
script = ("<script>addEventListener('load',function(){var out={dpr:devicePixelRatio,w:innerWidth,items:{}};document.querySelectorAll('[data-n]').forEach(function(e){var r=e.getBoundingClientRect(),c=getComputedStyle(e);"
          "out.items[e.dataset.n]={w:r.width,h:r.height,family:c.fontFamily,size:c.fontSize,lh:c.lineHeight,pad:c.padding,bw:c.borderTopWidth}});fetch('/log',{method:'POST',body:JSON.stringify(out)})})</script>")
body = (page.replace("</body>", script + "</body>") if "</body>" in page else page + script).encode()
got, done = {}, threading.Event()
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        self.send_response(200); self.send_header("Content-Type", "text/html; charset=utf-8"); self.send_header("Content-Length", str(len(body))); self.end_headers(); self.wfile.write(body)
    def do_POST(self):
        got["j"] = json.loads(self.rfile.read(min(int(self.headers.get("Content-Length", "0")), 1 << 20)).decode()); self.send_response(204); self.end_headers(); done.set()
    def log_message(self, *x): pass
srv = http.server.ThreadingHTTPServer(("127.0.0.1", 0), H); threading.Thread(target=srv.serve_forever, daemon=True).start()
subprocess.run(["xcrun", "simctl", "openurl", udid, f"http://127.0.0.1:{srv.server_address[1]}/"], timeout=60)
print("measured" if done.wait(90) else "Safari did not answer")
srv.shutdown(); subprocess.run(["xcrun", "simctl", "terminate", udid, "com.apple.mobilesafari"])
j = got.get("j", {"items": {}}); print("dpr", j.get("dpr"), "width", j.get("w"))
for n in sys.argv[3:] or ["text16", "date16", "select16", "text24"]:
    print(n, json.dumps(j["items"].get(n)))
PY
git checkout -- samples/RawControls/Page.html 2> /dev/null || true
