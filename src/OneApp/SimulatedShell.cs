using OnePlatform.Shell;

namespace OneApp;

/// <summary>Whether an app's <see cref="AppShell"/> talks to the desktop or to stand-ins a test can drive.</summary>
public enum DesktopServicesMode : byte
{
    /// <summary>Stand-ins when the window backend is headless and no session bus was named; the real desktop otherwise.</summary>
    Auto,

    /// <summary>Always the real desktop: portals, tray host, notification server, the operating system's dialogs.</summary>
    Real,

    /// <summary>Always stand-ins: nothing is shown on any desktop, and the harness answers dialogs and presses notification buttons and tray items.</summary>
    Simulated,
}

/// <summary>Which kind of file dialog a stand-in is holding.</summary>
internal enum SimulatedDialogKind : byte
{
    OpenFiles,
    OpenFolder,
    Save,
}

/// <summary>A notification the stand-in service was given, for the harness to list.</summary>
internal sealed record SimulatedNotification(string Id, string Title, string Body, string? Icon, bool HasClick, IReadOnlyList<string> Buttons);

/// <summary>A request to open or reveal a file that the stand-in service was given, for the harness to list.</summary>
internal sealed record SimulatedFileRequest(string Action, string Path);

/// <summary>A file dialog the app opened that nobody has answered yet.</summary>
internal sealed class SimulatedDialog
{
    private readonly TaskCompletionSource<IReadOnlyList<string>?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal SimulatedDialog(SimulatedDialogKind kind, FileDialogOptions options)
    {
        Kind = kind;
        Options = options;
    }

    public SimulatedDialogKind Kind { get; }

    public FileDialogOptions Options { get; }

    internal Task<IReadOnlyList<string>?> Answer => _answer.Task;

    // Set by the shell that lists the dialog: called before the answer is published, so a caller who sees the answer never still sees the dialog
    // (the code that awaits the answer runs later, on another thread).
    internal Action<SimulatedDialog>? Closed { get; set; }

    // A null result is the user cancelling.
    internal void Complete(IReadOnlyList<string>? paths)
    {
        Closed?.Invoke(this);
        _answer.TrySetResult(paths);
    }

    internal void Withdraw()
    {
        Closed?.Invoke(this);
        _answer.TrySetCanceled();
    }
}

/// <summary>The state behind <see cref="AppShell"/> when it runs on stand-ins: what was shown, and what is waiting for an answer.</summary>
internal sealed class SimulatedShell
{
    private readonly List<SimulatedNotification> _notifications = [];
    private readonly List<SimulatedDialog> _dialogs = [];

    internal SimulatedPrinter Printer { get; } = new();

    private readonly Dictionary<(string, string), byte[]> _secrets = [];
    private readonly List<SimulatedFileRequest> _fileRequests = [];

    internal void SetSecret(string service, string account, byte[] value) => _secrets[(service, account)] = value;

    internal byte[]? GetSecret(string service, string account) => _secrets.TryGetValue((service, account), out var v) ? (byte[])v.Clone() : null;

    internal bool DeleteSecret(string service, string account) => _secrets.Remove((service, account));

    internal IReadOnlyList<SimulatedFileRequest> FileRequests => _fileRequests;

    internal void ClearFileRequests() => _fileRequests.Clear();

    internal void RecordFileRequest(string action, string path) => _fileRequests.Add(new SimulatedFileRequest(action, path));

    internal IReadOnlyList<SimulatedNotification> Notifications => _notifications;

    // A copy: dialogs open and close on different threads.
    internal IReadOnlyList<SimulatedDialog> Dialogs
    {
        get
        {
            lock (_dialogs)
            {
                return [.. _dialogs];
            }
        }
    }

    private void Forget(SimulatedDialog dialog)
    {
        lock (_dialogs)
        {
            _dialogs.Remove(dialog);
        }
    }

