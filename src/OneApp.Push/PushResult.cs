namespace OneApp.Push;

/// <summary>The outcome of one send. A failure the service answered is a result, not an exception; only misuse throws.</summary>
public sealed class PushResult
{
    internal PushResult(bool succeeded, int statusCode, PushError error, string? reason, string? detail, string? messageId,
        TimeSpan? retryAfter, DateTimeOffset? tokenInvalidatedAt)
    {
        Succeeded = succeeded;
        StatusCode = statusCode;
        Error = error;
        Reason = reason;
        Detail = detail;
        MessageId = messageId;
        RetryAfter = retryAfter;
        TokenInvalidatedAt = tokenInvalidatedAt;
    }

    /// <summary>True when the service accepted the notification for delivery (not that the device has it yet).</summary>
    public bool Succeeded { get; }

    /// <summary>The HTTP status, or 0 when the request was refused locally or got no answer.</summary>
    public int StatusCode { get; }

    /// <summary>The typed error; <see cref="PushError.None"/> on success.</summary>
    public PushError Error { get; }

    /// <summary>The service's own error text (an APNs reason or an FCM error code), or null on success.</summary>
    public string? Reason { get; }

    /// <summary>Human-readable detail: the service's message or the local check that failed. Never holds a key or token.</summary>
    public string? Detail { get; }

    /// <summary>APNs: the <c>apns-id</c>. FCM: the message name <c>projects/…/messages/…</c>.</summary>
    public string? MessageId { get; }

    /// <summary>How long the service asked to wait before a retry (<c>Retry-After</c>), when it said.</summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>APNs <c>Unregistered</c>: when the token stopped being valid. A token that the app re-registered after this time is still good.</summary>
    public DateTimeOffset? TokenInvalidatedAt { get; }

    /// <summary>What to do next.</summary>
    public PushAdvice Advice => Succeeded ? PushAdvice.None : AdviceFor(Error);

    /// <summary>Retry guidance for an error kind.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The advice.</returns>
    public static PushAdvice AdviceFor(PushError error) => error switch
    {
        PushError.None => PushAdvice.None,
        PushError.BadDeviceToken or PushError.Unregistered or PushError.ExpiredToken => PushAdvice.RemoveToken,
        PushError.TooManyRequests or PushError.InternalServerError or PushError.ServiceUnavailable or PushError.IdleTimeout
            or PushError.QuotaExceeded or PushError.Network or PushError.TooManyProviderTokenUpdates
            or PushError.ExpiredProviderToken or PushError.ThirdPartyAuthError => PushAdvice.RetryLater,
        PushError.InvalidProviderToken or PushError.MissingProviderToken or PushError.TopicDisallowed or PushError.Forbidden
            or PushError.Unauthenticated or PushError.PermissionDenied or PushError.SenderIdMismatch => PushAdvice.FixCredentials,
        _ => PushAdvice.FixRequest,
    };

    internal static PushResult Ok(int status, string? id) => new(true, status, PushError.None, null, null, id, null, null);

    internal static PushResult Failed(int status, PushError error, string? reason, string? detail, TimeSpan? retryAfter = null,
        DateTimeOffset? invalidatedAt = null) => new(false, status, error, reason, detail, null, retryAfter, invalidatedAt);

    /// <inheritdoc/>
    public override string ToString() => Succeeded
        ? $"sent {MessageId}"
        : $"{(StatusCode == 0 ? "not sent" : "HTTP " + StatusCode)}: {Error}{(Reason is null ? "" : " (" + Reason + ")")}{(Detail is null ? "" : " " + Detail)}";
}

/// <summary>Sends a notification to one device token. Implemented by <see cref="ApnsClient"/> and <see cref="FcmClient"/>.</summary>
public interface IPushSender
{
    /// <summary>Sends one notification. Safe to call from many threads at once.</summary>
    /// <param name="deviceToken">The device's registration token: APNs hex string or FCM registration token.</param>
    /// <param name="message">What to send.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The outcome; a service refusal is a result with <see cref="PushResult.Succeeded"/> false.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="deviceToken"/> or <paramref name="message"/> is null.</exception>
    /// <exception cref="ArgumentException">The message holds a combination the service cannot express, such as a reserved data key.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<PushResult> SendAsync(string deviceToken, PushMessage message, CancellationToken cancellationToken = default);
}
