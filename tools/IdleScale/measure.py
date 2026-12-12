#!/usr/bin/env python3
"""Idle and per-frame cost of a real window at several page sizes.

Starts the Contacts sample (a Debug build, so the development listener is on) once per size and
presenter, drives it over its Unix socket the way the `oneapp` tool does, and reads the process's
own CPU time from /proc. Run it under a display server (X11 or Wayland) that the job owns.

  measure.py <Contacts.dll> <out.json> [--rows 1000,20000,100000] [--presenters gpu,cpu] [--idle 60]
"""
import json, os, socket, subprocess, sys, time

TICK = os.sysconf("SC_CLK_TCK")


class Mcp:
    def __init__(self, path):
        self.s = socket.socket(socket.AF_UNIX)
        self.s.connect(path)
        self.f = self.s.makefile("rwb", buffering=0)
        self.id = 0
        self.rpc("initialize", {"protocolVersion": "2024-11-05", "capabilities": {}, "clientInfo": {"name": "idle-scale", "version": "1"}})
        self.f.write(b'{"jsonrpc":"2.0","method":"notifications/initialized"}\n')

    def rpc(self, method, params):
        self.id += 1
        self.f.write(json.dumps({"jsonrpc": "2.0", "id": self.id, "method": method, "params": params}).encode() + b"\n")
        while True:
            line = self.f.readline()
            if not line:
                raise RuntimeError("connection closed")
            m = json.loads(line)
            if m.get("id") == self.id:
                return m

    def call(self, verb, **args):
        m = self.rpc("tools/call", {"name": verb, "arguments": args})
        if "error" in m:
            raise RuntimeError(m["error"])
        r = m["result"]
        text = r["content"][0].get("text", "")
        if r.get("isError"):
            raise RuntimeError(f"{verb}: {text}")
        try:
            return json.loads(text)
        except ValueError:
            return text


def cpu_s(pid):
    with open(f"/proc/{pid}/stat") as f:
        p = f.read().rsplit(")", 1)[1].split()
    return (int(p[11]) + int(p[12])) / TICK


def threads(pid):
    """CPU seconds per thread, keyed by 'tid name'."""
    out = {}
    for t in os.listdir(f"/proc/{pid}/task"):
        try:
            with open(f"/proc/{pid}/task/{t}/stat") as f:
                p = f.read()
            name = p[p.index("(") + 1:p.rindex(")")]
            q = p.rsplit(")", 1)[1].split()
            out[f"{t} {name}"] = (int(q[11]) + int(q[12])) / TICK
        except OSError:
            pass
    return out


def rss_mb(pid, key="VmRSS"):
    with open(f"/proc/{pid}/status") as f:
        for l in f:
            if l.startswith(key):
                return int(l.split()[1]) / 1024
    return 0


def gpu_mb():
    try:
        out = subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"], capture_output=True, text=True, timeout=10).stdout
        return float(out.split()[0])
    except Exception:
        return None


def load():
    return open("/proc/loadavg").read().split()[0]


def phase(m, pid, name, fn, res):
    f0 = m.call("status")["presentedFrames"]
    c0 = cpu_s(pid)
    l0 = load()
    th0 = threads(pid)
    t0 = time.time()
    n = fn()
    wall = time.time() - t0
    c1 = cpu_s(pid)
    f1 = m.call("status")["presentedFrames"]
    r = {"wall_s": round(wall, 2), "cpu_ms": round((c1 - c0) * 1000), "frames": f1 - f0, "load_before": l0, "load_after": load()}
    if n:
        r["ops"] = n
        r["cpu_ms_per_op"] = round((c1 - c0) * 1000 / n, 2)
        if f1 > f0:
            r["cpu_ms_per_frame"] = round((c1 - c0) * 1000 / (f1 - f0), 2)
    th1 = threads(pid)
    top = sorted(((round((th1[k] - th0.get(k, 0)) * 1000), k) for k in th1), reverse=True)[:4]
    r["top_threads_ms"] = [f"{k}: {v}" for v, k in top if v > 0]
    res[name] = r
    print(name, r, flush=True)


