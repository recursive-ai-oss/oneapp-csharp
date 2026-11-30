using System.Text.Json.Serialization;
using OneApp.Browser;
using OneUI.Components;

namespace TodoSample;

/// <summary>One thing to do.</summary>
public sealed record TodoItem(int Id, string Title, bool Done = false);

/// <summary>The sample app's root component: a heading, an input, and a keyed list of rows.</summary>
public partial class TodoApp
{
    private int _nextId = 1;

    /// <summary>Called with the title of each item that is added; the host page gets it as an event.</summary>
    public Action<string>? Added { get; init; }

    [State]
    public partial string Heading { get; set; }

    /// <summary>A line under the list; empty hides it. The sample uses it to show the answer of the host interface.</summary>
    [State]
    public partial string Note { get; set; }

    [State]
    public partial string Draft { get; set; }

    [State]
    public partial List<TodoItem> Items { get; set; }

    public TodoApp()
    {
        Heading = "Todo";
        Draft = "";
        Note = "";
        Items = [];
    }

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

    /// <summary>How many items are not done yet. Read from the template; it recomputes after any state change.</summary>
    public int Remaining => Items.Count(t => !t.Done);

    /// <summary>Appends <paramref name="count"/> generated items as one change; the host page uses it to measure a large update.</summary>
    public void Seed(int count) => Items = [.. Items, .. Enumerable.Range(1, count).Select(i => new TodoItem(_nextId++, $"Item {i}"))];

    private void Add()
    {
        string title = Draft.Trim();
        if (title.Length == 0)
        {
            return;
        }

        Items = [.. Items, new TodoItem(_nextId++, title)];
        Added?.Invoke(title);
        Draft = "";
    }

    private void OnKey(KeyboardEvent e)
    {
        if (e.Key == "Enter")
        {
            Add();
        }
    }

    private void Toggle(int id) => Items = [.. Items.Select(t => t.Id == id ? t with { Done = !t.Done } : t)];

    private void Remove(int id) => Items = [.. Items.Where(t => t.Id != id)];
}

/// <summary>The part of a swarm description the sample reads.</summary>
public sealed record Reply(string Uri);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Reply))]
internal sealed partial class ReplyJson : JsonSerializerContext
{
}
