using OnePlatform;

namespace OneApp.Harness;

// How the app meets the system around it, for a headless app: a link that opens it, the app going to the background, a permission answer,
// the login-start switch and what the taskbar button shows. The first two work on any backend; the rest read or set the stand-ins.
internal sealed partial class Verbs
{
    private Verb UrlOpen => new("url_open",
        "Delivers a link to the app as if the system had opened it with one of its URL schemes: AppHost.UrlOpened is raised. Returns {\"posted\": true|false} (false when the text was dropped: not one of the app's schemes, a control character or too long). "
        + "'schemes' on the result lists the schemes the app declared.",
        Schema(Props(Prop("url", "string", "The link, such as 'myapp:open?id=3'.")), "\"url\""), true,
        a =>
        {
            var url = a.RequiredString("url");
            var posted = _host.PostUrl(url);
            Settle();
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteBoolean("posted", posted);
            w.WriteStartArray("schemes");
            foreach (var s in _host.UrlSchemes)
            {
                w.WriteStringValue(s);
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb DocumentOpen => new("document_open",
        "Delivers a file to the app as if the system had opened it with one of its file types: AppHost.DocumentOpened is raised. Returns {\"posted\": true|false} (false when the text is not an existing file's path or file: address).",
        Schema(Props(Prop("path", "string", "Path or file: address of an existing file.")), "\"path\""), true,
        a =>
        {
            var posted = _host.PostDocument(a.RequiredString("path"));
            Settle();
            return new VerbResult("{\"posted\":" + (posted ? "true" : "false") + "}");
        });

    private Verb LifecycleVerb => new("lifecycle",
        "Tells the app the system moved it between foreground and background or is short of memory or ending the session: AppHost.LifecycleChanged is raised. Returns {\"foreground\": bool}. With no 'state' it only reports.",
        Schema(Props(OneOf("state", "What the system reports.", "paused", "resumed", "low_memory", "session_ending"))), true,
        a =>
        {
            var state = a.Choice("state", "paused", "resumed", "low_memory", "session_ending");
            if (state is not null)
            {
                _host.SimulateLifecycle(state switch
                {
                    "paused" => AppLifecycleState.Paused,
                    "resumed" => AppLifecycleState.Resumed,
                    "low_memory" => AppLifecycleState.LowMemory,
                    _ => AppLifecycleState.SessionEnding,
                });
                Settle();
            }

            return new VerbResult("{\"foreground\":" + (_host.IsInForeground ? "true" : "false") + "}");
        });

    private Verb TaskbarVerb => new("taskbar_status",
        "What the window's taskbar button, dock tile or launcher icon shows: {\"available\", \"state\", \"fraction\", \"badge\"}. With 'state' (none, indeterminate, normal, error, paused) and 'fraction', or 'badge', it sets them as the app would (a real window shows them on the desktop).",
        Schema(Props(OneOf("state", "Progress state to set.", "none", "indeterminate", "normal", "error", "paused"),
            Prop("fraction", "number", "Progress 0 to 1.", ",\"minimum\":0,\"maximum\":1"), Prop("badge", "integer", "Count to show; 0 clears it.", ",\"minimum\":0"))), true,
        a =>
        {
            if (a.Choice("state", "none", "indeterminate", "normal", "error", "paused") is { } state)
            {
                W.SetTaskbarProgress(Enum.Parse<TaskbarProgressState>(state, ignoreCase: true), a.Number("fraction") ?? 0);
            }

            if (a.Int("badge", 0, 1_000_000) is { } badge)
            {
                W.SetBadgeCount(badge);
            }

            return new VerbResult("{\"available\":" + (W.CanShowTaskbarStatus ? "true" : "false") + ",\"state\":\"" + W.TaskbarState.ToString().ToLowerInvariant()
                + "\",\"fraction\":" + W.TaskbarFraction.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ",\"badge\":" + W.BadgeCount + "}");
        });

    private Verb PermissionVerb => new("permission",
        "A headless app's permission stand-in: what the app gets when it asks for camera, microphone, notifications or location. With 'status' it sets the answer (granted, not_determined, denied, restricted, unavailable); without, it reads it. Returns {\"permission\", \"status\"}.",
        Schema(Props(OneOf("permission", "Which capability.", "camera", "microphone", "notifications", "location"),
            OneOf("status", "The answer to give from now on.", "granted", "not_determined", "denied", "restricted", "unavailable")), "\"permission\""), true,
        a =>
        {
            if (!_host.Shell.IsSimulated)
            {
                throw new HarnessException("unavailable", "Permissions are the system's own on a real desktop; this verb answers only for a headless app.");
            }

            var kind = Enum.Parse<PermissionKind>(a.Choice("permission", "camera", "microphone", "notifications", "location") ?? throw HarnessException.Invalid("'permission' needs 'permission'."), ignoreCase: true);
            if (a.Choice("status", "granted", "not_determined", "denied", "restricted", "unavailable") is { } wanted)
            {
                _host.SetSimulatedPermission(kind, Enum.Parse<PermissionStatus>(wanted.Replace("_", "", StringComparison.Ordinal), ignoreCase: true));
            }

            var now = _host.RequestPermissionAsync(kind).GetAwaiter().GetResult();
            return new VerbResult("{\"permission\":\"" + kind.ToString().ToLowerInvariant() + "\",\"status\":\"" + (now == PermissionStatus.NotDetermined ? "not_determined" : now.ToString().ToLowerInvariant()) + "\"}");
        });

    private Verb AutostartVerb => new("autostart",
        "Whether the app starts at login: {\"state\": enabled|disabled|requiresapproval|unknown}. 'enable' and 'disable' change it; they only do so for a headless app (a real desktop's login entries are not touched by a harness).",
        Schema(Props(OneOf("action", "What to do (default status).", "status", "enable", "disable"))), true,
        a =>
        {
            var action = a.Choice("action", "status", "enable", "disable") ?? "status";
            if (action != "status")
            {
                if (!_host.Shell.IsSimulated)
                {
                    throw new HarnessException("unavailable", "The harness changes login-start only for a headless app; a real desktop's entries are the app's own to change.");
                }

                (action == "enable" ? _host.EnableAutostartAsync() : _host.DisableAutostartAsync()).GetAwaiter().GetResult();
            }

            return new VerbResult("{\"state\":\"" + _host.GetAutostartState().ToString().ToLowerInvariant() + "\"}");
        });
}
