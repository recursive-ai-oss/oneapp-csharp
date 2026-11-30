using System.Text.Json.Serialization;

namespace OneApp.Browser.Tests;

public sealed record Item(string Name, int Count);

[JsonSerializable(typeof(Item))]
public sealed partial class ItemJson : JsonSerializerContext
{
}

public class HostFetchTests
{
    private sealed class Fake(HostResponse response) : IHostFetch
    {
        public HostRequest? Last;

        public Task<HostResponse> SendAsync(HostRequest request, CancellationToken cancellationToken = default)
        {
            Last = request;
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task GetJsonReadsTheBodyWithGeneratedMetadata()
    {
        var fake = new Fake(new HostResponse(200, "OK", "{\"Name\":\"a\",\"Count\":3}"));
        BrowserHost.Fetch = fake;
        Item item = await BrowserHost.GetJsonAsync("/x", ItemJson.Default.Item, TestContext.Current.CancellationToken);
        Assert.Equal(new Item("a", 3), item);
        Assert.Equal("GET", fake.Last!.Method);
    }

    [Fact]
    public async Task PostJsonSendsJsonAndReadsTheAnswer()
    {
        var fake = new Fake(new HostResponse(200, "OK", "{\"Name\":\"b\",\"Count\":1}"));
        BrowserHost.Fetch = fake;
        Item item = await BrowserHost.PostJsonAsync("/x", new Item("q", 2), ItemJson.Default.Item, ItemJson.Default.Item, TestContext.Current.CancellationToken);
        Assert.Equal("b", item.Name);
        Assert.Equal("POST", fake.Last!.Method);
        Assert.Equal("{\"Name\":\"q\",\"Count\":2}", fake.Last.Body);
        Assert.Equal("application/json", fake.Last.Headers["Content-Type"]);
    }

    [Fact]
    public async Task ANon2xxStatusAndBadJsonAreHostFetchExceptions()
    {
        BrowserHost.Fetch = new Fake(new HostResponse(403, "Forbidden", "no"));
        HostFetchException denied = await Assert.ThrowsAsync<HostFetchException>(() => BrowserHost.GetJsonAsync("/x", ItemJson.Default.Item, TestContext.Current.CancellationToken));
        Assert.Equal(403, denied.Response!.Status);

        BrowserHost.Fetch = new Fake(new HostResponse(200, "OK", "<html>"));
        await Assert.ThrowsAsync<HostFetchException>(() => BrowserHost.GetJsonAsync("/x", ItemJson.Default.Item, TestContext.Current.CancellationToken));

        BrowserHost.Fetch = new Fake(new HostResponse(200, "OK", "null"));
        await Assert.ThrowsAsync<HostFetchException>(() => BrowserHost.GetJsonAsync("/x", ItemJson.Default.Item, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void QuotingEscapesWhatJsonNeeds()
    {
        const string text = "a\"b\\c\n</script>";
        Assert.Equal(text, System.Text.Json.JsonDocument.Parse(JsonText.Quote(text)).RootElement.GetString());
    }
}
