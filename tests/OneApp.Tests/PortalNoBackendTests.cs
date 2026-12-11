using System.Diagnostics;
using OneApp;
using OnePlatform;
using OnePlatform.DBus;
using OnePlatform.Shell;

namespace OneApp.Tests;

// A portal frontend on the bus with no backend behind it accepts a file chooser request and never answers. The app's calls fail at once with the typed
// error that names what to install, instead of waiting for an answer that cannot come.
public sealed class PortalNoBackendTests : IDisposable
{
    private readonly PrivateBus _bus = new();

    public void Dispose() => _bus.Dispose();

    [Fact]
    public async Task FileDialogsFailTypedInMillisecondsWhenTheFrontendHasNoBackend()
    {
        _bus.RequireBus();
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        using var desk = _bus.Connect();
        desk.RequestName("org.freedesktop.portal.Desktop");
        desk.Export("/org/freedesktop/portal/desktop", new Chooser());

        using var host = AppHost.Create(new AppOptions("<html><body>x</body></html>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 200,
            Height = 100,
            AppId = "org.example.NoBackend",
            SessionBusAddress = _bus.Address,
        });

        var clock = Stopwatch.StartNew();
        var open = host.Shell.OpenFilesAsync(null, TestContext.Current.CancellationToken);
        var save = host.Shell.SaveFileAsync(null, TestContext.Current.CancellationToken);
        var folder = host.Shell.OpenFolderAsync(null, TestContext.Current.CancellationToken);
        var end = DateTime.UtcNow.AddSeconds(10);
        while (!(open.IsCompleted && save.IsCompleted && folder.IsCompleted) && DateTime.UtcNow < end)
        {
            host.Step(10);
        }

        Assert.True(open.IsCompleted && save.IsCompleted && folder.IsCompleted, "a dialog call kept waiting");
        Assert.True(clock.ElapsedMilliseconds < 5000, $"took {clock.ElapsedMilliseconds} ms");
        foreach (var call in new Task[] { open, save, folder })
        {
            var e = await Assert.ThrowsAsync<PortalUnavailableException>(() => call);
            Assert.Contains("no portal backend", e.Message);
        }
    }

    // The frontend takes every request and never answers.
    private sealed class Chooser() : DBusInterfaceHandler("org.freedesktop.portal.FileChooser")
    {
        public override DBusValue[]? HandleMethodCall(DBusMessage message) =>
            [DBusValue.FromObjectPath("/org/freedesktop/portal/desktop/request/x/y")];

        public override DBusValue? GetProperty(string name) => name == "version" ? DBusValue.FromUInt32(3) : null;

        public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() => new Dictionary<string, DBusValue> { ["version"] = DBusValue.FromUInt32(3) };
    }
}
