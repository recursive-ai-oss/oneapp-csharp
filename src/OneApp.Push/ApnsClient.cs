using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace OneApp.Push;

/// <summary>
/// Sends notifications through Apple's provider API (HTTP/2, token-based authentication). One client per app and environment; it is
/// thread-safe and meant to live as long as the process so connections are reused, as Apple asks.
/// </summary>
/// <remarks>
/// The provider token is made once and reused for 50 minutes: Apple refuses tokens older than an hour and refuses renewals more often than
/// every 20 minutes (<c>TooManyProviderTokenUpdates</c>). An <c>ExpiredProviderToken</c> answer renews it and retries once, provided the
/// token is at least 20 minutes old.
/// </remarks>
public sealed class ApnsClient : IPushSender, IDisposable
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(50);
    private static readonly TimeSpan MinimumRenewal = TimeSpan.FromMinutes(20);

    private readonly ApnsKey _key;
    private readonly string? _topic;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly TimeProvider _time;
    private readonly Uri _baseAddress;
    private readonly Lock _tokenLock = new();
    private string? _token;
    private DateTimeOffset _tokenMadeAt;

    /// <summary>Creates a client.</summary>
    /// <param name="key">The authentication key. The client does not dispose it.</param>
    /// <param name="topic">The default topic, normally the app's bundle id; a message's <see cref="ApnsOptions.Topic"/> overrides it.</param>
    /// <param name="environment">Production or sandbox. A token from a development build only works on the sandbox.</param>
    /// <param name="httpClient">An HTTP client to use, for proxies or tests; it must speak HTTP/2. Unset: the client makes its own and disposes it.</param>
    /// <param name="timeProvider">The clock, for tests.</param>
    /// <param name="baseAddress">Replaces the server address, for tests or a relay.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public ApnsClient(ApnsKey key, string? topic = null, ApnsEnvironment environment = ApnsEnvironment.Production,
        HttpClient? httpClient = null, TimeProvider? timeProvider = null, Uri? baseAddress = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        _key = key;
        _topic = topic;
        _ownsHttp = httpClient is null;
        _http = httpClient ?? new HttpClient(new SocketsHttpHandler { EnableMultipleHttp2Connections = true }) { Timeout = TimeSpan.FromSeconds(30) };
        _time = timeProvider ?? TimeProvider.System;
        _baseAddress = baseAddress ?? new Uri(environment == ApnsEnvironment.Production ? "https://api.push.apple.com/" : "https://api.sandbox.push.apple.com/");
    }

    /// <inheritdoc/>
    public async Task<PushResult> SendAsync(string deviceToken, PushMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deviceToken);
        ArgumentNullException.ThrowIfNull(message);
        if (!IsHex(deviceToken))
        {
            return PushResult.Failed(0, PushError.BadDeviceToken, null, "An APNs device token is a non-empty string of hexadecimal digits.");
        }

        ApnsOptions options = message.Apns ?? new ApnsOptions();
        string? topic = options.Topic ?? _topic;
        if (string.IsNullOrEmpty(topic))
        {
            return PushResult.Failed(0, PushError.MissingTopic, null, "Give the app's bundle id as the client's topic or in ApnsOptions.Topic.");
        }

        ApnsPushType type = options.PushType ?? (message.Title is null && message.Body is null && options.Subtitle is null ? ApnsPushType.Background : ApnsPushType.Alert);
        PushPriority priority = message.Priority ?? (type == ApnsPushType.Background ? PushPriority.Normal : PushPriority.High);
        if (type == ApnsPushType.Background && priority == PushPriority.High)
        {
            throw new ArgumentException("An APNs background push must use normal priority.", nameof(message));
        }

        byte[] payload = BuildPayload(message, options, type);
        int limit = type == ApnsPushType.Voip ? 5120 : 4096;
        if (payload.Length > limit)
        {
            return PushResult.Failed(0, PushError.PayloadTooLarge, null, $"The payload is {payload.Length} bytes; APNs accepts {limit}.");
        }

        for (int attempt = 0; ; attempt++)
        {
            string jwt = GetToken(renew: attempt > 0);
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_baseAddress, "3/device/" + deviceToken))
            {
                Version = HttpVersion.Version20,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact,
                Content = new ByteArrayContent(payload),
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.TryAddWithoutValidation("authorization", "bearer " + jwt);
            request.Headers.TryAddWithoutValidation("apns-push-type", PushTypeName(type));
            request.Headers.TryAddWithoutValidation("apns-topic", topic);
            request.Headers.TryAddWithoutValidation("apns-priority", priority == PushPriority.High ? "10" : "5");
            if (options.Id is { } id)
            {
                request.Headers.TryAddWithoutValidation("apns-id", id.ToString("D", CultureInfo.InvariantCulture));
            }

            if (ExpirationSeconds(message, options) is { } expiration)
            {
                request.Headers.TryAddWithoutValidation("apns-expiration", expiration.ToString(CultureInfo.InvariantCulture));
            }

            if (message.CollapseKey is { } collapse)
            {
                request.Headers.TryAddWithoutValidation("apns-collapse-id", collapse);
            }

            PushResult result;
            try
            {
                using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                result = await ReadAsync(response, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException e)
            {
                return PushResult.Failed(0, PushError.Network, null, e.Message);
            }
            catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
            {
                return PushResult.Failed(0, PushError.Network, null, "The request timed out: " + e.Message);
            }

            if (result.Error == PushError.ExpiredProviderToken && attempt == 0 && _time.GetUtcNow() - _tokenMadeAt >= MinimumRenewal)
            {
                continue;
            }

            return result;
        }
    }

    /// <summary>Releases the HTTP client when the client made it.</summary>
    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    private string GetToken(bool renew)
    {
        lock (_tokenLock)
        {
            DateTimeOffset now = _time.GetUtcNow();
            if (_token is null || renew || now - _tokenMadeAt >= TokenLifetime)
            {
                _token = _key.CreateToken(now);
                _tokenMadeAt = now;
            }

            return _token;
        }
    }

    private static async Task<PushResult> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        int status = (int)response.StatusCode;
        string? apnsId = response.Headers.TryGetValues("apns-id", out var ids) ? ids.FirstOrDefault() : null;
        if (status == 200)
        {
            return PushResult.Ok(status, apnsId);
        }

        string? reason = null;
        DateTimeOffset? invalidated = null;
        byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        if (body.Length > 0)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(body);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    if (doc.RootElement.TryGetProperty("reason", out JsonElement r) && r.ValueKind == JsonValueKind.String)
                    {
                        reason = r.GetString();
                    }

                    // Milliseconds since the epoch: when a 410 token stopped being valid.
                    if (doc.RootElement.TryGetProperty("timestamp", out JsonElement t) && t.ValueKind == JsonValueKind.Number
                        && t.TryGetInt64(out long ms) && ms >= 0 && ms <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
                    {
                        invalidated = DateTimeOffset.FromUnixTimeMilliseconds(ms);
                    }
                }
            }
            catch (JsonException)
            {
                // A body that is not JSON (a proxy's page, say) leaves the reason unset; the status decides below.
            }
        }

        PushError error = reason is null ? ErrorForStatus(status) : ParseReason(reason);
        PushResult failed = PushResult.Failed(status, error, reason, null, null, invalidated);
        return apnsId is null ? failed : new PushResult(false, status, error, reason, null, apnsId, null, invalidated);
    }

    private static PushError ErrorForStatus(int status) => status switch
    {
        410 => PushError.Unregistered,
        413 => PushError.PayloadTooLarge,
        429 => PushError.TooManyRequests,
        >= 500 and < 600 => status == 503 ? PushError.ServiceUnavailable : PushError.InternalServerError,
        403 => PushError.Forbidden,
        _ => PushError.Unknown,
    };

    /// <summary>The reasons of Apple's "Handling notification responses from APNs".</summary>
    internal static PushError ParseReason(string reason) => reason switch
    {
        "BadDeviceToken" => PushError.BadDeviceToken,
        "Unregistered" => PushError.Unregistered,
        "DeviceTokenNotForTopic" => PushError.DeviceTokenNotForTopic,
        "ExpiredToken" => PushError.ExpiredToken,
        "InvalidProviderToken" or "UnrelatedKeyIdInToken" => PushError.InvalidProviderToken,
        "ExpiredProviderToken" => PushError.ExpiredProviderToken,
        "MissingProviderToken" => PushError.MissingProviderToken,
        "TooManyProviderTokenUpdates" => PushError.TooManyProviderTokenUpdates,
        "TopicDisallowed" => PushError.TopicDisallowed,
        "BadTopic" => PushError.BadTopic,
        "MissingTopic" => PushError.MissingTopic,
        "InvalidPushType" => PushError.InvalidPushType,
        "BadPriority" => PushError.BadPriority,
        "BadExpirationDate" => PushError.BadExpirationDate,
        "BadCollapseId" => PushError.BadCollapseId,
        "BadMessageId" => PushError.BadMessageId,
        "PayloadEmpty" => PushError.PayloadEmpty,
        "PayloadTooLarge" => PushError.PayloadTooLarge,
        "TooManyRequests" => PushError.TooManyRequests,
        "InternalServerError" => PushError.InternalServerError,
        "ServiceUnavailable" or "Shutdown" => PushError.ServiceUnavailable,
        "IdleTimeout" => PushError.IdleTimeout,
        "Forbidden" or "BadCertificate" or "BadCertificateEnvironment" or "BadEnvironmentKeyIdInToken" => PushError.Forbidden,
        "BadPath" or "MethodNotAllowed" or "MissingDeviceToken" or "DuplicateHeaders" => PushError.BadRequest,
        _ => PushError.Unknown,
    };

    private static bool IsHex(string token)
    {
        if (token.Length == 0)
        {
            return false;
        }

        foreach (char c in token)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static string PushTypeName(ApnsPushType type) => type switch
    {
        ApnsPushType.Alert => "alert",
        ApnsPushType.Background => "background",
        ApnsPushType.Voip => "voip",
        ApnsPushType.Complication => "complication",
        ApnsPushType.FileProvider => "fileprovider",
        ApnsPushType.Location => "location",
        ApnsPushType.PushToTalk => "pushtotalk",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    private long? ExpirationSeconds(PushMessage message, ApnsOptions options)
    {
        if (options.ExpiresAt is { } at)
        {
            return Math.Max(0, at.ToUnixTimeSeconds());
        }

        if (message.TimeToLive is { } ttl)
        {
            // Zero means "do not store": APNs wants the literal 0, not a time.
            return ttl <= TimeSpan.Zero ? 0 : _time.GetUtcNow().ToUnixTimeSeconds() + (long)ttl.TotalSeconds;
        }

        return null;
    }

    internal static byte[] BuildPayload(PushMessage message, ApnsOptions options, ApnsPushType type)
    {
        bool background = type == ApnsPushType.Background;
        bool hasAlert = message.Title is not null || message.Body is not null || options.Subtitle is not null;
        if (background && (hasAlert || message.Badge is not null || message.Sound is not null))
        {
            throw new ArgumentException("An APNs background push carries no alert, badge or sound.", nameof(message));
        }

        return Jwt.Json(w =>
        {
            w.WriteStartObject();
            w.WriteStartObject("aps");
            if (hasAlert)
            {
                w.WriteStartObject("alert");
                if (message.Title is not null)
                {
                    w.WriteString("title", message.Title);
                }

                if (options.Subtitle is not null)
                {
                    w.WriteString("subtitle", options.Subtitle);
                }

                if (message.Body is not null)
                {
                    w.WriteString("body", message.Body);
                }

                w.WriteEndObject();
            }

            if (message.Badge is { } badge)
            {
                w.WriteNumber("badge", badge);
            }

            if (message.Sound is not null)
            {
                w.WriteString("sound", message.Sound);
            }

            if (background)
            {
                w.WriteNumber("content-available", 1);
            }

            if (options.MutableContent)
            {
                w.WriteNumber("mutable-content", 1);
            }

            if (options.Category is not null)
            {
                w.WriteString("category", options.Category);
            }

            if (options.ThreadId is not null)
            {
                w.WriteString("thread-id", options.ThreadId);
            }

            if (options.InterruptionLevel is { } level)
            {
                w.WriteString("interruption-level", level switch
                {
                    ApnsInterruptionLevel.Passive => "passive",
                    ApnsInterruptionLevel.TimeSensitive => "time-sensitive",
                    ApnsInterruptionLevel.Critical => "critical",
                    _ => "active",
                });
            }

            if (options.RelevanceScore is { } score)
            {
                w.WriteNumber("relevance-score", score);
            }

            w.WriteEndObject();
            if (message.Data is not null)
            {
                foreach (KeyValuePair<string, string> pair in message.Data)
                {
                    if (pair.Key == "aps")
                    {
                        throw new ArgumentException("The data key 'aps' is reserved by APNs.", nameof(message));
                    }

                    w.WriteString(pair.Key, pair.Value);
                }
            }

            w.WriteEndObject();
        });
    }
}
