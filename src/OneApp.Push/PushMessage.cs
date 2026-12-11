namespace OneApp.Push;

/// <summary>
/// A notification for one device. The shared fields map onto both services; <see cref="Apns"/> and <see cref="Fcm"/> reach what only one has.
/// Immutable by convention: build with an object initializer and reuse for many tokens.
/// </summary>
public sealed class PushMessage
{
    /// <summary>The alert's title. With <see cref="Body"/> unset too, the message is silent (a data or background push).</summary>
    public string? Title { get; init; }

    /// <summary>The alert's text.</summary>
    public string? Body { get; init; }

    /// <summary>
    /// App data delivered with the notification. APNs puts the pairs beside <c>aps</c> in the payload (the key <c>aps</c> is reserved);
    /// FCM sends them as the message's <c>data</c> map (keys <c>from</c>, <c>message_type</c> and those starting with <c>google</c> or <c>gcm</c> are reserved).
    /// </summary>
    public IReadOnlyDictionary<string, string>? Data { get; init; }

    /// <summary>The number the app icon shows (APNs only; Android ignores it). Zero clears it.</summary>
    public int? Badge { get; init; }

    /// <summary>The sound: <c>"default"</c> or the name of a sound file in the app.</summary>
    public string? Sound { get; init; }

    /// <summary>
    /// Newer notifications with the same key replace older undelivered ones: APNs <c>apns-collapse-id</c> (at most 64 bytes) and FCM <c>collapse_key</c>.
    /// </summary>
    public string? CollapseKey { get; init; }

    /// <summary>
    /// How long the service keeps the notification for an offline device; zero means deliver now or drop. Unset leaves the service's default
    /// (APNs stores it once, FCM keeps it four weeks). Whole seconds are sent.
    /// </summary>
    public TimeSpan? TimeToLive { get; init; }

    /// <summary>The delivery priority. Unset: APNs uses 10 for alerts and 5 for background pushes; FCM uses its own default.</summary>
    public PushPriority? Priority { get; init; }

    /// <summary>Options only APNs understands.</summary>
    public ApnsOptions? Apns { get; init; }

    /// <summary>Options only FCM understands.</summary>
    public FcmOptions? Fcm { get; init; }
}

/// <summary>APNs-only options of a <see cref="PushMessage"/>.</summary>
public sealed class ApnsOptions
{
    /// <summary>The topic (the app's bundle id, with a suffix for some push types). Unset: the client's default topic.</summary>
    public string? Topic { get; init; }

    /// <summary>The push type. Unset: <see cref="ApnsPushType.Alert"/> when the message has a title or body, otherwise <see cref="ApnsPushType.Background"/>.</summary>
    public ApnsPushType? PushType { get; init; }

    /// <summary>A UUID that identifies the notification (<c>apns-id</c>); APNs makes one when unset.</summary>
    public Guid? Id { get; init; }

    /// <summary>An absolute expiration; wins over <see cref="PushMessage.TimeToLive"/>.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>A line under the title.</summary>
    public string? Subtitle { get; init; }

    /// <summary>The notification category (action buttons registered by the app).</summary>
    public string? Category { get; init; }

    /// <summary>Groups notifications in the notification centre.</summary>
    public string? ThreadId { get; init; }

    /// <summary>How prominently the alert is shown.</summary>
    public ApnsInterruptionLevel? InterruptionLevel { get; init; }

    /// <summary>Sets <c>mutable-content</c> so a notification service extension can change the alert before it shows.</summary>
    public bool MutableContent { get; init; }

    /// <summary>Orders the notification among the app's others in a summary, 0 to 1.</summary>
    public double? RelevanceScore { get; init; }
}

/// <summary>FCM-only options of a <see cref="PushMessage"/>.</summary>
public sealed class FcmOptions
{
    /// <summary>The notification channel on Android 8 and later. The channel must exist in the app.</summary>
    public string? ChannelId { get; init; }

    /// <summary>The small icon's drawable name in the app.</summary>
    public string? Icon { get; init; }

    /// <summary>The icon's colour as <c>#rrggbb</c>.</summary>
    public string? Color { get; init; }

    /// <summary>A tag: a new notification with the same tag replaces the shown one.</summary>
    public string? Tag { get; init; }

    /// <summary>The URL of an image shown in the notification.</summary>
    public string? ImageUrl { get; init; }
}
