# Unhandled exceptions and crash reports

`AppHost.UnhandledException` is the one place an app sees every exception nothing caught. Nothing is sent anywhere: a report is a text file on the user's machine.

```csharp
using var host = AppHost.Create(new AppOptions(new MainPage()) { AppId = "com.example.notes" });
host.UnhandledException += (_, e) =>
{
    Log.Error(e.Exception, "unhandled ({Source})", e.Source);
    // UI-thread exceptions: keep running, or let the app end after the report is written (the default).
    e.Continue = e.CanContinue && e.Source != UnhandledExceptionSource.UiThread;
};
host.Run();
```

## Sources

| `Source` | What threw | `CanContinue` | `Continue` starts as |
|---|---|---|---|
| `EventHandler` | a handler of a page event (click, key, a component's event method), on the UI thread | true | **true**: as in a browser, the event goes on to its other handlers and the app runs on. Set false to end the app once the event is handled |
| `UiThread` | other UI-thread work: the loop, drawing, an action given to `Post` | true | false |
| `UiContext` | the rest of an `async void` method (or any continuation) that came back to the UI thread | true | false |
| `BackgroundThread` | a thread nobody catches in | **false**: the runtime ends the process | n/a |
| `UnobservedTask` | a faulted task nobody awaited, found when it was collected | true | true (the runtime does not end the process for it; the event is the only place it shows) |

A handler may be called on another thread for the last two sources (it must not touch windows; use `Post`) and should return quickly. An exception a handler throws is ignored. The same exception is raised once however many places it passes through.

`Continue = true` on a UI-thread source drops the exception: the posted action, continuation or event handler is abandoned where it threw and the loop goes on. Otherwise the exception leaves `Run` (or `Step`) as before. `Run` offers a loop exception to the event; a caller of `Step` sees the exception once the handlers declined it.

## The crash report

When an exception ends the process (a background-thread exception, or a UI-thread one that reaches the top of the program), a report is written before it ends: `crash-<UTC time>-<process id>.txt` in the folder `AppHost.CrashReportDirectory`.

- Default folder: `crashes` inside the app's state folder, `AppOptions.StateDirectory` or the app's own folder (named after `AppId`) under the user's local application data (`~/.local/share/<app id>/crashes` on Linux, `~/Library/Application Support/<app id>/crashes` on macOS, `%LOCALAPPDATA%\<app id>\crashes` on Windows).
- `AppOptions.CrashReportDirectory` chooses another folder; `AppOptions.CrashReports = false` turns reports off. `AppExceptionEventArgs.CrashReportPath` is the file that will be written (null when off).
- The file holds the time, app id and title, version, source, thread, operating system, runtime, window count and the exception with its inner exceptions and stack trace. A report that cannot be written (read-only folder, full disk) is dropped; it never becomes a second crash.

`samples/CrashReport` runs each case without a display and is the NativeAOT check: `CrashReport background <folder>` writes a report for an exception thrown on a thread and the process ends.
