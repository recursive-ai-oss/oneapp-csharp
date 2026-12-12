# Push notifications

Two halves: the app on the phone registers and receives (`AppShell`, in `RecursiveAI.OneApp`), and the app's server sends (`RecursiveAI.OneApp.Push`, below).

## Receiving in the app

```csharp
var host = AppHost.Create(new AppOptions(page)
{
    Push = new PushConfiguration { SenderId = "123456789012" },   // Android only; iOS ignores it
});
host.Shell.PushTokenChanged += t => Upload(t.Provider, t.Value);   // the first token and every refresh
host.Shell.PushReceived += m => Show(m.Title, m.Body, m.Data);    // a message while the app runs
host.Shell.PushOpened += m => Route(m.Data);                      // the user tapped a push notification, also the one that started the app
var token = await host.Shell.RegisterForPushAsync();              // asks for the notification permission the first time
```

- `AppShell.PushSupported` is true on Android and iOS. Everywhere else, and when the app runs on stand-ins (headless), `RegisterForPushAsync` throws `ShellUnavailableException`.
- Events are raised on the UI thread, like every shell callback. `RegisterForPushAsync` and `UnregisterFromPushAsync` resume on it too. `AppShell.PushToken` holds the current token.
- Set `AppOptions.Push` (even to an empty `PushConfiguration`) to open the push service when the app starts, and subscribe before the first window opens: a tap that launched the app is delivered as soon as the service is open. Without it the service opens at the first `RegisterForPushAsync`.
- `PushMessage` is the same on both phones: `Title`, `Body`, `Data` (the app's own keys), `Badge` and `Sound` (iOS), `CollapseKey`, `MessageId`, `IsSilent`, `RawJson`. Which event fires when, and the failures `RegisterForPushAsync` throws (`NotificationPermissionException`, `PushException` with `Failure`), are in the OnePlatform documentation of `PushService`, which this wraps.
- The token is what the server gives `RecursiveAI.OneApp.Push`: `PushProvider.Apns` for `ApnsClient`, `PushProvider.Fcm` for `FcmClient`.

### Whether a push shows while the app is in front

By default each phone does what it always did for a message that arrives while the app is in front: iOS shows its banner, Android shows nothing. `AppShell.ShowPushInForeground` lets the app choose per message:

```csharp
host.Shell.ShowPushInForeground = m => m.Data.ContainsKey("urgent");   // true shows it too, false keeps it to PushReceived
```

It is called on the UI thread just before `PushReceived`, only for messages with a title or body, and applies from the next message whether set before or after the first registration. On Android a message shown this way is an ordinary notification of the app: choosing it brings the app up but does not raise `PushOpened`. A message that arrives while the app is away is always shown by the system. A desktop notification has the same choice for macOS: `AppNotification.ShowWhileAppInFront` (default true); false keeps it out of sight while the app is in front, and Linux and Windows, which show a notification whatever the app is doing, ignore it.

### What the project declares

One property does the packaging work for both phones:

```xml
<OneAppPush>true</OneAppPush>
```

- **iOS:** `oneapp package`/`install` for a device adds the `aps-environment` entitlement (the provisioning profile's own value, else `development` for a development profile and `production` otherwise) and `remote-notification` to `UIBackgroundModes`, so a message with `content-available` can wake the app. The profile must have the Push Notifications capability (enable it on the App ID); without it the build stops with `profile_without_push` and says what to enable. A simulator build carries `aps-environment` = `development` in the executable, which is what makes the simulator issue a real sandbox token. The simulator delivers alert pushes only: the system there drops a `content-available` message ("only supported on-device"), so a silent message in front or away is a device check. An alert push while the app is in front raises `PushReceived` with its payload and the system shows its banner.
- **Android:** the manifest gets the receiver (`dev.oneplatform.OnePlatformPushReceiver`, which the platform's dex carries), the `com.google.android.c2dm.permission.RECEIVE` and `POST_NOTIFICATIONS` permissions, and the package visibility entry for Google Play services.

### Android: with and without Firebase

Google Play services no longer answers the plain registration intent (`DEPRECATED_ENDPOINT`), and Google documents the current token route only as Firebase's own client library. So there are two states:

- **Without the Firebase adapter**: the receiving side works for messages Play services broadcasts, but `RegisterForPushAsync` throws `PushException` with `PushFailure.NotAvailable` and `Code` `DEPRECATED_ENDPOINT`.
- **With the Firebase adapter**: reference the build-only package `RecursiveAI.OnePlatform.Firebase` and give the app its Firebase project's values. `RegisterForPushAsync` then returns a real FCM token, and `PushTokenChanged`, `PushReceived` and `PushOpened` fire as on iOS; nothing else in the app's code changes.

```xml
<PackageReference Include="RecursiveAI.OnePlatform.Firebase" Version="..." />
<OneAppId>com.example.notes</OneAppId>   <!-- the package name of the Android app registered in your Firebase project -->
```

```csharp
Push = new PushConfiguration
{
    SenderId = "123456789012",                                // project_number
    FirebaseApplicationId = "1:123456789012:android:abc...",   // google-services.json: mobilesdk_app_id
    FirebaseApiKey = "AIza...",                               // current_key
    FirebaseProjectId = "my-project",                         // project_id
},
```

Give the values once, at build time, in the project, so a process that a message starts for a stopped app has them before any of your code runs:

```xml
<OneAppFirebaseConfig>google-services.json</OneAppFirebaseConfig>   <!-- path from the project folder; the client for OneAppId is used -->
<!-- or each value, which also overrides the file's: -->
<OneAppFirebaseApplicationId>1:123456789012:android:abc...</OneAppFirebaseApplicationId>
<OneAppFirebaseApiKey>AIza...</OneAppFirebaseApiKey>
<OneAppFirebaseProjectId>my-project</OneAppFirebaseProjectId>
<OneAppFirebaseSenderId>123456789012</OneAppFirebaseSenderId>   <!-- optional: the project number inside the application id -->
```

The packager writes them into the package as the string resources Firebase starts itself from (`google_app_id`, `google_api_key`, `gcm_defaultSenderId`, `project_id`, `google_storage_bucket`). With them, `PushConfiguration` needs no Firebase values; values it does carry still work. Without them at build time a notification message cannot start a stopped app (Firebase logs that the default app has no options and shows nothing), so the build prints a warning, and `RegisterForPushAsync` throws `PushException` with `PushFailure.NotConfigured` unless `PushConfiguration` has the values. Values given in part, a file that is missing, not JSON or not a `google-services.json`, or one with no client for the app's package name stop the build with `firebase_values_incomplete`, `firebase_config_missing`, `firebase_config_malformed`, `firebase_config_package` or `firebase_values_malformed`.

`oneapp package --format apk|aab` and `oneapp run|install --android` notice the reference (the project's `OnePlatformFirebaseLibrary` items), so it implies `OneAppPush` on Android. They run the adapter's `OnePlatformFirebase` build target: it fetches the pinned Firebase libraries from Google's Maven repository and Maven Central (each checked against its SHA-256; they are not redistributed, since several carry Google's Android SDK licence), dexes them, merges their manifest entries into the app's, and links their resources. The package then holds those dex files beside the platform's, and the manifest has no `OnePlatformPushReceiver` of ours: Firebase's own receiver takes the messages and hands them over. The build needs the Android SDK's build-tools and a JDK (17 or newer) for the resource classes, and network access the first time; the downloads are kept with the NuGet packages.

- A notification message that arrives while the app runs is `PushReceived`. While the app is away or stopped, Firebase shows the notification itself and does not hand it to the app; tapping it raises `PushOpened`, also when the tap starts the process. The tap carries only the message's `Data`: the title and body Firebase showed are not in the intent that opens the app, so `PushOpened` has them null. Put what the app needs on a tap in `data`.
- A data-only message is delivered to `PushReceived` (`IsSilent`) while the app runs, and at the next start when the process was gone.
- Google Play services must be on the device, and a recent version: an older one logs a warning and still works.

`samples/Push` is built this way: `PushAppId` (the Firebase package name) and `--firebase APP_ID API_KEY PROJECT_ID SENDER_ID` on the launch intent (or the `PUSH_FIREBASE_*` environment variables) carry the values, and `tools/android-device/push-check.sh` with `tools/PushSend` runs the token, in front, away, tap and cold-start cases on an emulator.

### Browser

Not available in the browser build yet. Web Push needs a service worker, a VAPID key pair and a subscription endpoint on the app's server, which is a separate feature; until then `AppShell` has no push in `browser-wasm` and a browser app uses the page's own `Notification` and `PushManager` APIs.

## Sending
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
