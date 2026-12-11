using OnePlatform;

namespace OneApp.Harness;

// Power and presence as the app sees it, with the events a real system would send injected on the headless backend.
internal sealed partial class Verbs
{
    private static readonly string[] PowerEvents = ["suspending", "resumed", "screen_locked", "screen_unlocked", "user_idle", "user_active", "power_source_changed"];
    private IDisposable? _powerHold;

    private Verb PowerVerb => new("power",
        "Reports power and presence: {capabilities[], source, batteryPercent, idleThresholdSeconds, hold, events[{kind, source}]}. 'events' are what AppHost.PowerChanged raised since the first call, oldest first. "
        + "With 'simulate' it first injects that event as the system would send it (headless runs only; 'source' gives the new source for power_source_changed); 'idleThresholdSeconds' turns idle detection on (1 to 86400) or off (0); "
        + "'hold' takes (sleep, idle) or drops (release) a hold that keeps the machine awake.",
        Schema(Props(OneOf("simulate", "The power event to inject.", PowerEvents), OneOf("source", "The new source for power_source_changed.", "mains", "battery"),
            Prop("idleThresholdSeconds", "number", "Quiet time after which user_idle is sent; 0 turns detection off.", ",\"minimum\":0,\"maximum\":86400"),
            OneOf("hold", "Take or release a hold.", "sleep", "idle", "release"))), true,
        a =>
        {
            var power = _host.Platform.Power; // the first read starts the watching
            if (a.Number("idleThresholdSeconds") is { } idle)
            {
                try
                {
                    power.SetIdleThreshold(idle <= 0 ? null : TimeSpan.FromSeconds(idle));
                }
                catch (Exception e) when (e is OnePlatform.Shell.ShellUnavailableException or ArgumentOutOfRangeException)
                {
                    throw new HarnessException("unavailable", e.Message);
                }
            }

            if (a.Choice("hold", "sleep", "idle", "release") is { } hold)
            {
                _powerHold?.Dispose();
                _powerHold = null;
                if (hold != "release")
                {
                    try
                    {
                        _powerHold = power.PreventSleep(hold == "sleep" ? PowerInhibit.Sleep : PowerInhibit.Idle, "Held by a test");
                    }
                    catch (OnePlatform.Shell.ShellUnavailableException e)
                    {
                        throw new HarnessException("unavailable", e.Message);
                    }
                }
            }

            if (a.Choice("simulate", PowerEvents) is { } simulate)
            {
                var kind = simulate switch
                {
                    "suspending" => PowerEventKind.Suspending,
                    "resumed" => PowerEventKind.Resumed,
                    "screen_locked" => PowerEventKind.ScreenLocked,
                    "screen_unlocked" => PowerEventKind.ScreenUnlocked,
                    "user_idle" => PowerEventKind.UserIdle,
                    "user_active" => PowerEventKind.UserActive,
                    _ => PowerEventKind.PowerSourceChanged,
                };
                var source = a.Choice("source", "mains", "battery") switch { "mains" => PowerSource.Mains, "battery" => PowerSource.Battery, _ => PowerSource.Unknown };
                try
                {
                    power.Simulate(kind, source);
                }
                catch (InvalidOperationException e)
                {
                    throw new HarnessException("unavailable", e.Message);
                }

                Settle();
            }

            var status = power.Status;
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteStartArray("capabilities");
            foreach (var flag in Enum.GetValues<PowerCapabilities>())
            {
                if (flag != PowerCapabilities.None && (power.Capabilities & flag) != 0)
                {
                    w.WriteStringValue(flag.ToString());
                }
            }

            w.WriteEndArray();
            w.WriteString("source", status.Source.ToString().ToLowerInvariant());
            w.WriteNumber("batteryPercent", status.BatteryPercent);
            if (power.IdleThreshold is { } threshold)
            {
                w.WriteNumber("idleThresholdSeconds", threshold.TotalSeconds);
            }
            else
            {
                w.WriteNull("idleThresholdSeconds");
            }

            w.WriteString("hold", _powerHold is null ? null : "held");
            w.WriteStartArray("events");
            foreach (var change in _host.PowerLog)
            {
                w.WriteStartObject();
                w.WriteString("kind", change.Kind.ToString());
                w.WriteString("source", change.Source.ToString().ToLowerInvariant());
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
