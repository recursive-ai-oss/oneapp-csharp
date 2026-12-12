namespace OneApp.Device;

/// <summary>What an app hands to the system's share UI: text, a web address, files, or any mix. At least one of them must be present.</summary>
public sealed class ShareContent
{
    /// <summary>The most files one share carries.</summary>
    public const int MaxFiles = 20;

    /// <summary>The largest file a share carries, in bytes (64 MiB).</summary>
    public const long MaxFileBytes = 64L << 20;

    /// <summary>The text to share, or null.</summary>
    public string? Text { get; init; }

    /// <summary>A title the share UI may show (an email's subject, a sheet's heading), or null. Some systems ignore it.</summary>
    public string? Title { get; init; }

    /// <summary>An absolute <c>http</c> or <c>https</c> address to share, or null.</summary>
    public string? Url { get; init; }

    /// <summary>
    /// The files to share, or null. Each one's <see cref="DeviceFile.MimeType"/> is passed on (<c>application/octet-stream</c> when it has none) and
    /// it is read through <see cref="DeviceFile.OpenRead"/> when the share starts. Use <see cref="DeviceFile.FromBytes"/> for content the app makes.
    /// </summary>
    public IReadOnlyList<DeviceFile>? Files { get; init; }

    /// <summary>Checks that there is something to share and that it is within the limits.</summary>
    /// <exception cref="ArgumentException">Nothing is set, the address is not an absolute http or https one, there are more than <see cref="MaxFiles"/> files or one is longer than <see cref="MaxFileBytes"/>.</exception>
    public void Validate()
    {
        if (string.IsNullOrEmpty(Text) && string.IsNullOrEmpty(Url) && (Files is null || Files.Count == 0))
        {
            throw new ArgumentException("There is nothing to share: set Text, Url or Files.");
        }

        if (Url is not null && (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
        {
            throw new ArgumentException("The address to share must be an absolute http or https address.");
        }

        if (Files is { Count: > MaxFiles })
        {
            throw new ArgumentException($"A share carries at most {MaxFiles} files.");
        }

        foreach (var file in Files ?? [])
        {
            ArgumentNullException.ThrowIfNull(file);
            if (file.Length > MaxFileBytes)
            {
                throw new ArgumentException($"'{file.Name}' is larger than 64 MiB.");
            }
        }
    }
}

/// <summary>How a share ended.</summary>
public enum ShareOutcome
{
    /// <summary>The user chose a target and the system took the content. The system rarely says more than that the target was started.</summary>
    Completed,

    /// <summary>The user closed the share UI without choosing.</summary>
    Cancelled,

    /// <summary>This system, browser or page cannot share this content; <see cref="ShareReply.Reason"/> says why.</summary>
    NotAvailable,
}

/// <summary>The answer of a share.</summary>
/// <param name="Outcome">How the share ended.</param>
/// <param name="Reason">For <see cref="ShareOutcome.NotAvailable"/>, a sentence saying what is missing or refused; otherwise null.</param>
public readonly record struct ShareReply(ShareOutcome Outcome, string? Reason = null);
