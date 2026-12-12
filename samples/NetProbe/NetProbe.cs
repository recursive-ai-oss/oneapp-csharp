using System.Net.WebSockets;
using System.Text;

namespace NetProbeSample;

/// <summary>
/// The same network calls an app makes, run against one test server (<c>tools/web/net-server.mjs</c>), so the native build and the browser build report what
/// each can do. Each step prints one line: <c>ok</c> or <c>fail</c>, the step's name and what came back.
/// </summary>
public static class NetProbe
{
    /// <summary>Runs every step against the server at <paramref name="server"/> and reports through <paramref name="say"/>.</summary>
    /// <param name="server">The server's origin, such as <c>http://127.0.0.1:4300</c>.</param>
    /// <param name="say">Receives one line per step.</param>
    public static async Task RunAsync(string server, Action<string> say)
    {
        using var http = new HttpClient { BaseAddress = new Uri(server), Timeout = TimeSpan.FromSeconds(10) };

        await Step(say, "get", async () =>
        {
            using var response = await http.GetAsync("/json");
            return $"{(int)response.StatusCode} {response.Content.Headers.ContentType?.MediaType} {await response.Content.ReadAsStringAsync()}";
        });

        await Step(say, "post-with-headers", async () =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/echo") { Content = new StringContent("{\"n\":1}", Encoding.UTF8, "application/json") };
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer abc");
            request.Headers.TryAddWithoutValidation("X-App", "demo");
            using var response = await http.SendAsync(request);
            var seen = response.Headers.TryGetValues("X-Reply", out var values) ? string.Join(",", values) : "(header hidden)";
            return $"{(int)response.StatusCode} reply-header={seen} body={await response.Content.ReadAsStringAsync()}";
        });

        await Step(say, "error-status", async () =>
        {
            using var response = await http.GetAsync("/status/503");
            return $"{(int)response.StatusCode} success={response.IsSuccessStatusCode}";
        });

        await Step(say, "cancel", async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            try
            {
                using var response = await http.GetAsync("/slow", cts.Token);
                return "finished " + (int)response.StatusCode;
            }
            catch (OperationCanceledException)
            {
                return "cancelled";
            }
        });

        await Step(say, "sse", async () =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/sse");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            await using var body = await response.Content.ReadAsStreamAsync();
            using var reader = new StreamReader(body);
            var events = new List<string>();
            var first = DateTime.UtcNow;
            DateTime? firstSeen = null;
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line.StartsWith("data: ", StringComparison.Ordinal))
                {
                    firstSeen ??= DateTime.UtcNow;
                    events.Add(line[6..]);
                    if (events.Count == 3)
                    {
                        break;
                    }
                }
            }

            var spread = firstSeen is { } f ? (DateTime.UtcNow - f).TotalMilliseconds : 0;
            return $"{string.Join("|", events)} streamed={spread > 150}";
        });

        await Step(say, "cross-origin-no-cors", async () =>
        {
            // The server answers this path without an Access-Control-Allow-Origin header: a browser blocks the response, a desktop app does not.
            using var response = await http.GetAsync("/no-cors");
            return $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}";
        });

        await Step(say, "websocket", async () =>
        {
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(new Uri(server.Replace("http", "ws", StringComparison.Ordinal) + "/ws"), CancellationToken.None);
            await socket.SendAsync(Encoding.UTF8.GetBytes("hello"), WebSocketMessageType.Text, true, CancellationToken.None);
            var buffer = new byte[256];
            var text = await socket.ReceiveAsync(buffer, CancellationToken.None);
            var textReply = Encoding.UTF8.GetString(buffer, 0, text.Count);
            await socket.SendAsync(new byte[] { 1, 2, 3 }, WebSocketMessageType.Binary, true, CancellationToken.None);
            var binary = await socket.ReceiveAsync(buffer, CancellationToken.None);
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
            return $"text={textReply} ({text.MessageType}) binary={binary.Count} bytes ({binary.MessageType}) state={socket.State}";
        });
    }

    private static async Task Step(Action<string> say, string name, Func<Task<string>> run)
    {
        try
        {
            say($"ok {name}: {await run()}");
        }
        catch (Exception e)
        {
            say($"fail {name}: {e.GetType().Name}: {e.Message.Split('\n')[0]}");
        }
    }
}
