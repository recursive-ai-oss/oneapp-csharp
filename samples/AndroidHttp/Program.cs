using OneApp;

namespace AndroidHttp;

/// <summary>Asks one plain-http address three ways and prints what came back as <c>net:</c> lines (the process's output is logcat on Android).</summary>
public static class Program
{
    /// <summary>Runs the window until it closes. The same method is the entry on Android.</summary>
    public static int Main(string[] args)
    {
        var html = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("Page.html")!).ReadToEnd();
        using var host = AppHost.Create(new AppOptions(html) { Title = "Android HTTP", AppId = "dev.recursiveai.oneapp.androidhttp" });
        _ = Task.Run(RunAsync);
        host.Run();
        return 0;
    }

    private static async Task RunAsync()
    {
        using var client = AppNetwork.CreateClient(TimeSpan.FromSeconds(20));
        var address = new Uri(Probe.Url);
        await Ask(client, "plain", address, host: null).ConfigureAwait(false);
        await Ask(client, "other-host", address, host: "other.example").ConfigureAwait(false);
        await Ask(client, "own-host", address, host: address.Authority).ConfigureAwait(false);
        Console.WriteLine("net: done");
    }

    private static async Task Ask(HttpClient client, string name, Uri address, string? host)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            if (host is not null)
            {
                request.Headers.Host = host;
            }

            using var response = await client.SendAsync(request).ConfigureAwait(false);
            Console.WriteLine($"net: {name} {(int)response.StatusCode} {(await response.Content.ReadAsStringAsync().ConfigureAwait(false)).Trim()}");
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
        {
            Console.WriteLine($"net: {name} failed {e.GetType().Name}: {e.Message}");
        }
    }
}
