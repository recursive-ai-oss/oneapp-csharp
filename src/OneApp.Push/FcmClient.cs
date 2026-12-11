using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace OneApp.Push;

/// <summary>
/// Sends notifications through Firebase Cloud Messaging's HTTP v1 API. It exchanges the service account's signed assertion for an
/// access token, caches it until a minute before it expires, and renews it once when FCM answers 401. Thread-safe; keep one per project.
/// </summary>
public sealed class FcmClient : IPushSender, IDisposable
{
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(1);

    private readonly FcmServiceAccount _account;
    private readonly string _projectId;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly TimeProvider _time;
    private readonly Uri _sendAddress;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _expiresAt;

    /// <summary>Creates a client.</summary>
    /// <param name="account">The service account. The client does not dispose it.</param>
    /// <param name="projectId">The project to send for. Unset: the account's project.</param>
    /// <param name="httpClient">An HTTP client to use, for proxies or tests. Unset: the client makes its own and disposes it.</param>
    /// <param name="timeProvider">The clock, for tests.</param>
    /// <param name="sendBaseAddress">Replaces <c>https://fcm.googleapis.com/</c>, for tests or a relay.</param>
    /// <exception cref="ArgumentNullException"><paramref name="account"/> is null.</exception>
    public FcmClient(FcmServiceAccount account, string? projectId = null, HttpClient? httpClient = null,
        TimeProvider? timeProvider = null, Uri? sendBaseAddress = null)
    {
        ArgumentNullException.ThrowIfNull(account);
        _account = account;
        _projectId = projectId ?? account.ProjectId;
        _ownsHttp = httpClient is null;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _time = timeProvider ?? TimeProvider.System;
        _sendAddress = new Uri(sendBaseAddress ?? new Uri("https://fcm.googleapis.com/"),
            "v1/projects/" + Uri.EscapeDataString(_projectId) + "/messages:send");
    }

    /// <summary>When true FCM checks the message and answers, but delivers nothing (<c>validate_only</c>).</summary>
    public bool ValidateOnly { get; init; }

    /// <inheritdoc/>
    public async Task<PushResult> SendAsync(string deviceToken, PushMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deviceToken);
        ArgumentNullException.ThrowIfNull(message);
        if (deviceToken.Length == 0)
        {
            return PushResult.Failed(0, PushError.BadDeviceToken, null, "The registration token is empty.");
        }

        byte[] body = BuildBody(deviceToken, message, ValidateOnly);
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                (string? token, PushResult? tokenFailure) = await GetAccessTokenAsync(attempt > 0, cancellationToken).ConfigureAwait(false);
                if (token is null)
                {
                    return tokenFailure!;
                }

                using var request = new HttpRequestMessage(HttpMethod.Post, _sendAddress) { Content = new ByteArrayContent(body) };
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                PushResult result = await ReadAsync(response, cancellationToken).ConfigureAwait(false);
                if (result.StatusCode == 401 && attempt == 0)
                {
                    continue;
                }

