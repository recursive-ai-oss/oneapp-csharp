# Sending push notifications

`RecursiveAI.OneApp.Push` is the sending side of push: the code an app's server runs to reach a phone. It talks to Apple's provider API (APNs) and to Firebase Cloud Messaging (FCM, HTTP v1) behind one interface. It needs no OneApp host and runs anywhere .NET 10 runs; it uses only the .NET base library, so it is NativeAOT- and trim-clean. It does not register a device or show a notification on one; that is the app's side.

```csharp
using OneApp.Push;

using var apnsKey = ApnsKey.FromFile("AuthKey_ABC123DEFG.p8", keyId: "ABC123DEFG", teamId: "TEAM123456");
using var apns = new ApnsClient(apnsKey, topic: "com.example.app");

using var account = FcmServiceAccount.FromFile("service-account.json");
using var fcm = new FcmClient(account);

var message = new PushMessage
{
    Title = "Build finished",
    Body = "main is green",
    Data = new Dictionary<string, string> { ["run"] = "1234" },
    CollapseKey = "build",
    TimeToLive = TimeSpan.FromHours(1),
};

PushResult result = await apns.SendAsync(iosToken, message);   // or fcm.SendAsync(androidToken, message)
if (result.Advice == PushAdvice.RemoveToken) { /* forget this token */ }
```

Keep one client per app and environment for the life of the process: both reuse connections and cache their credentials.

## The shared shape

`IPushSender.SendAsync(token, PushMessage)` returns a `PushResult`. A message with no `Title` and `Body` is silent: an APNs background push (`content-available`, priority 5) or an FCM data message. `Badge`, `Sound`, `CollapseKey`, `TimeToLive` and `Priority` map to each service's field. `PushMessage.Apns` (`ApnsOptions`) and `PushMessage.Fcm` (`FcmOptions`) hold what only one service has: topic, push type, id, absolute expiry, subtitle, category, thread id, interruption level, mutable content and relevance score for APNs; channel, icon, colour, tag and image for FCM.

A refusal from the service is a result, never an exception. Exceptions mean misuse: a null argument, a reserved data key (`aps` for APNs; `from`, `message_type`, `google…` and `gcm…` for FCM), or a background push at high priority. A cancelled token throws `OperationCanceledException`; a connection failure or timeout is `PushError.Network`.

`PushResult` has `Succeeded`, `StatusCode`, `Error` (a `PushError`), `Reason` (the service's own text), `Detail`, `MessageId` (`apns-id`, or FCM's `projects/…/messages/…`), `RetryAfter` and, for APNs `Unregistered`, `TokenInvalidatedAt`. `Advice` says what to do next:

| `PushAdvice` | Meaning | Errors |
|---|---|---|
| `RemoveToken` | Delete the token. | `BadDeviceToken`, `Unregistered`, `ExpiredToken` |
| `RetryLater` | Send again with growing delays; honour `RetryAfter`. | `TooManyRequests`, `QuotaExceeded`, `InternalServerError`, `ServiceUnavailable` (also APNs `Shutdown`), `IdleTimeout`, `Network`, `TooManyProviderTokenUpdates`, `ExpiredProviderToken`, `ThirdPartyAuthError` |
| `FixCredentials` | The key, account or project is wrong; every send fails. | `InvalidProviderToken`, `MissingProviderToken`, `TopicDisallowed`, `Forbidden`, `Unauthenticated`, `PermissionDenied`, `SenderIdMismatch` |
| `FixRequest` | This message or token is wrong. | the rest, such as `PayloadTooLarge`, `BadTopic`, `BadPriority`, `InvalidArgument` |

FCM's `INVALID_ARGUMENT` can also mean a malformed registration token, and `NOT_FOUND` without a more specific code usually means a wrong project id, so neither is advised as `RemoveToken`.

## APNs

- **Auth:** an ES256 token made from the `.p8` key, key id and team id (`ApnsKey`). It is reused for 50 minutes: Apple rejects tokens older than an hour and renewals more often than every 20 minutes. `ExpiredProviderToken` renews once when the token is at least 20 minutes old.
- **Connection:** HTTP/2 to `api.push.apple.com` or, with `ApnsEnvironment.Sandbox`, `api.sandbox.push.apple.com`. A token from a development build works only on the sandbox.
- **Headers:** `apns-push-type`, `apns-topic`, `apns-priority`, and when set `apns-id`, `apns-expiration`, `apns-collapse-id`. The topic is the bundle id; VoIP, complication, file-provider, location and push-to-talk types need Apple's suffix, which the caller adds.
- **Local checks** (no request is made): a token that is not hexadecimal is `BadDeviceToken`, a missing topic is `MissingTopic`, a payload over 4096 bytes (5120 for VoIP) is `PayloadTooLarge`.
- **Answers:** every reason of Apple's response table maps to a `PushError`; an unknown one is `Unknown` with `Reason` set. A 410's `timestamp` is `TokenInvalidatedAt`.

## FCM

- **Auth:** the service account's key file signs an RS256 assertion (scope `firebase.messaging`) that is exchanged at the file's `token_uri` for an access token. It is cached until a minute before it expires; a 401 renews it once. A refused exchange is `Unauthenticated` with the endpoint's error text (never the assertion).
- **Request:** `POST https://fcm.googleapis.com/v1/projects/{project}/messages:send` with `token`, `notification`, `data` and an `android` block (`priority`, `ttl`, `collapse_key`, `notification.channel_id/icon/color/tag/sound`). `FcmClient.ValidateOnly` sends `validate_only`.
- **Answers:** the specific `errorCode` in the error details (`UNREGISTERED`, `SENDER_ID_MISMATCH`, `QUOTA_EXCEEDED`, `THIRD_PARTY_AUTH_ERROR`, …) wins over the canonical status; `Retry-After` is read.

## Secrets

Keys come from a path or a string the caller supplies; the library never reads the environment or writes a file. Keys, assertions and tokens are not placed in exceptions, results or `ToString()`. Keep key files out of source control and out of images.
