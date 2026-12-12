using OnePlatform;
using OnePlatform.Shell;

namespace OneApp.Tests;

/// <summary>The app-level push API: events reach the app on the UI thread, and a desktop or headless app gets a typed refusal.</summary>
public sealed class PushShellTests
{
    private static AppHost Start() => AppHost.Create(new AppOptions("<p>x</p>")
    {
        Backend = PlatformBackendKind.Headless,
        UseGpu = false,
        Push = new PushConfiguration { SenderId = "123456789012" },
    });

    private static void Finish(AppHost host, Task task)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Step(5);
        }
    }

    [Fact]
    public void ARegistrationWithoutAPhoneIsATypedRefusal()
    {
        using var host = Start();
        Assert.False(AppShell.PushSupported);
        var register = host.Shell.RegisterForPushAsync(true, TestContext.Current.CancellationToken);
        Finish(host, register);
        Assert.IsType<ShellUnavailableException>(register.Exception!.InnerException);
        var unregister = host.Shell.UnregisterFromPushAsync(TestContext.Current.CancellationToken);
        Finish(host, unregister);
        Assert.IsType<ShellUnavailableException>(unregister.Exception!.InnerException);
        Assert.Null(host.Shell.PushToken);
    }

    [Fact]
    public void TokensAndMessagesReachTheAppOnTheUiThread()
    {
        using var host = Start();
        PushToken? token = null;
        PushMessage? received = null;
        PushMessage? opened = null;
        host.Shell.PushTokenChanged += t => token = t;
        host.Shell.PushReceived += m => received = m;
        host.Shell.PushOpened += m => opened = m;

        // The service raises its events on the system's threads; the shell hops to the UI thread before the app sees them.
        var thread = new Thread(() =>
        {
            host.Shell.RaisePushForTest(new PushToken("abcd", PushProvider.Apns), new PushMessage { Title = "A" }, new PushMessage { Title = "B" });
        });
        thread.Start();
        thread.Join();
        Assert.Null(token);
        host.Step(5);
        Assert.Equal("abcd", token!.Value.Value);
        Assert.Equal("abcd", host.Shell.PushToken!.Value.Value);
        Assert.Equal("A", received!.Title);
        Assert.Equal("B", opened!.Title);
    }

    [Fact]
    public void The_foreground_choice_is_kept_and_can_be_changed()
    {
        using var host = Start();
        Assert.Null(host.Shell.ShowPushInForeground);
        Func<PushMessage, bool> never = _ => false;
        host.Shell.ShowPushInForeground = never;
        Assert.Same(never, host.Shell.ShowPushInForeground);
        host.Shell.ShowPushInForeground = null;
        Assert.Null(host.Shell.ShowPushInForeground);
    }
}
