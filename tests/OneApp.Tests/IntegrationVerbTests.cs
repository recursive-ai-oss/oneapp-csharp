#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The harness verbs that stand in for the system around the app: links, lifecycle, taskbar, permissions and login start.</summary>
[Collection("Harness listeners")]
public sealed class IntegrationVerbTests
{
    [Fact]
    public void TheVerbsDriveWhatTheSystemWouldDo()
    {
        using var host = AppHost.Create(new AppOptions("<p>hi</p>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 300,
            Height = 200,
            UrlSchemes = ["oneappdemo"],
            Harness = "unix:auto",
        });
        var links = new List<string>();
        var documents = new List<string>();
        host.DocumentOpened += d =>
        {
            documents.Add(d.Name);
            d.Dispose();
        };
        var states = new List<AppLifecycleState>();
        host.UrlOpened += links.Add;
        host.LifecycleChanged += states.Add;
        HarnessTests.Drive(host, null, async s =>
        {
            var open = (await s.Call("url_open", """{"url":"oneappdemo:go?x=1"}""")).Json;
            Assert.True(open.GetProperty("posted").GetBoolean());
            Assert.Equal("oneappdemo", open.GetProperty("schemes")[0].GetString());
            Assert.False((await s.Call("url_open", """{"url":"nope"}""")).Json.GetProperty("posted").GetBoolean());

            var file = Path.Combine(Path.GetTempPath(), "oneapp-verb-" + Guid.NewGuid().ToString("N") + ".note");
            File.WriteAllText(file, "x");
            try
            {
                Assert.True((await s.Call("document_open", "{\"path\":\"" + file.Replace("\\", "\\\\", StringComparison.Ordinal) + "\"}")).Json.GetProperty("posted").GetBoolean());
                Assert.False((await s.Call("document_open", """{"path":"/nonexistent/none.note"}""")).Json.GetProperty("posted").GetBoolean());
            }
            finally
            {
                File.Delete(file);
            }

            Assert.False((await s.Call("lifecycle", """{"state":"paused"}""")).Json.GetProperty("foreground").GetBoolean());
            Assert.True((await s.Call("lifecycle", """{"state":"resumed"}""")).Json.GetProperty("foreground").GetBoolean());

            var bar = (await s.Call("taskbar_status", """{"state":"error","fraction":0.25,"badge":4}""")).Json;
            Assert.Equal("error", bar.GetProperty("state").GetString());
            Assert.Equal(0.25, bar.GetProperty("fraction").GetDouble());
            Assert.Equal(4, bar.GetProperty("badge").GetInt32());

            var unasked = (await s.Call("permission", """{"permission":"camera","status":"not_determined"}""")).Json;
            Assert.Equal("not_determined", unasked.GetProperty("status").GetString());
            var denied = (await s.Call("permission", """{"permission":"camera","status":"denied"}""")).Json;
            Assert.Equal("denied", denied.GetProperty("status").GetString());
            Assert.Equal("enabled", (await s.Call("autostart", """{"action":"enable"}""")).Json.GetProperty("state").GetString());
            Assert.Equal("disabled", (await s.Call("autostart", """{"action":"disable"}""")).Json.GetProperty("state").GetString());
            return 0;
        });
        Assert.Equal(["oneappdemo:go?x=1"], links);
        Assert.Single(documents);
        Assert.EndsWith(".note", documents[0], StringComparison.Ordinal);
        Assert.Equal([AppLifecycleState.Paused, AppLifecycleState.Resumed], states);
    }
}
#endif
