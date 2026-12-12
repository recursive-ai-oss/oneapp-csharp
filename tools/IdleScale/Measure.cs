// Idle and per-frame cost of a real window at several page sizes. Run with `dotnet run Measure.cs -- <Contacts executable> <out.json> [options]` under a
// display server (or Windows desktop session) the job owns. It starts the Contacts sample (a build with the development listener; on macOS only the GPU presenter exists) once per size and
// presenter, drives it over the listener as the `oneapp` tool does, and reads the process's own CPU time from the operating system.
//
//   --rows 1000,20000,100000   page sizes          --presenters gpu,cpu   which presenters (cpu adds --cpu to the sample)
//   --idle 60                  seconds of idle      --perf                 Linux: record a perf profile of the hover phase
//   --mode table               the sample's page: table, list, variable or plain
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

var a = args;
string exe = a[0], outPath = a[1];
string Opt(string n, string d) => Array.IndexOf(a, n) is var i and >= 0 && i + 1 < a.Length ? a[i + 1] : d;
var rows = Opt("--rows", "1000,20000,100000").Split(',').Select(int.Parse).ToArray();
var presenters = Opt("--presenters", "gpu,cpu").Split(',');
var idle = int.Parse(Opt("--idle", "60"));
var perf = a.Contains("--perf");
var work = Path.GetDirectoryName(Path.GetFullPath(outPath))!;
Directory.CreateDirectory(work);
Directory.CreateDirectory(Path.Combine(work, "captures"));

