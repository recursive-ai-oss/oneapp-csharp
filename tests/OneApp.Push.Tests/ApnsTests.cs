using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OneApp.Push.Tests;

public class ApnsTests
{
    private const string Device = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static (ApnsKey Key, ECDsa Public) NewKey()
    {
        var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (ApnsKey.FromPem(ec.ExportPkcs8PrivateKeyPem(), "ABC123DEFG", "TEAM123456"), ec);
    }

    private static HttpResponseMessage Ok(Seen _) => new(HttpStatusCode.OK) { Headers = { { "apns-id", "11111111-2222-3333-4444-555555555555" } } };

    private static byte[] Decode(string part) => Convert.FromBase64String(part.Replace('-', '+').Replace('_', '/').PadRight((part.Length + 3) / 4 * 4, '='));

    [Fact]
    public async Task AlertRequestHasTheDocumentedShapeAndAVerifiableToken()
    {
        var (key, pub) = NewKey();
        var clock = new ManualClock(Start);
        var handler = new FakeHandler(Ok);
        using var client = new ApnsClient(key, "com.example.app", ApnsEnvironment.Sandbox, new HttpClient(handler), clock);

        PushResult result = await client.Send(Device, new PushMessage
        {
            Title = "Hi", Body = "There \u00e9", Badge = 3, Sound = "default", CollapseKey = "c1",
            TimeToLive = TimeSpan.FromMinutes(10), Data = new Dictionary<string, string> { ["room"] = "42" },
            Apns = new ApnsOptions { ThreadId = "t", MutableContent = true, InterruptionLevel = ApnsInterruptionLevel.TimeSensitive },
        });

        Assert.True(result.Succeeded);
        Assert.Equal("11111111-2222-3333-4444-555555555555", result.MessageId);
        Seen seen = Assert.Single(handler.Requests);
        Assert.Equal("https://api.sandbox.push.apple.com/3/device/" + Device, seen.Uri.AbsoluteUri);
        Assert.Equal(HttpMethod.Post, seen.Method);
        Assert.Equal(new Version(2, 0), seen.Version);
        Assert.Equal("alert", seen.Headers.GetValues("apns-push-type").Single());
        Assert.Equal("com.example.app", seen.Headers.GetValues("apns-topic").Single());
        Assert.Equal("10", seen.Headers.GetValues("apns-priority").Single());
        Assert.Equal("c1", seen.Headers.GetValues("apns-collapse-id").Single());
        Assert.Equal((Start.ToUnixTimeSeconds() + 600).ToString(), seen.Headers.GetValues("apns-expiration").Single());

        using JsonDocument doc = JsonDocument.Parse(seen.Body);
        JsonElement aps = doc.RootElement.GetProperty("aps");
        Assert.Equal("Hi", aps.GetProperty("alert").GetProperty("title").GetString());
        Assert.Equal("There \u00e9", aps.GetProperty("alert").GetProperty("body").GetString());
        Assert.Equal(3, aps.GetProperty("badge").GetInt32());
        Assert.Equal("default", aps.GetProperty("sound").GetString());
        Assert.Equal(1, aps.GetProperty("mutable-content").GetInt32());
        Assert.Equal("t", aps.GetProperty("thread-id").GetString());
        Assert.Equal("time-sensitive", aps.GetProperty("interruption-level").GetString());
        Assert.False(aps.TryGetProperty("content-available", out _));
        Assert.Equal("42", doc.RootElement.GetProperty("room").GetString());

        string auth = seen.Headers.GetValues("authorization").Single();
        Assert.StartsWith("bearer ", auth);
        string[] parts = auth["bearer ".Length..].Split('.');
        Assert.Equal(3, parts.Length);
        using (JsonDocument header = JsonDocument.Parse(Decode(parts[0])))
        {
            Assert.Equal("ES256", header.RootElement.GetProperty("alg").GetString());
            Assert.Equal("ABC123DEFG", header.RootElement.GetProperty("kid").GetString());
        }

        using (JsonDocument claims = JsonDocument.Parse(Decode(parts[1])))
        {
            Assert.Equal("TEAM123456", claims.RootElement.GetProperty("iss").GetString());
            Assert.Equal(Start.ToUnixTimeSeconds(), claims.RootElement.GetProperty("iat").GetInt64());
        }

        byte[] signature = Decode(parts[2]);
        Assert.Equal(64, signature.Length);
        Assert.True(pub.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), signature, HashAlgorithmName.SHA256));
    }

    [Fact]
    public async Task SilentMessageIsABackgroundPushAtNormalPriority()
    {
        var (key, _) = NewKey();
        var handler = new FakeHandler(Ok);
        using var client = new ApnsClient(key, "com.example.app", httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        await client.Send(Device, new PushMessage { Data = new Dictionary<string, string> { ["k"] = "v" } });

        Seen seen = Assert.Single(handler.Requests);
        Assert.StartsWith("https://api.push.apple.com/3/device/", seen.Uri.AbsoluteUri);
        Assert.Equal("background", seen.Headers.GetValues("apns-push-type").Single());
        Assert.Equal("5", seen.Headers.GetValues("apns-priority").Single());
        Assert.Equal("""{"aps":{"content-available":1},"k":"v"}""", seen.Body);
    }

    [Fact]
    public async Task ProviderTokenIsReusedThenRenewedAfterFiftyMinutes()
    {
        var (key, _) = NewKey();
        var clock = new ManualClock(Start);
        var handler = new FakeHandler(Ok);
        using var client = new ApnsClient(key, "t", httpClient: new HttpClient(handler), timeProvider: clock);
        var message = new PushMessage { Title = "x" };

        await client.Send(Device, message);
        clock.Advance(TimeSpan.FromMinutes(49));
        await client.Send(Device, message);
        clock.Advance(TimeSpan.FromMinutes(2));
        await client.Send(Device, message);

        string[] tokens = [.. handler.Requests.Select(r => r.Headers.GetValues("authorization").Single())];
        Assert.Equal(tokens[0], tokens[1]);
        Assert.NotEqual(tokens[0], tokens[2]);
    }

    [Fact]
    public async Task ExpiredProviderTokenIsRenewedOnceWhenOldEnough()
    {
        var (key, _) = NewKey();
        var clock = new ManualClock(Start);
        int calls = 0;
        var handler = new FakeHandler(_ => ++calls == 1
            ? FakeHandler.Json(HttpStatusCode.Forbidden, """{"reason":"ExpiredProviderToken"}""")
            : Ok(_));
        using var client = new ApnsClient(key, "t", httpClient: new HttpClient(handler), timeProvider: clock);
        await client.Send(Device, new PushMessage { Title = "x" }); // calls == 1 is the answer to this one when too young
        Assert.Single(handler.Requests);

        // Twenty-five minutes on, the same answer renews the token and sends again.
        calls = 0;
        clock.Advance(TimeSpan.FromMinutes(25));
        PushResult retried = await client.Send(Device, new PushMessage { Title = "x" });
        Assert.True(retried.Succeeded);
        Assert.Equal(3, handler.Requests.Count);
        Assert.NotEqual(handler.Requests[0].Headers.GetValues("authorization").Single(), handler.Requests[2].Headers.GetValues("authorization").Single());
    }

    [Theory]
    [InlineData(400, "BadDeviceToken", PushError.BadDeviceToken, PushAdvice.RemoveToken)]
    [InlineData(410, "Unregistered", PushError.Unregistered, PushAdvice.RemoveToken)]
    [InlineData(400, "DeviceTokenNotForTopic", PushError.DeviceTokenNotForTopic, PushAdvice.FixRequest)]
    [InlineData(403, "InvalidProviderToken", PushError.InvalidProviderToken, PushAdvice.FixCredentials)]
    [InlineData(403, "TopicDisallowed", PushError.TopicDisallowed, PushAdvice.FixCredentials)]
    [InlineData(403, "UnrelatedKeyIdInToken", PushError.InvalidProviderToken, PushAdvice.FixCredentials)]
    [InlineData(403, "BadEnvironmentKeyIdInToken", PushError.Forbidden, PushAdvice.FixCredentials)]
    [InlineData(429, "TooManyRequests", PushError.TooManyRequests, PushAdvice.RetryLater)]
    [InlineData(429, "TooManyProviderTokenUpdates", PushError.TooManyProviderTokenUpdates, PushAdvice.RetryLater)]
    [InlineData(413, "PayloadTooLarge", PushError.PayloadTooLarge, PushAdvice.FixRequest)]
    [InlineData(500, "InternalServerError", PushError.InternalServerError, PushAdvice.RetryLater)]
    [InlineData(503, "ServiceUnavailable", PushError.ServiceUnavailable, PushAdvice.RetryLater)]
    [InlineData(503, "Shutdown", PushError.ServiceUnavailable, PushAdvice.RetryLater)]
    [InlineData(400, "BadTopic", PushError.BadTopic, PushAdvice.FixRequest)]
    [InlineData(400, "BadPriority", PushError.BadPriority, PushAdvice.FixRequest)]
    [InlineData(400, "BadCollapseId", PushError.BadCollapseId, PushAdvice.FixRequest)]
    [InlineData(400, "SomethingNew", PushError.Unknown, PushAdvice.FixRequest)]
    public async Task EveryDocumentedReasonMapsToATypedError(int status, string reason, PushError error, PushAdvice advice)
    {
        var (key, _) = NewKey();
        var handler = new FakeHandler(_ => FakeHandler.Json((HttpStatusCode)status, $$"""{"reason":"{{reason}}"}"""));
        using var client = new ApnsClient(key, "t", httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        PushResult result = await client.Send(Device, new PushMessage { Title = "x" });

        Assert.False(result.Succeeded);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal(error, result.Error);
        Assert.Equal(reason, result.Reason);
        Assert.Equal(advice, result.Advice);
    }

    [Fact]
    public async Task UnregisteredCarriesTheTimeTheTokenStoppedWorking()
    {
        var (key, _) = NewKey();
        var handler = new FakeHandler(_ => FakeHandler.Json(HttpStatusCode.Gone, """{"reason":"Unregistered","timestamp":1700000000000}"""));
        using var client = new ApnsClient(key, "t", httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        PushResult result = await client.Send(Device, new PushMessage { Title = "x" });

        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), result.TokenInvalidatedAt);
    }

    [Fact]
    public async Task LocalChecksRefuseWithoutARequest()
    {
        var (key, _) = NewKey();
        var handler = new FakeHandler(Ok);
        using var client = new ApnsClient(key, httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        Assert.Equal(PushError.MissingTopic, (await client.Send(Device, new PushMessage { Title = "x" })).Error);
        Assert.Equal(PushError.BadDeviceToken, (await client.Send("not hex/../", new PushMessage { Title = "x", Apns = new ApnsOptions { Topic = "t" } })).Error);
        PushResult big = await client.Send(Device, new PushMessage { Body = new string('x', 5000), Apns = new ApnsOptions { Topic = "t" } });
        Assert.Equal(PushError.PayloadTooLarge, big.Error);
        Assert.Empty(handler.Requests);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Send(Device, new PushMessage { Title = "x", Priority = PushPriority.High, Apns = new ApnsOptions { Topic = "t", PushType = ApnsPushType.Background } }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Send(Device, new PushMessage { Title = "x", Data = new Dictionary<string, string> { ["aps"] = "no" }, Apns = new ApnsOptions { Topic = "t" } }));
    }

    [Fact]
    public async Task ConnectionFailureIsANetworkResultAndCancellationStillThrows()
    {
        var (key, _) = NewKey();
        var handler = new FakeHandler(_ => throw new HttpRequestException("refused"));
        using var client = new ApnsClient(key, "t", httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        PushResult result = await client.Send(Device, new PushMessage { Title = "x" });
        Assert.Equal(PushError.Network, result.Error);
        Assert.Equal(PushAdvice.RetryLater, result.Advice);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync(Device, new PushMessage { Title = "x" }, cts.Token));
    }

    [Fact]
    public void KeyTextIsCheckedAndNotEchoed()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        string pem = p384.ExportPkcs8PrivateKeyPem();
        ArgumentException e = Assert.Throws<ArgumentException>(() => ApnsKey.FromPem(pem, "k", "t"));
        Assert.DoesNotContain("BEGIN", e.Message);
        Assert.Throws<ArgumentException>(() => ApnsKey.FromPem("garbage", "k", "t"));
    }
}
