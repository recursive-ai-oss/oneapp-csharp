namespace OneApp;

/// <summary>Where an exception that nothing caught came from (see <see cref="AppHost.UnhandledException"/>).</summary>
public enum UnhandledExceptionSource
{
    /// <summary>
    /// A handler of a page event (a click, a key, a component's event method) on the UI thread. As in a browser, the event goes on to its other handlers and the
    /// app keeps running unless <see cref="AppExceptionEventArgs.Continue"/> is set to false, which ends the app after the event was handled.
    /// </summary>
    EventHandler,

    /// <summary>Other work on the UI thread: the loop itself, drawing, or an action given to <see cref="AppHost.Post"/>.</summary>
    UiThread,

    /// <summary>The rest of an <c>async void</c> method, or any other continuation, that came back to the UI thread through the app's synchronization context.</summary>
    UiContext,

    /// <summary>A thread the app or a library started. The runtime ends the process after the handlers return.</summary>
    BackgroundThread,

    /// <summary>A faulted task that nobody awaited or asked about, found when the task was collected. The runtime does not end the process for it.</summary>
    UnobservedTask,
}

/// <summary>An exception nothing caught, and what the app decides about it.</summary>
public sealed class AppExceptionEventArgs : EventArgs
{
    internal AppExceptionEventArgs(Exception exception, UnhandledExceptionSource source, bool canContinue, string? crashReportPath)
    {
        Exception = exception;
        Source = source;
        CanContinue = canContinue;
        CrashReportPath = crashReportPath;
        Continue = source is UnhandledExceptionSource.UnobservedTask or UnhandledExceptionSource.EventHandler;
    }

    /// <summary>The exception.</summary>
    public Exception Exception { get; }

    /// <summary>Where it came from.</summary>
    public UnhandledExceptionSource Source { get; }

    /// <summary>
    /// True when the app can go on after this exception: the UI-thread sources and unobserved tasks. False for <see cref="UnhandledExceptionSource.BackgroundThread"/>,
    /// where the runtime ends the process whatever a handler does.
    /// </summary>
    public bool CanContinue { get; }

    /// <summary>
    /// Whether to keep running. Default false for <see cref="UnhandledExceptionSource.UiThread"/> and <see cref="UnhandledExceptionSource.UiContext"/>: the exception then
    /// goes on to end the process after the crash report is written. Setting it to true drops the exception (the posted action or continuation is abandoned where it threw)
    /// and the loop carries on. Default true for <see cref="UnhandledExceptionSource.EventHandler"/> (as in a browser) and <see cref="UnhandledExceptionSource.UnobservedTask"/>
    /// (which never ends the process by itself); false for an event handler ends the app. Ignored when <see cref="CanContinue"/> is false.
    /// </summary>
    public bool Continue { get; set; }

    /// <summary>The file a crash report is written to if the process ends because of this exception; null when reports are off (<see cref="AppOptions.CrashReports"/>).</summary>
    public string? CrashReportPath { get; }
}
