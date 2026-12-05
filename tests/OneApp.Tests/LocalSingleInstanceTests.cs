using System.Diagnostics;
using OneApp;
using OnePlatform;
using OnePlatform.Shell;
using OnePlatform.SystemDesktop;

namespace OneApp.Tests;

// Single instance without a session bus (Windows, macOS) and shell calls made from a thread that does not run the loop. The real-key test
// needs an interactive Windows desktop and skips elsewhere.
public sealed class LocalSingleInstanceTests
{
    private const string Page = "<html><body style=\"margin:0\"><button id=\"b\" style=\"width:100px;height:30px\">b</button></body></html>";
    private const string ChildVariable = "ONEAPP_TEST_SECOND_LAUNCH_APP";

    private static AppOptions Options(string id, bool raise) =>
        new(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, AppId = id, SingleInstance = true, ActivateOnSecondLaunch = raise };

    // The child process of ASecondProcessLaunchReachesTheRunningCopy: it does nothing unless the parent set the variable.
    [Fact]
    public void SecondLaunchChild()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is not { Length: > 0 } id)
        {
            return;
        }

        Assert.Null(AppHost.CreateOrActivate(Options(id, true), ["--again", "from-child"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASecondProcessLaunchReachesTheRunningCopy(bool raise)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), "the socket hand-over is the path of Windows and macOS");
        Assert.SkipWhen(Environment.GetEnvironmentVariable(ChildVariable) is not null, "inside the child");
        var id = "org.example.LocalSecond" + (raise ? "A" : "B") + Environment.ProcessId;
        using var first = AppHost.CreateOrActivate(Options(id, raise), []);
        Assert.NotNull(first);
        var activated = new List<string>();
        var launched = new List<string>();
        first.Activated += r => activated.Add(string.Join(',', r.Arguments));
        first.LaunchedAgain += a => launched.Add(string.Join(',', a));
        first.Step(0);

        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("-method");
        info.ArgumentList.Add("*.SecondLaunchChild");
        info.Environment[ChildVariable] = id;
        using var child = Process.Start(info)!;
        var exit = Task.Run(() => child.WaitForExit(60_000), TestContext.Current.CancellationToken);
        for (var i = 0; i < 600 && !(exit.IsCompleted && activated.Count > 0); i++)
        {
            first.Step(100);
        }

        Assert.True(await exit, "the second launch did not exit");
        Assert.Equal(0, child.ExitCode);
        Assert.Equal(["--again,from-child"], activated);
        Assert.Equal(["--again,from-child"], launched);
    }

    // The same hand-over without a second process, so it also runs where only one test host is allowed.
    [Fact]
    public async Task ASecondLaunchRaisesActivatedWithoutRaisingTheWindow()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), "the socket hand-over is the path of Windows and macOS");
        var options = Options("org.example.LocalSecondThread" + Environment.ProcessId, raise: false);
        using var first = AppHost.CreateOrActivate(options, []);
        Assert.NotNull(first);
        var seen = new List<string>();
        first.Activated += r => seen.Add(string.Join(',', r.Arguments));
        first.Step(0);
        var second = Task.Run(() => AppHost.CreateOrActivate(options, ["x"]), TestContext.Current.CancellationToken);
        for (var i = 0; i < 100 && !(second.IsCompleted && seen.Count > 0); i++)
        {
            first.Step(100);
        }

        Assert.Null(await second);
        Assert.Equal(["x"], seen);
    }

    [Fact]
    public async Task AHotkeyBoundFromAnotherThreadFiresOnARealKeyPress()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the Windows hotkey window must live on the thread that pumps");
        SystemInput input;
        try
        {
            input = SystemInput.Open();
        }
        catch (ShellUnavailableException e)
        {
            Assert.Skip("no interactive desktop: " + e.Message);
            return;
        }

        using var _ = input;
        using var host = AppHost.Create(new AppOptions(Page) { UseGpu = false, Width = 300, Height = 200, AppId = "org.example.Hotkey" });
        host.Step(0);
        var fired = 0;
        var bind = Task.Run(() => host.Shell.BindHotkeysAsync(
            [new Hotkey("k", "K", () => fired++) { PreferredTrigger = "CTRL+ALT+SHIFT+F10" }]), TestContext.Current.CancellationToken);
        for (var i = 0; i < 100 && !bind.IsCompleted; i++)
        {
            host.Step(50);
        }

        Assert.True(bind.IsCompleted, "the binding never completed");
        await bind;
        input.Key(Key.LeftControl, true);
        input.Key(Key.LeftAlt, true);
        input.Key(Key.LeftShift, true);
        input.KeyPress(Key.F10);
        input.Key(Key.LeftShift, false);
        input.Key(Key.LeftAlt, false);
        input.Key(Key.LeftControl, false);
        for (var i = 0; i < 100 && fired == 0; i++)
        {
            host.Step(50);
        }

        Assert.Equal(1, fired);
    }
}
