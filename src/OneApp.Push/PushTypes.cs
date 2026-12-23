namespace OneApp.Push;

/// <summary>How urgently a notification should reach the device.</summary>
public enum PushPriority
{
    /// <summary>Delivered when the device is awake enough to save power (APNs priority 5, FCM <c>NORMAL</c>).</summary>
    Normal,

    /// <summary>Delivered immediately (APNs priority 10, FCM <c>HIGH</c>). Not allowed for APNs background pushes.</summary>
    High,
}

/// <summary>The kind of an APNs notification, sent as the <c>apns-push-type</c> header.</summary>
public enum ApnsPushType
{
    /// <summary>Shows an alert, plays a sound or sets the badge.</summary>
    Alert,

    /// <summary>Wakes the app silently (<c>content-available</c>). Always priority 5.</summary>
    Background,

    /// <summary>A VoIP call. The topic is the bundle id plus <c>.voip</c>.</summary>
    Voip,

    /// <summary>A watch complication update. The topic is the bundle id plus <c>.complication</c>.</summary>
    Complication,

    /// <summary>A file-provider change signal. The topic is the bundle id plus <c>.pushkit.fileprovider</c>.</summary>
    FileProvider,

    /// <summary>A location query. The topic is the bundle id plus <c>.location-query</c>.</summary>
    Location,

    /// <summary>A push-to-talk event. The topic is the bundle id plus <c>.voip-ptt</c>.</summary>
    PushToTalk,
}

/// <summary>How prominently iOS presents an alert (<c>interruption-level</c>).</summary>
public enum ApnsInterruptionLevel
{
    /// <summary>Delivered quietly, without lighting the screen or playing a sound.</summary>
    Passive,

    /// <summary>The default: lights the screen and may play a sound.</summary>
    Active,

    /// <summary>Breaks through Focus modes for a time-sensitive event.</summary>
    TimeSensitive,

    /// <summary>Critical alerts; needs an entitlement from Apple.</summary>
    Critical,
}

/// <summary>Which APNs server a client talks to.</summary>
public enum ApnsEnvironment
{
    /// <summary><c>api.push.apple.com</c>: apps from the App Store and TestFlight.</summary>
    Production,

    /// <summary><c>api.sandbox.push.apple.com</c>: apps built and signed for development.</summary>
    Sandbox,
}

/// <summary>What went wrong with a send, merged from APNs reasons, FCM error codes and local checks.</summary>
public enum PushError
{
    /// <summary>The send succeeded.</summary>
    None,

    /// <summary>A reason or code this library does not know; <see cref="PushResult.Reason"/> holds the service's text.</summary>
    Unknown,

    /// <summary>The request never got an answer: connection failure, TLS failure or timeout.</summary>
    Network,

    // Shared by both services.

    /// <summary>The token is not valid for this app or is malformed (APNs <c>BadDeviceToken</c>).</summary>
    BadDeviceToken,

    /// <summary>The token is no longer registered: the app was removed or the token rotated. Stop sending to it.</summary>
    Unregistered,

    /// <summary>Too many requests to the service or for the token. Back off.</summary>
    TooManyRequests,

    /// <summary>The payload is over the service's size limit (4096 bytes for APNs).</summary>
    PayloadTooLarge,

    /// <summary>The service had an internal error.</summary>
    InternalServerError,

    /// <summary>The service is unavailable or shutting down.</summary>
    ServiceUnavailable,

    // APNs.

    /// <summary>The token belongs to a different app than the topic (<c>DeviceTokenNotForTopic</c>).</summary>
    DeviceTokenNotForTopic,

    /// <summary>The token has expired (<c>ExpiredToken</c>).</summary>
    ExpiredToken,

    /// <summary>The authentication token is not accepted: wrong key, key id or team id (<c>InvalidProviderToken</c>, <c>UnrelatedKeyIdInToken</c>).</summary>
    InvalidProviderToken,

    /// <summary>The authentication token has expired (<c>ExpiredProviderToken</c>).</summary>
    ExpiredProviderToken,

    /// <summary>No authentication token was sent (<c>MissingProviderToken</c>).</summary>
    MissingProviderToken,

    /// <summary>The authentication token was renewed too often (<c>TooManyProviderTokenUpdates</c>).</summary>
    TooManyProviderTokenUpdates,

    /// <summary>The key is not allowed to send for this topic (<c>TopicDisallowed</c>).</summary>
    TopicDisallowed,

    /// <summary>The topic is malformed (<c>BadTopic</c>).</summary>
    BadTopic,

    /// <summary>No topic was given (<c>MissingTopic</c>).</summary>
    MissingTopic,

    /// <summary>The push type header is wrong for the payload or topic (<c>InvalidPushType</c>).</summary>
    InvalidPushType,

    /// <summary>The priority is not allowed for the push type (<c>BadPriority</c>).</summary>
    BadPriority,

    /// <summary>The expiration is malformed (<c>BadExpirationDate</c>).</summary>
    BadExpirationDate,

    /// <summary>The collapse id is over 64 bytes (<c>BadCollapseId</c>).</summary>
    BadCollapseId,

    /// <summary>The notification id is not a UUID (<c>BadMessageId</c>).</summary>
    BadMessageId,

    /// <summary>The payload is empty (<c>PayloadEmpty</c>).</summary>
    PayloadEmpty,

    /// <summary>The server closed an idle connection (<c>IdleTimeout</c>).</summary>
    IdleTimeout,

    /// <summary>The key or certificate may not use this action or server (<c>Forbidden</c>, <c>BadCertificate</c>, <c>BadCertificateEnvironment</c>, <c>BadEnvironmentKeyIdInToken</c>).</summary>
    Forbidden,

    /// <summary>The request line was wrong: path or method (<c>BadPath</c>, <c>MethodNotAllowed</c>, <c>MissingDeviceToken</c>, <c>DuplicateHeaders</c>).</summary>
    BadRequest,

    // FCM.

    /// <summary>A field of the message is invalid, which can also mean a malformed token (<c>INVALID_ARGUMENT</c>).</summary>
    InvalidArgument,

    /// <summary>The credentials were not accepted (<c>UNAUTHENTICATED</c>, or the token exchange failed).</summary>
    Unauthenticated,

    /// <summary>The account may not send for this project (<c>PERMISSION_DENIED</c>); often the Cloud Messaging API is not enabled.</summary>
    PermissionDenied,

    /// <summary>The sending project does not match the one the token was registered with (<c>SENDER_ID_MISMATCH</c>).</summary>
    SenderIdMismatch,

    /// <summary>The project's send quota or the token's rate was exceeded (<c>QUOTA_EXCEEDED</c>).</summary>
    QuotaExceeded,

    /// <summary>Firebase could not reach Apple's service for an iOS token (<c>THIRD_PARTY_AUTH_ERROR</c>).</summary>
    ThirdPartyAuthError,

    /// <summary>The project or resource was not found (<c>NOT_FOUND</c>). Without a more specific code this is usually a wrong project id.</summary>
    NotFound,
}

/// <summary>What a caller should do next after a send.</summary>
public enum PushAdvice
{
    /// <summary>Nothing: the send succeeded.</summary>
    None,

    /// <summary>Delete the device token from the app's store; the device will register a new one.</summary>
    RemoveToken,

    /// <summary>Send the same notification again later, with growing delays (and <see cref="PushResult.RetryAfter"/> when given).</summary>
    RetryLater,

    /// <summary>The message or token is wrong; sending it again unchanged fails the same way.</summary>
    FixRequest,

    /// <summary>The sender's key, account or project setup is wrong; every send fails until it is fixed.</summary>
    FixCredentials,
}