                return result;
            }
        }
        catch (HttpRequestException e)
        {
            return PushResult.Failed(0, PushError.Network, null, e.Message);
        }
        catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            return PushResult.Failed(0, PushError.Network, null, "The request timed out: " + e.Message);
        }
    }

    /// <summary>Releases the HTTP client when the client made it.</summary>
    public void Dispose()
    {
        _tokenGate.Dispose();
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    private async Task<(string? Token, PushResult? Failure)> GetAccessTokenAsync(bool renew, CancellationToken cancellationToken)
    {
        await _tokenGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            DateTimeOffset now = _time.GetUtcNow();
            if (!renew && _accessToken is not null && now < _expiresAt - Margin)
            {
                return (_accessToken, null);
            }

            string assertion = _account.CreateAssertion(now);
            using var request = new HttpRequestMessage(HttpMethod.Post, _account.TokenUri)
            {
                Content = new FormUrlEncodedContent(
                [
                    new KeyValuePair<string, string>("grant_type", "urn:ietf:params:oauth:grant-type:jwt-bearer"),
                    new KeyValuePair<string, string>("assertion", assertion),
                ]),
            };
            using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            string? accessToken = null;
            long expiresIn = 3600;
            string? error = null;
            string? description = null;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(bytes);
                JsonElement root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    accessToken = StringProperty(root, "access_token");
                    error = StringProperty(root, "error");
                    description = StringProperty(root, "error_description");
                    if (root.TryGetProperty("expires_in", out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out long seconds) && seconds > 0)
                    {
                        expiresIn = seconds;
                    }
                }
            }
            catch (JsonException)
            {
                // Not JSON: reported below by status.
            }

            if (!response.IsSuccessStatusCode || string.IsNullOrEmpty(accessToken))
            {
                // The error text of the token endpoint names the problem (invalid_grant, invalid_scope); it holds no secret.
                return (null, PushResult.Failed((int)response.StatusCode, PushError.Unauthenticated, error,
                    "The access token could not be fetched" + (description is null ? "." : ": " + description)));
            }

            _accessToken = accessToken;
            _expiresAt = now.AddSeconds(expiresIn);
            return (accessToken, null);
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    private static string? StringProperty(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

    private static async Task<PushResult> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        int status = (int)response.StatusCode;
        byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        string? name = null;
        string? errorStatus = null;
        string? errorCode = null;
        string? message = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes);
            JsonElement root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                name = StringProperty(root, "name");
                if (root.TryGetProperty("error", out JsonElement err) && err.ValueKind == JsonValueKind.Object)
                {
                    errorStatus = StringProperty(err, "status");
                    message = StringProperty(err, "message");
                    // The specific code sits in a details entry typed google.firebase.fcm.v1.FcmError.
                    if (err.TryGetProperty("details", out JsonElement details) && details.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement d in details.EnumerateArray())
                        {
                            if (d.ValueKind == JsonValueKind.Object && StringProperty(d, "errorCode") is { } code)
                            {
                                errorCode = code;
                                break;
                            }
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
            // A non-JSON body (a proxy's page) leaves the fields unset; the status decides.
        }

        if (response.IsSuccessStatusCode)
        {
            return PushResult.Ok(status, name);
        }

        string? reason = errorCode ?? errorStatus;
        PushError error = reason is null ? ErrorForStatus(status) : ParseCode(reason, status);
        TimeSpan? retryAfter = null;
        RetryConditionHeaderValue? header = response.Headers.RetryAfter;
        if (header?.Delta is { } delta && delta >= TimeSpan.Zero)
        {
            retryAfter = delta;
        }
        else if (header?.Date is { } date)
        {
            TimeSpan wait = date - DateTimeOffset.UtcNow;
            retryAfter = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        return PushResult.Failed(status, error, reason, message, retryAfter);
    }

    private static PushError ErrorForStatus(int status) => status switch
    {
        400 => PushError.InvalidArgument,
        401 => PushError.Unauthenticated,
        403 => PushError.PermissionDenied,
        404 => PushError.NotFound,
        429 => PushError.QuotaExceeded,
        503 => PushError.ServiceUnavailable,
        >= 500 and < 600 => PushError.InternalServerError,
        _ => PushError.Unknown,
    };

    /// <summary>FCM's <c>ErrorCode</c> values and the canonical status strings of the v1 reference.</summary>
    internal static PushError ParseCode(string code, int status) => code switch
    {
        "INVALID_ARGUMENT" or "FAILED_PRECONDITION" or "OUT_OF_RANGE" => PushError.InvalidArgument,
        "UNREGISTERED" => PushError.Unregistered,
        "SENDER_ID_MISMATCH" => PushError.SenderIdMismatch,
        "QUOTA_EXCEEDED" or "RESOURCE_EXHAUSTED" => PushError.QuotaExceeded,
        "UNAVAILABLE" or "DEADLINE_EXCEEDED" => PushError.ServiceUnavailable,
        "INTERNAL" => PushError.InternalServerError,
        "THIRD_PARTY_AUTH_ERROR" => PushError.ThirdPartyAuthError,
        "UNAUTHENTICATED" => PushError.Unauthenticated,
        "PERMISSION_DENIED" => PushError.PermissionDenied,
        "NOT_FOUND" => PushError.NotFound,
        _ => ErrorForStatus(status),
    };

    internal static byte[] BuildBody(string deviceToken, PushMessage m, bool validateOnly)
    {
        FcmOptions options = m.Fcm ?? new FcmOptions();
        bool hasNotification = m.Title is not null || m.Body is not null || options.ImageUrl is not null;
        return Jwt.Json(w =>
        {
            w.WriteStartObject();
            w.WriteStartObject("message");
            w.WriteString("token", deviceToken);
            if (hasNotification)
            {
                w.WriteStartObject("notification");
                if (m.Title is not null)
                {
                    w.WriteString("title", m.Title);
                }

                if (m.Body is not null)
                {
                    w.WriteString("body", m.Body);
                }

                if (options.ImageUrl is not null)
                {
                    w.WriteString("image", options.ImageUrl);
                }

                w.WriteEndObject();
            }

            if (m.Data is { Count: > 0 })
            {
                w.WriteStartObject("data");
                foreach (KeyValuePair<string, string> pair in m.Data)
                {
                    CheckDataKey(pair.Key);
                    w.WriteString(pair.Key, pair.Value);
                }

                w.WriteEndObject();
            }

            bool android = m.Priority is not null || m.TimeToLive is not null || m.CollapseKey is not null
                || options.ChannelId is not null || options.Icon is not null || options.Color is not null || options.Tag is not null
                || (hasNotification && m.Sound is not null);
            if (android)
            {
                w.WriteStartObject("android");
                if (m.CollapseKey is not null)
                {
                    w.WriteString("collapse_key", m.CollapseKey);
                }

                if (m.Priority is { } priority)
                {
                    w.WriteString("priority", priority == PushPriority.High ? "HIGH" : "NORMAL");
                }

                if (m.TimeToLive is { } ttl)
                {
                    w.WriteString("ttl", (ttl <= TimeSpan.Zero ? 0 : (long)ttl.TotalSeconds).ToString(CultureInfo.InvariantCulture) + "s");
                }

                if (hasNotification && (options.ChannelId is not null || options.Icon is not null || options.Color is not null || options.Tag is not null || m.Sound is not null))
                {
                    w.WriteStartObject("notification");
                    if (options.ChannelId is not null)
                    {
                        w.WriteString("channel_id", options.ChannelId);
                    }

                    if (options.Icon is not null)
                    {
                        w.WriteString("icon", options.Icon);
                    }

                    if (options.Color is not null)
                    {
                        w.WriteString("color", options.Color);
                    }

                    if (options.Tag is not null)
                    {
                        w.WriteString("tag", options.Tag);
                    }

                    if (m.Sound is not null)
                    {
                        w.WriteString("sound", m.Sound);
                    }

                    w.WriteEndObject();
                }

                w.WriteEndObject();
            }

            w.WriteEndObject();
            if (validateOnly)
            {
                w.WriteBoolean("validate_only", true);
            }

            w.WriteEndObject();
        });
    }

    private static void CheckDataKey(string key)
    {
        if (key.Length == 0 || key == "from" || key == "message_type"
            || key.StartsWith("google", StringComparison.OrdinalIgnoreCase) || key.StartsWith("gcm", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The data key '{key}' is reserved by FCM.", nameof(key));
        }
    }
}
