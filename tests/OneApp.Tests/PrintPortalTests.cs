using OnePlatform;
using OnePlatform.DBus;
using OnePlatform.Printing;

namespace OneApp.Tests;

/// <summary>
/// The print flow of a real-desktop app on Linux against a stand-in for the Print portal, written from the portal's documentation on a private bus: the dialog's
/// choices decide the paper the page is laid out for, and the finished PDF reaches the portal as a read-only descriptor.
/// </summary>
internal static class FdProbe
{
    /// <summary>The access mode of an open descriptor: 0 read-only, 1 write-only, 2 read-write, read from the process's own descriptor table.</summary>
    public static int AccessMode(Microsoft.Win32.SafeHandles.SafeFileHandle h)
    {
        var line = File.ReadAllLines("/proc/self/fdinfo/" + (int)h.DangerousGetHandle()).First(l => l.StartsWith("flags:", StringComparison.Ordinal));
        return Convert.ToInt32(line["flags:".Length..].Trim(), 8) & 3;
    }
}

public sealed class PrintPortalTests : IClassFixture<PrivateBus>
{
    private const string Html = "<title>Portal page</title><style>@media print { .screen { display: none } }</style><h1>Printed through the portal</h1><p class=screen>on screen only</p>";
    private const string Interface = "org.freedesktop.portal.Print";
    private readonly PrivateBus _bus;

    public PrintPortalTests(PrivateBus bus) => _bus = bus;

    internal sealed class Handler(string name, Func<DBusMessage, DBusValue[]?> call) : DBusInterfaceHandler(name)
    {
        public override DBusValue[]? HandleMethodCall(DBusMessage message) => call(message);

        public override DBusValue? GetProperty(string name) => name == "version" ? DBusValue.FromUInt32(1) : null;

        public override IReadOnlyDictionary<string, DBusValue> GetAllProperties() => new Dictionary<string, DBusValue> { ["version"] = DBusValue.FromUInt32(1) };
    }

    internal sealed class Portal : IDisposable
    {
        private readonly DBusConnection _desk;
        public uint Response;
        public byte[]? Printed;
        public string? Title;
        public int Access = -1;

        public Portal(DBusConnection desk)
        {
            _desk = desk;
            desk.RequestName("org.freedesktop.portal.Desktop");
            desk.RequestName("org.freedesktop.impl.portal.desktop.test"); // the backend the frontend needs
            desk.Export("/org/freedesktop/portal/desktop", new Handler(Interface, Call));
        }

        private DBusValue[]? Call(DBusMessage m)
        {
            if (m.Member is not ("PreparePrint" or "Print"))
            {
                return null;
            }

            var token = m.Body[^1].GetOptions()["handle_token"].GetString();
            var handle = "/org/freedesktop/portal/desktop/request/" + m.Sender![1..].Replace('.', '_') + "/" + token;
            _desk.Export(handle, new Handler("org.freedesktop.portal.Request", r => r.Member == "Close" ? [] : null));
            Dictionary<string, DBusValue> results = [];
            if (m.Member == "PreparePrint")
            {
                // The user picked US Letter, landscape.
                results["settings"] = DBusValue.FromArray("{sv}", [DBusValue.FromDictEntry(DBusValue.FromString("orientation"), DBusValue.FromVariant(DBusValue.FromString("landscape")))]);
                results["page-setup"] = DBusValue.FromOptions(new KeyValuePair<string, DBusValue>[]
                {
                    new("Width", DBusValue.FromDouble(215.9)),
                    new("Height", DBusValue.FromDouble(279.4)),
                    new("Name", DBusValue.FromString("na_letter")),
                });
                results["token"] = DBusValue.FromUInt32(7);
            }
            else if (Response == 0)
            {
                Title = m.Body[1].GetString();
                using var fd = m.UnixFds[(int)m.Body[2].GetUInt32()];
                Access = FdAccess(fd);
                using var stream = new FileStream(fd, FileAccess.Read, 1);
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                Printed = copy.ToArray();
            }

            _desk.EmitSignal(handle, "org.freedesktop.portal.Request", "Response", DBusValue.FromUInt32(m.Member == "PreparePrint" ? Response : 0), DBusValue.FromOptions(Response == 0 || m.Member == "Print" ? results : new Dictionary<string, DBusValue>()));
            return [DBusValue.FromObjectPath(handle)];
        }

        public void Dispose() => _desk.ReleaseName("org.freedesktop.portal.Desktop");
    }

    private static int FdAccess(Microsoft.Win32.SafeHandles.SafeFileHandle fd) => FdProbe.AccessMode(fd);

    private AppHost Start() => AppHost.Create(new AppOptions(Html)
    {
        Backend = PlatformBackendKind.Headless,
        UseGpu = false,
        Width = 600,
        Height = 400,
        AppId = "org.example.PrintTests",
        SessionBusAddress = _bus.Address,
        Accessibility = AccessibilityMode.Off,
    });

    private static T Finish<T>(AppHost host, Task<T> task)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(20))
        {
            host.Step(5);
        }

        Assert.True(task.IsCompleted, "the print did not finish");
        return task.GetAwaiter().GetResult();
    }

    [Fact]
    public void TheDialogsPaperShapesThePagesAndThePdfReachesThePortal()
    {
        _bus.RequireBus();
        using var desk = _bus.ConnectWithUnixFds();
        using var portal = new Portal(desk);
        using var host = Start();
        host.Step(20);
        Assert.False(host.Shell.IsSimulated);
        var window = host.MainWindow;
        var events = new List<string>();
        window.BeforePrint += () => events.Add("before");
        window.AfterPrint += () => events.Add("after");

        var result = Finish(host, window.PrintAsync(new PrintOptions { Title = "Quarterly" }, TestContext.Current.CancellationToken));

        Assert.False(result.Cancelled);
        Assert.Equal("Quarterly", portal.Title);
        Assert.Equal(0, portal.Access);
        Assert.NotNull(portal.Printed);
        Assert.Equal(["before", "after"], events);
        var pdf = PdfTools.Save(portal.Printed, "portal-print");
        var bytes = portal.Printed;
        Assert.Contains("792 x 612", PdfTools.Info(bytes, "Page size", "portal-info"));
        var text = PdfTools.Text(bytes, "portal-text");
        Assert.Contains("Printed through the portal", text);
        Assert.DoesNotContain("on screen only", text);
        Assert.True(File.Exists(pdf));
    }

    [Fact]
    public void ADialogTheUserClosesIsACancellationNotAnError()
    {
        _bus.RequireBus();
        using var desk = _bus.ConnectWithUnixFds();
        using var portal = new Portal(desk) { Response = 1 };
        using var host = Start();
        host.Step(20);
        var window = host.MainWindow;
        var events = new List<string>();
        window.BeforePrint += () => events.Add("before");

        var result = Finish(host, window.PrintAsync(null, TestContext.Current.CancellationToken));

        Assert.True(result.Cancelled);
        Assert.Equal(0, result.Pages);
        Assert.Null(portal.Printed);
        Assert.Empty(events);
    }

    [Fact]
    public void AMissingPortalIsATypedErrorThatNamesWhatToInstall()
    {
        _bus.RequireBus();
        using var host = Start();
        host.Step(20);
        var task = host.MainWindow.PrintAsync(null, TestContext.Current.CancellationToken);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(20))
        {
            host.Step(5);
        }

        Assert.True(task.IsFaulted);
        Assert.IsAssignableFrom<OnePlatform.Shell.ShellUnavailableException>(task.Exception!.InnerException);
    }
}
