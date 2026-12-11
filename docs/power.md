# Power and presence

`AppHost.PowerChanged` reports the machine going to sleep and waking, the screen locking and unlocking, the user going idle and coming back, and
mains or battery. Each event is a change of state, raised on the UI thread; a repeat is not raised. Subscribing starts the watching, so an app that
does not listen costs nothing.

```csharp
host.PowerChanged += change =>
{
    if (change.Kind == PowerEventKind.Resumed) Reconnect();
};
host.Platform.Power.SetIdleThreshold(TimeSpan.FromMinutes(5));   // UserIdle and UserActive follow
using var awake = host.PreventSleep(PowerInhibit.Sleep, "Recording a meeting");
```

- `PowerCapabilities` says which events and queries this system has; an event whose flag is off never arrives. The table of sources per system is in
  OnePlatform's power documentation.
- `PreventSleep(what, reason)` holds the machine awake (`Sleep`) or keeps the display on (`Idle`) until the returned object is disposed or the process
  ends. A system with no way to hold throws `ShellUnavailableException`.
- Pages keep what the web gives them. `document.visibilityState` does not follow these events (a locked or idle machine is not a hidden tab), and
  there is no Idle Detection API: it needs a permission prompt and a page-visible clock the engine does not have, so idle is for C# code only.

## Testing

On the headless backend `host.Platform.Power.Simulate(kind, source)` queues the event a real system would send, and the harness `power` verb does the
same from outside the process and lists what the app saw ([harness.md](harness.md)).
