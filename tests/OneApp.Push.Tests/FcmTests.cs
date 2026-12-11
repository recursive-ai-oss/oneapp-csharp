using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OneApp.Push.Tests;

public class FcmTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static (FcmServiceAccount Account, RSA Public) NewAccount()
    {
        var rsa = RSA.Create(2048);
        string json = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["type"] = "service_account",
            ["project_id"] = "demo-project",
            ["private_key_id"] = "kid1",
            ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(),
            ["client_email"] = "sender@demo-project.iam.gserviceaccount.com",
            ["token_uri"] = "https://oauth2.example.test/token",
        }, PushTestJson.Default.DictionaryStringString);
        return (FcmServiceAccount.FromJson(json), rsa);
    }

    private static byte[] Decode(string part) => Convert.FromBase64String(part.Replace('-', '+').Replace('_', '/').PadRight((part.Length + 3) / 4 * 4, '='));

    private static HttpResponseMessage Route(Seen s, Func<Seen, HttpResponseMessage> send) =>
        s.Uri.Host == "oauth2.example.test"
            ? FakeHandler.Json(HttpStatusCode.OK, """{"access_token":"tok-1","expires_in":3599,"token_type":"Bearer"}""")
            : send(s);

    private static HttpResponseMessage Sent(Seen _) => FakeHandler.Json(HttpStatusCode.OK, """{"name":"projects/demo-project/messages/0:1700000000%abc"}""");

    [Fact]
    public async Task TokenExchangeSignsAnRS256AssertionAndSendHasTheV1Shape()
    {
        var (account, pub) = NewAccount();
        var handler = new FakeHandler(s => Route(s, Sent));
        using var client = new FcmClient(account, httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        PushResult result = await client.Send("reg-token", new PushMessage
        {
            Title = "Hi", Body = "There", Sound = "default", CollapseKey = "c", TimeToLive = TimeSpan.FromHours(1), Priority = PushPriority.High,
            Data = new Dictionary<string, string> { ["room"] = "42" },
            Fcm = new FcmOptions { ChannelId = "calls", Tag = "t", Color = "#112233" },
        });

        Assert.True(result.Succeeded);
        Assert.Equal("projects/demo-project/messages/0:1700000000%abc", result.MessageId);
        Assert.Equal(2, handler.Requests.Count);

        Seen exchange = handler.Requests[0];
        Assert.Equal("application/x-www-form-urlencoded", exchange.ContentType);
        string[] fields = exchange.Body.Split('&');
        Assert.Equal("grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Ajwt-bearer", fields[0]);
        string assertion = Uri.UnescapeDataString(fields[1]["assertion=".Length..]);
        string[] parts = assertion.Split('.');
        using (JsonDocument header = JsonDocument.Parse(Decode(parts[0])))
        {
            Assert.Equal("RS256", header.RootElement.GetProperty("alg").GetString());
            Assert.Equal("kid1", header.RootElement.GetProperty("kid").GetString());
        }

        using (JsonDocument claims = JsonDocument.Parse(Decode(parts[1])))
        {
            JsonElement c = claims.RootElement;
            Assert.Equal("sender@demo-project.iam.gserviceaccount.com", c.GetProperty("iss").GetString());
            Assert.Equal("https://www.googleapis.com/auth/firebase.messaging", c.GetProperty("scope").GetString());
            Assert.Equal("https://oauth2.example.test/token", c.GetProperty("aud").GetString());
            Assert.Equal(Start.ToUnixTimeSeconds(), c.GetProperty("iat").GetInt64());
            Assert.Equal(Start.ToUnixTimeSeconds() + 3600, c.GetProperty("exp").GetInt64());
        }

        Assert.True(pub.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), Decode(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        Seen send = handler.Requests[1];
        Assert.Equal("https://fcm.googleapis.com/v1/projects/demo-project/messages:send", send.Uri.AbsoluteUri);
        Assert.Equal("Bearer tok-1", send.Headers.Authorization!.ToString());
        Assert.Equal(
            """{"message":{"token":"reg-token","notification":{"title":"Hi","body":"There"},"data":{"room":"42"},"android":{"collapse_key":"c","priority":"HIGH","ttl":"3600s","notification":{"channel_id":"calls","color":"#112233","tag":"t","sound":"default"}}}}""",
            send.Body);
    }

    [Fact]
    public async Task AccessTokenIsCachedUntilAMinuteBeforeItExpires()
    {
        var (account, _) = NewAccount();
        var clock = new ManualClock(Start);
        var handler = new FakeHandler(s => Route(s, Sent));
        using var client = new FcmClient(account, httpClient: new HttpClient(handler), timeProvider: clock);
        var message = new PushMessage { Data = new Dictionary<string, string> { ["a"] = "b" } };

        await client.Send("t", message);
        clock.Advance(TimeSpan.FromMinutes(57));
        await client.Send("t", message);
        Assert.Equal(3, handler.Requests.Count); // one exchange, two sends
        clock.Advance(TimeSpan.FromMinutes(2));
        await client.Send("t", message);
        Assert.Equal(5, handler.Requests.Count); // a second exchange and send

        Assert.Equal("""{"message":{"token":"t","data":{"a":"b"}}}""", handler.Requests[1].Body);
    }

    [Fact]
    public async Task A401RenewsTheAccessTokenOnce()
    {
        var (account, _) = NewAccount();
        int sends = 0;
        var handler = new FakeHandler(s => Route(s, _ => ++sends == 1
            ? FakeHandler.Json(HttpStatusCode.Unauthorized, """{"error":{"code":401,"status":"UNAUTHENTICATED","message":"expired"}}""")
            : Sent(_)));
        using var client = new FcmClient(account, httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        Assert.True((await client.Send("t", new PushMessage { Title = "x" })).Succeeded);
        Assert.Equal(4, handler.Requests.Count);
    }

    [Theory]
    [InlineData(404, "NOT_FOUND", "UNREGISTERED", PushError.Unregistered, PushAdvice.RemoveToken)]
    [InlineData(400, "INVALID_ARGUMENT", "INVALID_ARGUMENT", PushError.InvalidArgument, PushAdvice.FixRequest)]
    [InlineData(429, "RESOURCE_EXHAUSTED", "QUOTA_EXCEEDED", PushError.QuotaExceeded, PushAdvice.RetryLater)]
    [InlineData(403, "PERMISSION_DENIED", "SENDER_ID_MISMATCH", PushError.SenderIdMismatch, PushAdvice.FixCredentials)]
    [InlineData(503, "UNAVAILABLE", "UNAVAILABLE", PushError.ServiceUnavailable, PushAdvice.RetryLater)]
    [InlineData(500, "INTERNAL", "INTERNAL", PushError.InternalServerError, PushAdvice.RetryLater)]
    [InlineData(401, "UNAUTHENTICATED", "THIRD_PARTY_AUTH_ERROR", PushError.ThirdPartyAuthError, PushAdvice.RetryLater)]
    [InlineData(403, "PERMISSION_DENIED", null, PushError.PermissionDenied, PushAdvice.FixCredentials)]
    [InlineData(404, "NOT_FOUND", null, PushError.NotFound, PushAdvice.FixRequest)]
    public async Task ErrorsUseTheSpecificCodeBeforeTheStatus(int http, string status, string? code, PushError error, PushAdvice advice)
    {
        var (account, _) = NewAccount();
        string details = code is null ? "" : $$""","details":[{"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"{{code}}"}]""";
        var handler = new FakeHandler(s => Route(s, _ => FakeHandler.Json((HttpStatusCode)http,
            $$$"""{"error":{"code":{{{http}}},"message":"nope","status":"{{{status}}}"{{{details}}}}}""")));
        using var client = new FcmClient(account, httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        // A 401 would be retried once; the answer repeats, so the result is the same either way.
        PushResult result = await client.Send("t", new PushMessage { Title = "x" });

        Assert.False(result.Succeeded);
        Assert.Equal(http, result.StatusCode);
        Assert.Equal(error, result.Error);
        Assert.Equal(code ?? status, result.Reason);
        Assert.Equal(advice, result.Advice);
        Assert.Equal("nope", result.Detail);
    }

    [Fact]
    public async Task RetryAfterHeaderIsReported()
    {
        var (account, _) = NewAccount();
        var handler = new FakeHandler(s => Route(s, _ =>
        {
            HttpResponseMessage r = FakeHandler.Json(HttpStatusCode.TooManyRequests, """{"error":{"status":"RESOURCE_EXHAUSTED"}}""");
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return r;
        }));
        using var client = new FcmClient(account, httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        PushResult result = await client.Send("t", new PushMessage { Title = "x" });

        Assert.Equal(TimeSpan.FromSeconds(30), result.RetryAfter);
    }

    [Fact]
    public async Task ARefusedTokenExchangeIsAnUnauthenticatedResultThatHidesTheAssertion()
    {
        var (account, _) = NewAccount();
        var handler = new FakeHandler(_ => FakeHandler.Json(HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"Invalid JWT Signature."}"""));
        using var client = new FcmClient(account, httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start));

        PushResult result = await client.Send("t", new PushMessage { Title = "x" });

        Assert.Equal(PushError.Unauthenticated, result.Error);
        Assert.Equal("invalid_grant", result.Reason);
        Assert.Contains("Invalid JWT Signature.", result.Detail);
        Assert.Single(handler.Requests);
        Assert.DoesNotContain("eyJ", result.ToString());
    }

    [Fact]
    public async Task ValidateOnlyAndReservedKeys()
    {
        var (account, _) = NewAccount();
        var handler = new FakeHandler(s => Route(s, Sent));
        using var client = new FcmClient(account, httpClient: new HttpClient(handler), timeProvider: new ManualClock(Start)) { ValidateOnly = true };

        await client.Send("t", new PushMessage { Title = "x" });
        Assert.EndsWith(""","validate_only":true}""", handler.Requests[1].Body);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Send("t", new PushMessage { Data = new Dictionary<string, string> { ["google.x"] = "1" } }));
        Assert.Equal(PushError.BadDeviceToken, (await client.Send("", new PushMessage { Title = "x" })).Error);
    }

    [Fact]
    public void KeyFileIsCheckedAndTheKeyIsNotEchoed()
    {
        Assert.Throws<ArgumentException>(() => FcmServiceAccount.FromJson("{}"));
        Assert.Throws<ArgumentException>(() => FcmServiceAccount.FromJson("not json"));
        ArgumentException e = Assert.Throws<ArgumentException>(() => FcmServiceAccount.FromJson(
            """{"type":"service_account","project_id":"p","client_email":"e","private_key":"-----BEGIN PRIVATE KEY-----\nAAAA\n-----END PRIVATE KEY-----"}"""));
        Assert.DoesNotContain("AAAA", e.Message);
        Assert.Throws<ArgumentException>(() => FcmServiceAccount.FromJson(
            """{"type":"service_account","project_id":"p","client_email":"e","private_key":"x","token_uri":"http://insecure.test/token"}"""));
    }
}
