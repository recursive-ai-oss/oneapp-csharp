using System.Diagnostics;
using System.Text.Json;
using OneApp.HotReload;

namespace OneApp.Harness;

// What hot reload did (HotReload/HotReloader.cs): a tool that edits a source file asks here whether the running app took the change.
internal sealed partial class Verbs
{
    private Verb Reload => new("reload",
        "Hot reload state. Saving a component's .css, .html or .cs file makes the app rebuild its project: a stylesheet-only change replaces the stylesheet in the running app ('applied', state kept); a build that left nothing on screen different reports 'unchanged' (not a success; the summary says why); a change that needs new code restarts the app from the new build ('restarted', a new process: reconnect); a build with errors leaves the app as it is ('failed', with the compiler's diagnostics). Without arguments: the current state. With 'wait': runs the app until a reload newer than 'since' (default: the latest now) has finished, or 'timeoutMs' passes (error 'timeout'). Result: {enabled, generation, pending, last{generation, result, summary, files[], milliseconds, sheets[], diagnostics[{severity, id, message, file, line, column}]}}.",
        Schema(Props(
            Prop("wait", "boolean", "Wait for the next reload to finish."),
            Prop("since", "integer", "With wait: return once a reload with a greater generation has finished (default: the generation now).", ",\"minimum\":0"),
            Prop("timeoutMs", "integer", "With wait: give up after this long (default 120000).", ",\"minimum\":0,\"maximum\":3600000"))),
        false,
        a =>
        {
            var wait = a.Bool("wait") ?? false;
            var reloader = HotReloadSwitch.IsEnabled ? _host.Reloader : null;
            if (reloader is null)
            {
                if (wait)
                {
                    throw new HarnessException("unavailable", "Hot reload is not running in this app (a Release build, ONEAPP_RELOAD=0, or the app was started away from its sources).");
                }

                using var off = new JsonOut();
                off.Writer.WriteStartObject();
                off.Writer.WriteBoolean("enabled", false);
                off.Writer.WriteNumber("generation", 0);
                off.Writer.WriteBoolean("pending", false);
                off.Writer.WriteNull("last");
                off.Writer.WriteEndObject();
                return new VerbResult(off.Finish());
            }

            if (wait)
            {
                var since = a.Int("since", 0, int.MaxValue) ?? reloader.Generation;
                var timeout = a.Int("timeoutMs", 0, 3_600_000) ?? 120_000;
                var clock = Stopwatch.StartNew();
                while (reloader.Generation <= since && !_host.IsClosed)
                {
                    if (clock.ElapsedMilliseconds > timeout)
                    {
                        throw new HarnessException("timeout", $"No reload finished within {timeout} ms (generation {reloader.Generation}" + (reloader.Pending ? ", a build is running" : ", no file change seen") + ").");
                    }

                    _host.Step(20);
                }
            }

            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteBoolean("enabled", true);
            w.WriteNumber("generation", reloader.Generation);
            w.WriteBoolean("pending", reloader.Pending);
            w.WritePropertyName("last");
            if (reloader.Last is not { } last)
            {
                w.WriteNullValue();
            }
            else
            {
                w.WriteStartObject();
                w.WriteNumber("generation", last.Generation);
                w.WriteString("result", last.Kind.ToString().ToLowerInvariant());
                w.WriteString("summary", last.Summary);
                w.WriteStartArray("files");
                foreach (var f in last.Files)
                {
                    w.WriteStringValue(f);
                }

                w.WriteEndArray();
                w.WriteNumber("milliseconds", last.Milliseconds);
                w.WriteStartArray("sheets");
                foreach (var s in last.Sheets)
                {
                    w.WriteStringValue(s);
                }

                w.WriteEndArray();
                w.WriteStartArray("diagnostics");
                foreach (var d in last.Diagnostics)
                {
                    w.WriteStartObject();
                    w.WriteString("severity", d.Severity);
                    w.WriteString("id", d.Id);
                    w.WriteString("message", d.Message);
                    w.WriteString("file", d.File);
                    w.WriteNumber("line", d.Line);
                    w.WriteNumber("column", d.Column);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
