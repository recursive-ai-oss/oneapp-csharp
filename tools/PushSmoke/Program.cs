// Builds an APNs and an FCM request with freshly generated keys against a stand-in HTTP handler, and checks what went on the wire.
// Published with NativeAOT and warnings as errors, it shows the sender needs no reflection or runtime code generation.
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OneApp.Push;

var seen = new List<(Uri Uri, string Body)>();
var http = new HttpClient(new Stub(seen));

using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
using var apnsKey = ApnsKey.FromPem(ec.ExportPkcs8PrivateKeyPem(), "ABC123DEFG", "TEAM123456");
using var apns = new ApnsClient(apnsKey, "com.example.app", ApnsEnvironment.Sandbox, http);
PushResult a = await apns.SendAsync("00ff00ff00ff00ff", new PushMessage { Title = "Hi", Body = "There", Badge = 1 });

using var rsa = RSA.Create(2048);
string keyFile = JsonSerializer.Serialize(new Dictionary<string, string>
{
    ["type"] = "service_account",
    ["project_id"] = "demo",
    ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(),
    ["client_email"] = "sender@demo.iam.gserviceaccount.com",
}, SmokeJson.Default.DictionaryStringString);
using var account = FcmServiceAccount.FromJson(keyFile);
using var fcm = new FcmClient(account, httpClient: http);
PushResult f = await fcm.SendAsync("registration-token", new PushMessage { Title = "Hi", Data = new Dictionary<string, string> { ["k"] = "v" } });

bool ok = a.Succeeded && f.Succeeded && seen.Count == 3
    && seen[0].Uri.Host == "api.sandbox.push.apple.com" && seen[0].Body.Contains("\"badge\":1", StringComparison.Ordinal)
    && seen[2].Uri.AbsolutePath == "/v1/projects/demo/messages:send" && seen[2].Body.Contains("\"token\":\"registration-token\"", StringComparison.Ordinal);
Console.WriteLine(ok ? "push smoke ok: " + string.Join(", ", seen.Select(s => s.Uri.Host + s.Uri.AbsolutePath)) : "push smoke FAILED");
return ok ? 0 : 1;

internal sealed class Stub(List<(Uri Uri, string Body)> seen) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        seen.Add((request.RequestUri!, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
        string body = request.RequestUri!.Host == "oauth2.googleapis.com" ? """{"access_token":"t","expires_in":3600}"""
            : request.RequestUri.Host == "fcm.googleapis.com" ? """{"name":"projects/demo/messages/1"}""" : "";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class SmokeJson : System.Text.Json.Serialization.JsonSerializerContext;