    internal void Show(SimulatedNotification notification)
    {
        _notifications.RemoveAll(n => n.Id == notification.Id);
        _notifications.Add(notification);
    }

    internal bool Close(string id) => _notifications.RemoveAll(n => n.Id == id) > 0;

    // Opens a dialog and returns what the harness answers; cancelling the token takes the dialog away, as the portal's Request.Close does.
    internal async Task<IReadOnlyList<string>?> AskAsync(SimulatedDialogKind kind, FileDialogOptions options, CancellationToken cancellationToken)
    {
        var dialog = new SimulatedDialog(kind, options);
        dialog.Closed = Forget;
        lock (_dialogs)
        {
            _dialogs.Add(dialog);
        }

        using var registration = cancellationToken.Register(dialog.Withdraw);
        try
        {
            return await dialog.Answer.ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        finally
        {
            Forget(dialog);
        }
    }

    // The tray menu item at a path of labels, run like a click; the item's label, or null when no enabled item is there.
    internal static string? ChooseTrayItem(IReadOnlyList<TrayMenuItem> items, IReadOnlyList<string> path, int depth = 0)
    {
        foreach (var item in items)
        {
            if (item.IsSeparator || !item.Visible || !string.Equals(Plain(item.Label), path[depth], StringComparison.Ordinal))
            {
                continue;
            }

            if (depth == path.Count - 1)
            {
                if (!item.Enabled || item.Click is null)
                {
                    return null;
                }

                item.Click();
                return path[depth];
            }

            return item.Enabled ? ChooseTrayItem(item.Children, path, depth + 1) : null;
        }

        return null;
    }

    private static string Plain(string label) => label.Replace("&&", "\0", StringComparison.Ordinal).Replace("&", "", StringComparison.Ordinal).Replace("\0", "&", StringComparison.Ordinal);

    internal static string? First(IReadOnlyList<string>? paths) => paths is { Count: > 0 } ? paths[0] : null;

    internal sealed class NoopTray : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

/// <summary>A document the stand-in printer was given.</summary>
internal sealed record SimulatedPrintJob(string Title, byte[] Pdf, int Pages, OnePlatform.Printing.PrintSettings Settings);

/// <summary>
/// The stand-in for the system's print dialog and printer when the app runs headless. The dialog answers at once with the next answer the harness set (by default
/// A4, portrait, one copy) or, when told to, as a user cancelling it; every document that is "printed" is kept.
/// </summary>
internal sealed class SimulatedPrinter
{
    private readonly List<SimulatedPrintJob> _jobs = [];

    internal IReadOnlyList<SimulatedPrintJob> Jobs => _jobs;

    /// <summary>The choices the next dialog answers with.</summary>
    internal OnePlatform.Printing.PrintSettings Settings { get; set; } = new() { PaperName = "iso_a4", PaperWidthPoints = 595.2756, PaperHeightPoints = 841.8898 };

    /// <summary>When true the next dialog is cancelled, as when a person closes it.</summary>
    internal bool CancelNext { get; set; }

    internal IPrintTarget? Ask(OnePlatform.Printing.PrintDialogOptions options)
    {
        LastDialog = options;
        if (CancelNext)
        {
            CancelNext = false;
            return null;
        }

        return new Target(this, Settings);
    }

    internal OnePlatform.Printing.PrintDialogOptions? LastDialog { get; private set; }

    private sealed class Target(SimulatedPrinter owner, OnePlatform.Printing.PrintSettings settings) : IPrintTarget
    {
        public OnePlatform.Printing.PrintSettings Settings => settings;

        public Task<(bool Cancelled, int Pages)> PrintAsync(OnePlatform.Printing.PrintDocument document, CancellationToken cancellationToken)
        {
            owner._jobs.Add(new SimulatedPrintJob(document.Title, document.Pdf.ToArray(), document.PageCount, settings));
            return Task.FromResult((false, document.PageCount));
        }

        public void Dispose()
        {
        }
    }
}
