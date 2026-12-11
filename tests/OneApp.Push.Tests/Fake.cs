using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace OneApp.Push.Tests;

/// <summary>One request as the sender made it, with its body read before the request is disposed.</summary>
internal sealed record Seen(HttpMethod Method, Uri Uri, HttpRequestHeaders Headers, string Body, Version Version, string? ContentType);

/// <summary>An HTTP handler that records requests and answers from a script, so no test touches the network.</summary>
internal sealed class FakeHandler(Func<Seen, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<Seen> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        var seen = new Seen(request.Method, request.RequestUri!, request.Headers, body, request.Version, request.Content?.Headers.ContentType?.ToString());
        Requests.Add(seen);
        return answer(seen);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

/// <summary>A clock tests move by hand.</summary>
internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal static class SenderExtensions
{
    /// <summary>Sends with the running test's cancellation token.</summary>
    public static Task<PushResult> Send(this IPushSender sender, string token, PushMessage message) =>
        sender.SendAsync(token, message, TestContext.Current.CancellationToken);
}