def run(dll, rows, presenter, idle, workdir):
    sock = os.path.join(os.environ.get("TMPDIR", "/tmp"), f"is{os.getpid()}-{rows}{presenter}.sock")
    if os.path.exists(sock):
        os.remove(sock)
    args = ([] if not dll.endswith(".dll") else ["dotnet"]) + [dll, "--rows", str(rows), "--mode", "table"] + (["--cpu"] if presenter == "cpu" else [])
    env = dict(os.environ, ONEAPP_HARNESS="unix:" + sock)
    g0 = gpu_mb()
    p = subprocess.Popen(args, env=env, stdout=open(os.path.join(workdir, f"app-{rows}-{presenter}.log"), "w"), stderr=subprocess.STDOUT)
    res = {"rows": rows, "presenter": presenter, "pid": p.pid, "load_start": load()}
    try:
        for _ in range(300):
            if os.path.exists(sock):
                break
            time.sleep(0.1)
        time.sleep(0.5)
        m = Mcp(sock)
        t0 = time.time()
        m.call("wait", selector="#search", timeoutMs=120000)
        res["startup_s"] = round(time.time() - t0, 1)
        st = m.call("status")
        res["status"] = {k: st.get(k) for k in ("backend", "gpu", "presenter", "presenterReason", "presenterDetail", "viewport")}
        time.sleep(5)
        res["rss_mb_after_start"] = round(rss_mb(p.pid))
        res["gpu_mb_delta_after_start"] = None if g0 is None else gpu_mb() - g0
        os.makedirs(os.path.join(workdir, "captures"), exist_ok=True)

        phase(m, p.pid, "idle", lambda: time.sleep(idle) or 0, res)

        m.call("click", selector="#search")
        time.sleep(1)
        phase(m, p.pid, "caret_idle_10s", lambda: time.sleep(10) or 0, res)

        def typing():
            for _ in range(10):
                m.call("type", text="abcdefghijklmnopqrst", clear=True)
            return 200
        typing()
        phase(m, p.pid, "type_chars", typing, res)

        m.call("press", keys="Tab")
        time.sleep(1)
        def scroll():
            for i in range(200):
                m.call("wheel", x=450, y=300, dy=3 if i % 40 < 20 else -3)
            return 200
        scroll()
        phase(m, p.pid, "scroll_wheel_200", scroll, res)

        def hover():
            for i in range(200):
                m.call("hover", x=100 + (i * 37) % 700, y=150 + (i * 53) % 420)
            return 200
        hover()
        perf = None
        if os.environ.get("IDLESCALE_PERF"):
            perf = subprocess.Popen(["perf", "record", "-F", "1999", "-g", "-o", os.path.join(workdir, f"perf-{rows}-{presenter}.data"), "-p", str(p.pid)], stderr=subprocess.DEVNULL)
            time.sleep(1)
        phase(m, p.pid, "hover_200", hover, res)
        if perf:
            perf.send_signal(2)
            perf.wait()

        phase(m, p.pid, "idle_after_10s", lambda: time.sleep(10) or 0, res)
        res["rss_mb_end"] = round(rss_mb(p.pid))
        res["rss_peak_mb"] = round(rss_mb(p.pid, "VmHWM"))
        res["gpu_mb_delta_end"] = None if g0 is None else gpu_mb() - g0
        res["load_end"] = load()
        res["capture"] = None
        try:
            cap = os.path.join(workdir, "captures", f"{rows}-{presenter}.png")
            m.call("capture", path=cap, source="window")
            res["capture"] = cap
        except Exception as e:
            res["capture_error"] = str(e)
        try:
            m.call("quit")
        except Exception:
            pass
    finally:
        try:
            p.wait(timeout=10)
        except Exception:
            p.kill()
    return res


def main():
    a = sys.argv[1:]
    dll, out = a[0], a[1]
    opt = lambda n, d: a[a.index(n) + 1] if n in a else d
    rows = [int(x) for x in opt("--rows", "1000,20000,100000").split(",")]
    pres = opt("--presenters", "gpu,cpu").split(",")
    idle = int(opt("--idle", "60"))
    work = os.path.dirname(os.path.abspath(out))
    os.makedirs(work, exist_ok=True)
    results = []
    for p in pres:
        for r in rows:
            try:
                results.append(run(dll, r, p, idle, work))
            except Exception as e:
                results.append({"rows": r, "presenter": p, "error": repr(e)})
                print("FAILED", r, p, e, flush=True)
            json.dump(results, open(out, "w"), indent=1)


main()
