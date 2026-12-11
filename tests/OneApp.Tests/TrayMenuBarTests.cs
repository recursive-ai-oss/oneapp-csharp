#if ONEAPP_HARNESS
using OnePlatform;
using OnePlatform.Shell;

namespace OneApp.Tests;

/// <summary>The <c>menu_bar</c> verb lists the tray item the app shows, and chooses its menu entries by path.</summary>
[Collection("Harness listeners")]
public sealed class TrayMenuBarTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "m" + Guid.NewGuid().ToString("N")[..8]);

    public TrayMenuBarTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void TheTrayItemIsListedWithItsMenuAndItsEntriesCanBeChosen()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the tray item of Windows; macOS lists its status item through the system menu");
        using var host = AppHost.Create(new AppOptions("<p>x</p>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + Path.Combine(_dir, "app.sock"),
        });
        var chosen = new List<string>();
        var shown = host.Shell.ShowTrayAsync("Tray test", "none",
        [
            new TrayMenuItem { Label = "&Open", Click = () => chosen.Add("open") },
            TrayMenuItem.Separator(),
            new TrayMenuItem { Label = "Mute", Checked = true, Click = () => chosen.Add("mute") },
            new TrayMenuItem { Label = "More", Children = [new TrayMenuItem { Label = "Deep", Click = () => chosen.Add("deep") }] },
            new TrayMenuItem { Label = "Off", Enabled = false, Click = () => chosen.Add("off") },
        ],
        TestContext.Current.CancellationToken);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!shown.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Step(5);
        }

        if (shown.IsFaulted)
        {
            Assert.Skip("the shell has no tray here: " + shown.Exception!.GetBaseException().Message);
        }

        Assert.True(shown.IsCompletedSuccessfully);
        HarnessTests.Drive(host, null, async s =>
        {
            var bar = (await s.Call("menu_bar")).Json;
            Assert.Equal(0, bar.GetProperty("menus").GetArrayLength());
            var tray = bar.GetProperty("tray");
            Assert.True(tray.TryGetProperty("visible", out _));
            Assert.True(tray.TryGetProperty("frame", out _));
            var items = tray.GetProperty("items");
            Assert.Equal(5, items.GetArrayLength());
            Assert.Equal("Open", items[0].GetProperty("title").GetString());
            Assert.True(items[0].GetProperty("enabled").GetBoolean());
            Assert.True(items[1].GetProperty("separator").GetBoolean());
            Assert.True(items[2].GetProperty("checked").GetBoolean());
            Assert.Equal("Deep", items[3].GetProperty("items")[0].GetProperty("title").GetString());
            Assert.False(items[4].GetProperty("enabled").GetBoolean());

            Assert.False((await s.Call("menu_bar", """{"path":"tray > Open"}""")).IsError);
            Assert.False((await s.Call("menu_bar", """{"path":"tray > More > Deep"}""")).IsError);
            Assert.True((await s.Call("menu_bar", """{"path":"tray > Off"}""")).IsError);
            return 0;
        });
        Assert.Equal(["open", "deep"], chosen);

        // Removing the item leaves the key, reporting it hidden.
        host.Shell.Tray!.Dispose();
        HarnessTests.Drive(host, null, async s =>
        {
            var tray = (await s.Call("menu_bar")).Json.GetProperty("tray");
            Assert.False(tray.GetProperty("visible").GetBoolean());
            Assert.Equal(0, tray.GetProperty("items").GetArrayLength());
            return 0;
        });
    }
}
#endif
