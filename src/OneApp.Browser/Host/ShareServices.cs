using System.Runtime.Versioning;
using OneApp.Device;

namespace OneApp.Browser;

// Sharing in the browser through the Web Share API; the call and types are the ones AppShell.ShareAsync offers natively.
public static partial class BrowserHost
{
    /// <summary>
    /// Shows the browser's share sheet with <c>navigator.share</c> (the files form needs level 2 of the Web Share API). The browser only shares
    /// from a click or key press, in a secure context (https or localhost), and only content its <c>navigator.canShare</c> accepts; where it
    /// will not, the reply is <see cref="ShareOutcome.NotAvailable"/> with the reason. Desktop browsers without a system share sheet say so.
    /// </summary>
    /// <param name="content">What to share; files are read into memory.</param>
    /// <param name="cancellationToken">Stops waiting; the browser's sheet stays until the person closes it and its answer is dropped.</param>
    /// <returns>Completed when the browser's share finished, cancelled when the person closed the sheet (<c>AbortError</c>), not available otherwise.</returns>
    /// <exception cref="ArgumentException">Nothing to share, a bad address, too many or too large files.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    [SupportedOSPlatform("browser")]
    public static async Task<ShareReply> ShareAsync(ShareContent content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        content.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        var first = true;
        foreach (var file in content.Files ?? [])
        {
            await using var stream = file.OpenRead();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(true);
            if (buffer.Length > ShareContent.MaxFileBytes)
            {
                throw new ArgumentException($"'{file.Name}' is larger than 64 MiB.");
            }

            Internal.Interop.ShareStage(first, file.Name, string.IsNullOrWhiteSpace(file.MimeType) ? "application/octet-stream" : file.MimeType, buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
            first = false;
        }

        var answer = await Internal.Interop.ShareStaged(content.Title ?? "", content.Text ?? "", content.Url ?? "").WaitAsync(cancellationToken).ConfigureAwait(true);
        return answer switch
        {
            "ok" => new ShareReply(ShareOutcome.Completed),
            "cancelled" => new ShareReply(ShareOutcome.Cancelled),
            _ => new ShareReply(ShareOutcome.NotAvailable, answer.StartsWith("na:", StringComparison.Ordinal) ? answer[3..] : "the browser gave an answer the host does not understand"),
        };
    }
}
