using System.Text.Json.Serialization;
using OneApp.Browser;

namespace TodoSample;

// The part of the Todo component that talks to the page it runs in: only the browser build has it.
public partial class TodoApp
{
    /// <summary>Asks the page's host for <paramref name="url"/> (a swarm description is JSON with a <c>uri</c>) and shows what came back.</summary>
    public async Task PingAsync(string url)
    {
        try
        {
            Reply reply = await BrowserHost.GetJsonAsync(url, ReplyJson.Default.Reply);
            Note = $"host answered: {reply.Uri}";
        }
        catch (HostFetchException e)
        {
            Note = $"host failed: {e.Message}";
        }
    }
}

/// <summary>The part of a swarm description the sample reads.</summary>
public sealed record Reply(string Uri);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Reply))]
internal sealed partial class ReplyJson : JsonSerializerContext
{
}
