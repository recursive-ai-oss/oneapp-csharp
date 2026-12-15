using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace OneApp;

public sealed partial class AppHost
{
    // The exception the loop last offered to the app and then let go on, so the same exception is not offered again when it reaches the top of the process.
    private Exception? _offered;
    private bool _watchingExceptions;

    /// <summary>
    /// Raised for every exception nothing caught: in a page event handler, in the loop, in work given to <see cref="Post"/>, in what an <c>await</c> resumes
    /// on the UI thread, on any other thread, and in a task nobody observed. The handler decides, for the UI-thread sources, whether the app keeps running
    /// (<see cref="AppExceptionEventArgs.Continue"/>). When the exception ends the process, a crash report is written first (see
    /// <see cref="AppOptions.CrashReports"/>); nothing is sent anywhere.
    /// </summary>
    /// <remarks>
    /// Raised on the thread where the exception happened: the UI thread for <see cref="UnhandledExceptionSource.EventHandler"/>, <see cref="UnhandledExceptionSource.UiThread"/>
    /// and <see cref="UnhandledExceptionSource.UiContext"/>; some other thread for the last two sources, where the handler must not touch windows or pages
    /// (use <see cref="Post"/>) and should be quick, since the process is ending. An exception a handler of this event throws is ignored. The exception is raised
    /// once however many places it passes through. Use <see cref="Run"/> for a UI-thread exception to be offered here when nothing around the loop catches it;
    /// a caller of <see cref="Step"/> sees the exception as before once the handlers declined it.
    /// </remarks>
    public event EventHandler<AppExceptionEventArgs>? UnhandledException;

    /// <summary>
    /// Raised when the page refuses a change of a component because of its value: text, an attribute or a style over the document's length limit, more attributes on
    /// an element than it holds, a name it cannot take, or a scroll alignment or offset that is not one. That change alone is dropped and the page keeps what it had;
    /// the rest of the commit is applied, so later changes work. A line is also written to the standard error stream, once for each node and name.
    /// </summary>
    /// <remarks>
    /// Raised on the UI thread, from inside the commit: the handler must not change component state or touch the page. It reports the length of the value, never the
    /// value. It is also raised for a change refused while a window's first page mounts. An exception the handler throws is ignored.
    /// </remarks>
    public event EventHandler<ChangeRejectedEventArgs>? ChangeRejected;

    /// <summary>The folder crash reports are written to: <see cref="AppOptions.CrashReportDirectory"/>, or <c>crashes</c> inside the state folder (<see cref="AppOptions.StateDirectory"/>).</summary>
    public string CrashReportDirectory => _options.CrashReportDirectory ?? Path.Combine(_options.StateDirectory ?? WindowMemory.DefaultDirectory(_options.AppId), "crashes");

    private void WatchExceptions()
    {
        _watchingExceptions = true;
        AppDomain.CurrentDomain.UnhandledException += OnDomainException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTask;
    }

    private void StopWatchingExceptions()
    {
        if (_watchingExceptions)
        {
            _watchingExceptions = false;
            AppDomain.CurrentDomain.UnhandledException -= OnDomainException;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTask;
        }
    }

    /// <summary>Offers an exception caught on the UI thread to the app. True when the app chose to go on; false when the caller must rethrow it.</summary>
    internal bool OfferUiException(Exception exception, UnhandledExceptionSource source)
    {
        if (exception is OutOfMemoryException || ReferenceEquals(exception, _offered))
        {
            return false;
        }

        var args = Raise(exception, source, canContinue: true);
        if (args.Continue)
        {
            return true;
        }

        _offered = exception;
        return false;
    }

    private System.Runtime.ExceptionServices.ExceptionDispatchInfo? _failedListener;

    /// <summary>The page engine reports an exception a listener threw and goes on dispatching (DOM "report an exception"); the app decides whether it ends the app.</summary>
    private void OnListenerFailed(Exception exception, OneRender.Interaction.DomEvent e, OneRender.Interaction.EventTarget currentTarget)
    {
        if (exception is OutOfMemoryException || _failedListener is not null)
        {
            return;
        }

        if (!Raise(exception, UnhandledExceptionSource.EventHandler, canContinue: true).Continue)
        {
            _offered = exception;
            _failedListener = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
        }
    }

    // The engine never lets a listener's exception out of a dispatch; one the app declined leaves the loop here, once the dispatch is over.
    private void ThrowFailedListener()
    {
        if (_failedListener is { } failure)
        {
            _failedListener = null;
            failure.Throw();
        }
    }

    private AppExceptionEventArgs Raise(Exception exception, UnhandledExceptionSource source, bool canContinue)
    {
        var args = new AppExceptionEventArgs(exception, source, canContinue, _options.CrashReports ? NewReportPath() : null);
        try
        {
            UnhandledException?.Invoke(this, args);
        }
        catch (Exception)
        {
            // A handler that fails must not hide the exception it was told about.
        }

        return args;
    }

    private void OnUnobservedTask(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Raise(e.Exception, UnhandledExceptionSource.UnobservedTask, canContinue: true);
        e.SetObserved();
    }

    private void OnDomainException(object? sender, System.UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is not Exception exception)
        {
            return;
        }

        ReportEndOfProcess(exception, IsOnUiThread ? UnhandledExceptionSource.UiThread : UnhandledExceptionSource.BackgroundThread);
    }

    // The process is ending with this exception: tell the app unless it already knew, then write the report. Also the entry the tests use, since a real
    // crash cannot be staged in a test process.
    internal string? ReportEndOfProcess(Exception exception, UnhandledExceptionSource source)
    {
        var args = ReferenceEquals(exception, _offered) ? null : Raise(exception, source, canContinue: false);
        var path = args?.CrashReportPath ?? (_options.CrashReports ? NewReportPath() : null);
        return path is null ? null : WriteCrashReport(path, exception, source);
    }

    private string NewReportPath()
    {
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        return Path.Combine(CrashReportDirectory, $"crash-{stamp}-{Environment.ProcessId}.txt");
    }

    private string? WriteCrashReport(string path, Exception exception, UnhandledExceptionSource source)
    {
        try
        {
            var text = new StringBuilder();
            text.Append("Crash report").Append('\n');
            text.Append("Time: ").Append(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)).Append('\n');
            text.Append("App: ").Append(_options.AppId).Append(" (").Append(_options.Title).Append(")\n");
            text.Append("Version: ").Append(Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown").Append('\n');
            text.Append("Source: ").Append(source).Append('\n');
            text.Append("Thread: ").Append(Environment.CurrentManagedThreadId).Append(IsOnUiThread ? " (UI thread)" : "").Append('\n');
            text.Append("System: ").Append(RuntimeInformation.OSDescription).Append(' ').Append(RuntimeInformation.OSArchitecture).Append('\n');
            text.Append("Runtime: ").Append(RuntimeInformation.FrameworkDescription).Append('\n');
            text.Append("Windows: ").Append(_windows.Count).Append('\n');
            text.Append('\n').Append(exception).Append('\n');
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            // A read-only profile or a full disk must not turn one crash into another.
            return null;
        }
    }
}
