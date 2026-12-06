using OneApp;
using OnePlatform;

namespace OneApp.Tests;

// A Windows toast button press reaches the app as the toast's arguments on a command line. These drive the host with that argument list, so
// they run on every system.
public sealed class ToastActivationTests
{
    private const string Page = "<html><body style=\"margin:0\"><button id=\"b\" style=\"width:100px;height:30px\">b</button></body></html>";

    private static AppOptions Options() =>
        new(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, AppId = "org.example.Toast" };

    // What a toast button carries (Windows passes it as one argument).
    private static string Arguments(string id, string action) =>
        "oneplatform-toast=" + Uri.EscapeDataString(id) + "&action=" + Uri.EscapeDataString(action);

    [Fact]
    public void AnAppStartedByAToastButtonGetsTheActionOnceItsHostIsUp()
    {
        using var host = AppHost.CreateOrActivate(Options(), ["--x", Arguments("call 1", "button1")])!;
        var seen = new List<string>();
        host.Shell.NotificationActivated += (id, action) => seen.Add(id + "|" + action);
        Assert.Empty(seen); // not before the host steps
        host.Step(0);
        host.Step(0);
        Assert.Equal(["call 1|button1"], seen);
    }

    [Fact]
    public void ARunningAppGetsTheActionFromASecondLaunchsArguments()
    {
        using var host = AppHost.Create(Options());
        var seen = new List<string>();
        var launched = 0;
        host.Shell.NotificationActivated += (id, action) => seen.Add(id + "|" + action);
        host.LaunchedAgain += _ => launched++;
        host.Step(0);

        host.HandleSecondLaunch([Arguments("n", "default")], null);

        Assert.Equal(1, launched);
        Assert.Equal(["n|default"], seen);
    }

    [Fact]
    public void ALaunchWithoutToastArgumentsRaisesNothing()
    {
        using var host = AppHost.CreateOrActivate(Options(), ["40", "buttons"])!;
        var seen = 0;
        host.Shell.NotificationActivated += (_, _) => seen++;
        host.Step(0);
        host.HandleSecondLaunch(["file.txt"], null);
        Assert.Equal(0, seen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClickReportedBothWaysIsDeliveredOnce(bool launchFirst)
    {
        using var host = AppHost.Create(Options());
        var seen = new List<string>();
        host.Shell.NotificationActivated += (id, action) => seen.Add(id + "|" + action);
        host.Step(0);

        if (launchFirst)
        {
            host.HandleSecondLaunch([Arguments("n", "button0")], null);
            host.Shell.RunNotificationAction("n", "button0");
        }
        else
        {
            host.Shell.RunNotificationAction("n", "button0");
            host.HandleSecondLaunch([Arguments("n", "button0")], null);
        }

        Assert.Equal(["n|button0"], seen);

        // a later click of the same button is a new click
        host.Shell.RunNotificationAction("n", "button0");
        Assert.Equal(["n|button0", "n|button0"], seen);
    }

    [Fact]
    public void ButtonsFollowThePackageIdentityOnWindowsAndAreOfferedElsewhere() =>
        Assert.Equal(!OperatingSystem.IsWindows() || OnePlatform.Shell.WindowsDesktop.HasPackageIdentity, AppShell.NotificationButtons);
}
