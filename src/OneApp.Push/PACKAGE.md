# RecursiveAI.OneApp.Push

Sends push notifications from a server to phones, with no OneApp host needed: Apple's provider API (APNs, HTTP/2, token-based authentication from a `.p8` key) and Firebase Cloud Messaging's HTTP v1 API (OAuth2 access tokens from a service-account key file), behind one interface with typed results.

```csharp
using OneApp.Push;

using var key = ApnsKey.FromFile("AuthKey_ABC123DEFG.p8", keyId: "ABC123DEFG", teamId: "TEAM123456");
using var apns = new ApnsClient(key, topic: "com.example.app");

PushResult result = await apns.SendAsync(deviceToken, new PushMessage { Title = "Hello", Body = "From the server" });
if (result.Advice == PushAdvice.RemoveToken) { /* the device is gone: forget its token */ }
```

`FcmClient` takes the same `PushMessage` and a `FcmServiceAccount`. Every error either service documents is a `PushError` with retry advice. Safe C# on the .NET base library only, NativeAOT- and trim-clean; it runs on any server and needs no OneApp host.

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