var results = new JsonArray();
_ = Load();
foreach (var presenter in presenters)
{
    if (presenter == "cpu" && OperatingSystem.IsMacOS())
    {
        Console.WriteLine("skipping cpu: the Cocoa backend has no CPU presenter");
        continue;
    }

    foreach (var n in rows)
    {
        try
        {
            results.Add((JsonNode?)Run(n, presenter));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAILED {n} {presenter}: {ex.Message}");
            results.Add((JsonNode?)new JsonObject { ["rows"] = n, ["presenter"] = presenter, ["error"] = ex.ToString() });
        }

        File.WriteAllText(outPath, results.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}

JsonObject Run(int n, string presenter)
{
    // A Unix socket path must fit sun_path (104 bytes on macOS), where the per-user temp folder is already long.
    var sock = Path.Combine(OperatingSystem.IsWindows() ? Path.GetTempPath() : "/tmp", $"is{Environment.ProcessId}-{n}{presenter[0]}.sock");
    File.Delete(sock);
    var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    psi.ArgumentList.Add("--rows");
    psi.ArgumentList.Add(n.ToString());
    psi.ArgumentList.Add("--mode");
    psi.ArgumentList.Add(Opt("--mode", "table"));
    if (presenter == "cpu")
    {
        psi.ArgumentList.Add("--cpu");
    }

    psi.Environment["ONEAPP_HARNESS"] = "unix:" + sock;
    var log = new StreamWriter(Path.Combine(work, $"app-{n}-{presenter}.log")) { AutoFlush = true };
    using var p = Process.Start(psi)!;
    p.OutputDataReceived += (_, e) => { lock (log) { log.WriteLine(e.Data); } };
    p.ErrorDataReceived += (_, e) => { lock (log) { log.WriteLine(e.Data); } };
    p.BeginOutputReadLine();
    p.BeginErrorReadLine();
    var res = new JsonObject { ["rows"] = n, ["presenter"] = presenter, ["pid"] = p.Id };
    try
    {
        for (var i = 0; i < 300 && !File.Exists(sock); i++)
        {
            Thread.Sleep(100);
        }

        Thread.Sleep(500);
        using var m = new Mcp(sock);
        m.Call("wait", new JsonObject { ["selector"] = "#search", ["timeoutMs"] = 120000 });
        var st = m.Call("status");
        res["status"] = new JsonObject { ["backend"] = st["backend"]?.DeepClone(), ["presenter"] = st["presenter"]?.DeepClone(), ["presenterReason"] = st["presenterReason"]?.DeepClone(), ["presenterDetail"] = st["presenterDetail"]?.DeepClone() };
        Thread.Sleep(5000);
        res["rss_mb_after_start"] = Mb(p);

        Phase(m, p, "idle", () => { Thread.Sleep(idle * 1000); return 0; }, res);
        m.Call("click", new JsonObject { ["selector"] = "#search" });
        Thread.Sleep(1000);
        Phase(m, p, "caret_idle_10s", () => { Thread.Sleep(10_000); return 0; }, res);

        int Typing()
        {
            for (var i = 0; i < 10; i++)
            {
                m.Call("type", new JsonObject { ["text"] = "abcdefghijklmnopqrst", ["clear"] = true });
            }

            return 200;
        }

        Typing();
        Phase(m, p, "type_chars", Typing, res);
        m.Call("press", new JsonObject { ["keys"] = "Tab" });
        Thread.Sleep(1000);

        int Scroll()
        {
            for (var i = 0; i < 200; i++)
            {
                m.Call("wheel", new JsonObject { ["x"] = 450, ["y"] = 300, ["dy"] = i % 40 < 20 ? 3 : -3 });
            }

            return 200;
        }

        Scroll();
        Phase(m, p, "scroll_wheel_200", Scroll, res);

        int Hover()
        {
            for (var i = 0; i < 200; i++)
            {
                m.Call("hover", new JsonObject { ["x"] = 100 + (i * 37) % 700, ["y"] = 150 + (i * 53) % 420 });
            }

            return 200;
        }

        Hover();
        Process? rec = null;
        if (perf && OperatingSystem.IsLinux())
        {
            rec = Process.Start("perf", $"record -F 1999 -g -o {Path.Combine(work, $"perf-{n}-{presenter}.data")} -p {p.Id}");
            Thread.Sleep(1000);
        }

        Phase(m, p, "hover_200", Hover, res);
        if (rec is not null)
        {
            Process.Start("kill", $"-INT {rec.Id}")!.WaitForExit();
            rec.WaitForExit();
        }

        Phase(m, p, "idle_after_10s", () => { Thread.Sleep(10_000); return 0; }, res);
        res["rss_mb_end"] = Mb(p);
        try
        {
            var cap = Path.Combine(work, "captures", $"{n}-{presenter}.png");
            m.Call("capture", new JsonObject { ["path"] = cap, ["source"] = "window" });
            res["capture"] = cap;
        }
        catch (Exception ex)
        {
            res["capture_error"] = ex.Message;
        }

        try
        {
            m.Call("quit");
        }
        catch (Exception)
        {
        }
    }
    finally
    {
        if (!p.WaitForExit(10_000))
        {
            p.Kill(true);
        }
    }

    return res;
}

static double Mb(Process p)
{
    p.Refresh();
    return Math.Round(p.WorkingSet64 / 1048576.0);
}

// The machine's load: the 1-minute load average on Linux and macOS, the share of all processors that were busy since the previous call (percent) on Windows.
static string Load()
{
    if (File.Exists("/proc/loadavg"))
    {
        return File.ReadAllText("/proc/loadavg").Split(' ')[0];
    }

    if (OperatingSystem.IsMacOS())
    {
        using var q = Process.Start(new ProcessStartInfo("sysctl", "-n vm.loadavg") { RedirectStandardOutput = true })!;
        var t = q.StandardOutput.ReadToEnd().Trim('{', ' ', '\n').Split(' ');
        q.WaitForExit();
        return t[0];
    }

    if (OperatingSystem.IsWindows() && Win.GetSystemTimes(out var idle, out var kernel, out var user))
    {
        var di = idle - Win.LastIdle;
        var dt = kernel + user - Win.LastBusy;
        Win.LastIdle = idle;
        Win.LastBusy = kernel + user;
        return dt > 0 ? $"{Math.Round(100.0 * (dt - di) / dt)}%" : "n/a";
    }

    return "n/a";
}

static Dictionary<string, double> Threads(int pid)
{
    var d = new Dictionary<string, double>();
    if (!Directory.Exists($"/proc/{pid}/task"))
    {
        return d;
    }

    var tick = 100.0;
    foreach (var t in Directory.GetDirectories($"/proc/{pid}/task"))
    {
        try
        {
            var s = File.ReadAllText(Path.Combine(t, "stat"));
            var name = s[(s.IndexOf('(') + 1)..s.LastIndexOf(')')];
            var q = s[(s.LastIndexOf(')') + 2)..].Split(' ');
            d[$"{Path.GetFileName(t)} {name}"] = (long.Parse(q[11]) + long.Parse(q[12])) / tick * 1000;
        }
        catch (IOException)
        {
        }
    }

    return d;
}

void Phase(Mcp m, Process p, string name, Func<int> fn, JsonObject res)
{
    p.Refresh();
    var f0 = m.Call("status")["presentedFrames"]!.GetValue<long>();
    var c0 = p.TotalProcessorTime.TotalMilliseconds;
    var th0 = Threads(p.Id);
    var l0 = Load();
    var t0 = Stopwatch.StartNew();
    var ops = fn();
    var wall = t0.Elapsed.TotalSeconds;
    p.Refresh();
    var c1 = p.TotalProcessorTime.TotalMilliseconds;
    var f1 = m.Call("status")["presentedFrames"]!.GetValue<long>();
    var r = new JsonObject { ["wall_s"] = Math.Round(wall, 2), ["cpu_ms"] = Math.Round(c1 - c0), ["frames"] = f1 - f0, ["load_before"] = l0, ["load_after"] = Load() };
    if (ops > 0)
    {
        r["ops"] = ops;
        r["cpu_ms_per_op"] = Math.Round((c1 - c0) / ops, 2);
        if (f1 > f0)
        {
            r["cpu_ms_per_frame"] = Math.Round((c1 - c0) / (f1 - f0), 2);
        }
    }

    var th1 = Threads(p.Id);
    var top = th1.Select(kv => (Ms: Math.Round(kv.Value - th0.GetValueOrDefault(kv.Key)), kv.Key)).Where(x => x.Ms > 0).OrderByDescending(x => x.Ms).Take(4).Select(x => $"{x.Key}: {x.Ms}");
    r["top_threads_ms"] = new JsonArray(top.Select(s => (JsonNode)s).ToArray());
    res[name] = r;
    Console.WriteLine($"{name} {r.ToJsonString()}");
}

sealed class Mcp : IDisposable
{
    private readonly Socket _s = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
    private readonly StreamReader _r;
    private readonly Stream _w;
    private int _id;

    public Mcp(string path)
    {
        _s.Connect(new UnixDomainSocketEndPoint(path));
        var ns = new NetworkStream(_s);
        _r = new StreamReader(ns);
        _w = ns;
        Rpc("initialize", new JsonObject { ["protocolVersion"] = "2024-11-05", ["capabilities"] = new JsonObject(), ["clientInfo"] = new JsonObject { ["name"] = "idle-scale", ["version"] = "1" } });
        Send("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
    }

    private void Send(string line)
    {
        var b = System.Text.Encoding.UTF8.GetBytes(line + "\n");
        _w.Write(b);
        _w.Flush();
    }

    private JsonNode Rpc(string method, JsonObject prm)
    {
        var id = ++_id;
        Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = prm }.ToJsonString());
        while (true)
        {
            var line = _r.ReadLine() ?? throw new IOException("connection closed");
            var m = JsonNode.Parse(line)!;
            if (m["id"]?.GetValue<int>() == id)
            {
                return m;
            }
        }
    }

    public JsonNode Call(string verb, JsonObject? args = null)
    {
        var m = Rpc("tools/call", new JsonObject { ["name"] = verb, ["arguments"] = args ?? new JsonObject() });
        if (m["error"] is { } err)
        {
            throw new InvalidOperationException(err.ToJsonString());
        }

        var res = m["result"]!;
        var text = res["content"]![0]!["text"]!.GetValue<string>();
        if (res["isError"]?.GetValue<bool>() == true)
        {
            throw new InvalidOperationException($"{verb}: {text}");
        }

        try
        {
            return JsonNode.Parse(text) ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject { ["text"] = text };
        }
    }

    public void Dispose() => _s.Dispose();
}

static class Win
{
    public static ulong LastIdle;
    public static ulong LastBusy;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    public static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
}
