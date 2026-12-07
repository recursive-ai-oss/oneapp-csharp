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

    // A null result is the user cancelling.
    internal void Complete(IReadOnlyList<string>? paths) => _answer.TrySetResult(paths);

    internal void Withdraw() => _answer.TrySetCanceled();
}

/// <summary>The state behind <see cref="AppShell"/> when it runs on stand-ins: what was shown, and what is waiting for an answer.</summary>
internal sealed class SimulatedShell
{
    private readonly List<SimulatedNotification> _notifications = [];
    private readonly List<SimulatedDialog> _dialogs = [];

    internal IReadOnlyList<SimulatedNotification> Notifications => _notifications;

    internal IReadOnlyList<SimulatedDialog> Dialogs => _dialogs;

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
        _dialogs.Add(dialog);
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
            _dialogs.Remove(dialog);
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
