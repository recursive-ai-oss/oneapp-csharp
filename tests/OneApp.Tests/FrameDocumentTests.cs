using System.Net;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The documents <c>iframe</c>, <c>object</c> and <c>embed</c> show: from the page's folder, supplied by the app, refused by default elsewhere, and over the network when the app allows it.</summary>
public sealed class FrameDocumentTests : IDisposable
{
    private const string Red = "<html><body style='margin:0'><div style='height:60px;background:#f00'></div></body></html>";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-frame-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "oneapp-frame-out-" + Guid.NewGuid().ToString("N")[..8]);

    public FrameDocumentTests()
    {
        Directory.CreateDirectory(_dir);
        Directory.CreateDirectory(_outside);
        File.WriteAllText(Path.Combine(_dir, "inner.html"), Red);
        File.WriteAllText(Path.Combine(_outside, "outer.html"), Red);
    }

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        Directory.Delete(_outside, recursive: true);
    }

    private string Root => new Uri(_dir + Path.DirectorySeparatorChar).AbsoluteUri;

    private static string Page(string frame) => $"<html><body style='margin:0;background:#fff'>{frame}</body></html>";

    private static AppHost Open(string frame, string baseUrl, Func<DocumentRequest, DocumentAnswer>? documents = null) =>
        AppHost.Create(new AppOptions(Page(frame)) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 120, Height = 80, BaseUrl = baseUrl, Documents = documents });

    private static bool IsRed(AppHost host)
    {
        host.Step(0);
        var f = host.CaptureRasterized();
        var i = ((20 * f.Width) + 20) * 4;
        return f.Rgba[i] > 200 && f.Rgba[i + 1] < 60 && f.Rgba[i + 2] < 60;
    }

    private static string Frame(string src) => $"<iframe src='{src}' width=100 height=60 style='border:0;display:block'></iframe>";

    [Fact]
    public void AFileInThePagesFolderIsShown()
    {
        using var host = Open(Frame("inner.html"), Root);
        Assert.True(IsRed(host));
    }

    [Fact]
    public void ObjectAndEmbedShowDocumentsToo()
    {
        using var a = Open("<object data='inner.html' width=100 height=60 type='text/html' style='display:block'></object>", Root);
        Assert.True(IsRed(a));
        using var b = Open("<embed src='inner.html' width=100 height=60 type='text/html' style='display:block'>", Root);
        Assert.True(IsRed(b));
    }

    [Fact]
    public void ASrcdocAndADataAddressAreShown()
    {
        using var a = Open("<iframe srcdoc=\"<body style='margin:0'><div style='height:60px;background:#f00'></div>\" width=100 height=60 style='border:0;display:block'></iframe>", Root);
        Assert.True(IsRed(a));
        using var b = Open(Frame("data:text/html,%3Cbody%20style%3D%27margin%3A0%27%3E%3Cdiv%20style%3D%27height%3A60px%3Bbackground%3A%23f00%27%3E%3C%2Fdiv%3E"), Root);
        Assert.True(IsRed(b));
    }

    [Fact]
    public void AFileOutsideThePagesFolderIsRefusedUnlessAllowed()
    {
        var url = new Uri(Path.Combine(_outside, "outer.html")).AbsoluteUri;
        using (var host = Open(Frame(url), Root))
        {
            Assert.False(IsRed(host));
        }

        using var allowed = Open(Frame(url), Root, _ => DocumentAnswer.Allow);
        Assert.True(IsRed(allowed));
    }

    [Fact]
    public void TheHookCanDenyAFileInTheFolderAndSupplyAnyAddress()
    {
        using (var denied = Open(Frame("inner.html"), Root, _ => DocumentAnswer.Deny))
        {
            Assert.False(IsRed(denied));
        }

        var asked = new List<string>();
        using var supplied = Open(Frame("app://panel/"), Root, r =>
        {
            asked.Add(r.Address);
            return DocumentAnswer.Supply(Red);
        });
        Assert.True(IsRed(supplied));
        Assert.Contains("app://panel/", asked);
    }

    [Fact]
    public void AHookThatThrowsRefusesTheDocument()
    {
        using var host = Open(Frame("inner.html"), Root, _ => throw new InvalidOperationException("no"));
        Assert.False(IsRed(host));
    }

    [Fact]
    public void ANetworkDocumentIsRefusedByDefaultAndFetchedInTheBackgroundWhenAllowed()
    {
        var answer = Task.CompletedTask;
        var (server, url) = Serve(() => answer);
        try
        {
            using (var refused = Open(Frame(url), Root))
            {
                Pump(refused, TimeSpan.FromSeconds(1));
                Assert.False(IsRed(refused));
            }

            // The server holds its answer back until the first look, so that a fast reply cannot come before it.
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            answer = held.Task;
            using var host = Open(Frame(url), Root, r => r.Address.StartsWith("http", StringComparison.Ordinal) ? DocumentAnswer.Allow : DocumentAnswer.Default);
            Assert.False(IsRed(host)); // layout does not wait for the network
            held.SetResult();
            var until = DateTime.UtcNow.AddSeconds(15);
            while (!IsRed(host) && DateTime.UtcNow < until)
            {
                host.Step(20);
            }

            Assert.True(IsRed(host), "the frame did not show once the document arrived");
        }
        finally
        {
            server.Close();
        }
    }

    private static void Pump(AppHost host, TimeSpan time)
    {
        var until = DateTime.UtcNow + time;
        while (DateTime.UtcNow < until)
        {
            host.Step(20);
        }
    }

    private static (HttpListener Server, string Url) Serve(Func<Task> answerWhen)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var port = Random.Shared.Next(20000, 60000);
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            try
            {
                listener.Start();
            }
            catch (HttpListenerException)
            {
                continue;
            }

            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    try
                    {
                        var ctx = await listener.GetContextAsync();
                        await answerWhen();
                        ctx.Response.ContentType = "text/html";
                        await ctx.Response.OutputStream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(Red));
                        ctx.Response.Close();
                    }
                    catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                    {
                        return;
                    }
                }
            });
            return (listener, $"http://127.0.0.1:{port}/doc.html");
        }

        throw new InvalidOperationException("no free port");
    }
}
