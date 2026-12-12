using OneApp.Device;
using OnePlatform;

namespace OneApp;

// Sharing text, an address and files through the system's own share UI.
public sealed partial class AppShell
{
    /// <summary>
    /// Shows the system's share UI for some text, a web address and files, and says how it ended. Android shows the chooser, iOS the activity
    /// sheet, macOS the sharing picker under the window and Windows its share pane; the browser build's <c>BrowserHost.ShareAsync</c> is the
    /// same call over the Web Share API. Linux desktops have no standard share target, so the reply there is <see cref="ShareOutcome.NotAvailable"/>
    /// with the reason, and the app offers "Copy link" or "Save as…" instead.
    /// </summary>
    /// <param name="content">What to share; see <see cref="ShareContent.Validate"/> for the limits.</param>
    /// <param name="owner">The window the share UI belongs to, or null for the main window. Phones have one window and ignore it.</param>
    /// <param name="cancellationToken">Stops waiting; the system's UI may stay open until the user closes it, and its answer is dropped.</param>
    /// <returns>Completed when the user chose a target, cancelled when the UI closed without one, not available with a reason when the system cannot share.</returns>
    /// <exception cref="ArgumentException">Nothing to share, a bad address, too many or too large files.</exception>
    /// <exception cref="IOException">A file could not be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <remarks>
    /// Call it from a user action. Files are read into memory first. On Android the share goes through the app's share provider, which
    /// <c>oneapp package</c> declares in the manifest; an app with its own manifest declares <c>dev.oneplatform.OnePlatformShareProvider</c>
    /// with the authority <c>&lt;applicationId&gt;.oneplatform.share</c>. The text-only <c>Platform.Share</c> call keeps working.
    /// </remarks>
    public async Task<ShareReply> ShareAsync(ShareContent content, AppWindow? owner = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        content.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        var files = new List<ShareFile>();
        foreach (var file in content.Files ?? [])
        {
            files.Add(await ReadForShareAsync(file, cancellationToken).ConfigureAwait(false));
        }

        var request = new ShareRequest(content.Text ?? "", content.Title) { Url = content.Url, Files = files.Count == 0 ? null : files };
        if (IsSimulated)
        {
            return new ShareReply(ShareOutcome.NotAvailable, "this app runs on stand-in desktop services, which have no share UI");
        }

        var done = new TaskCompletionSource<ShareReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Start()
        {
            try
            {
                var window = (owner ?? _host.MainWindow) is { IsClosed: false } w ? w.Window : null;
                _ = _host.Platform.ShareAsync(request, window, cancellationToken).ContinueWith(t =>
                {
                    if (t.IsCanceled)
                    {
                        done.TrySetCanceled(cancellationToken);
                    }
                    else if (t.IsFaulted)
                    {
                        done.TrySetException(t.Exception!.InnerExceptions);
                    }
                    else
                    {
                        done.TrySetResult(new ShareReply(t.Result.Status switch
                        {
                            ShareStatus.Completed => ShareOutcome.Completed,
                            ShareStatus.Cancelled => ShareOutcome.Cancelled,
                            _ => ShareOutcome.NotAvailable,
                        }, t.Result.Reason));
                    }
                }, TaskScheduler.Default);
            }
            catch (Exception e)
            {
                done.TrySetException(e);
            }
        }

        if (_host.IsOnUiThread)
        {
            Start();
        }
        else
        {
            _host.Post(Start);
        }

        return await done.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
    }

    private static async Task<ShareFile> ReadForShareAsync(DeviceFile file, CancellationToken cancellationToken)
    {
        if (file.Length > ShareContent.MaxFileBytes)
        {
            throw new ArgumentException($"'{file.Name}' is larger than 64 MiB.");
        }

        await using var stream = file.OpenRead();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + n > ShareContent.MaxFileBytes)
            {
                throw new ArgumentException($"'{file.Name}' is larger than 64 MiB.");
            }

            buffer.Write(chunk, 0, n);
        }

        return ShareFile.FromBytes(file.Name, string.IsNullOrWhiteSpace(file.MimeType) ? "application/octet-stream" : file.MimeType, buffer.ToArray());
    }
}
