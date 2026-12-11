#if ONEAPP_HARNESS
using OnePlatform;
using OnePlatform.Shell;

namespace OneApp.Tests;

/// <summary>Secrets and open/reveal through <see cref="AppShell"/>: the stand-ins on a headless app, and the real system store when a private session bus runs one.</summary>
[Collection("Harness listeners")]
public sealed class SecretsAndFilesTests : IDisposable
{
    private const string Page = "<body><p id=t>hi</p></body>";

    private readonly HarnessTests _harness = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oa-sf-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        _harness.Dispose();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public async Task StandInSecretsStoreReplaceAndDelete()
    {
        using var host = _harness.Start(html: Page);
        var shell = host.Shell;
        Assert.True(shell.IsSimulated);
        Assert.True(shell.SecretsSupported);
        Assert.True(await shell.SecretsAvailableAsync(TestContext.Current.CancellationToken));
        Assert.Null(await shell.GetSecretAsync("svc", "alice", TestContext.Current.CancellationToken));
        await shell.SetSecretAsync("svc", "alice", "tok-€-1", TestContext.Current.CancellationToken);
        Assert.Equal("tok-€-1", await shell.GetSecretAsync("svc", "alice", TestContext.Current.CancellationToken));
        await shell.SetSecretAsync("svc", "alice", new byte[] { 0, 1, 255 }, TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 0, 1, 255 }, await shell.GetSecretBytesAsync("svc", "alice", TestContext.Current.CancellationToken));
        var bad = await Assert.ThrowsAsync<SecretStoreException>(() => shell.GetSecretAsync("svc", "alice", TestContext.Current.CancellationToken));
        Assert.Equal(SecretStoreFailure.Failed, bad.Failure);
        Assert.True(await shell.DeleteSecretAsync("svc", "alice", TestContext.Current.CancellationToken));
        Assert.False(await shell.DeleteSecretAsync("svc", "alice", TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => { _ = shell.SetSecretAsync("", "a", "x", TestContext.Current.CancellationToken); });
        Assert.Throws<ArgumentException>(() => { _ = shell.GetSecretAsync("s", "a\0b", TestContext.Current.CancellationToken); });
    }

    [Fact]
    public async Task StandInOpenAndRevealAreRecordedNotLaunched()
    {
        using var host = _harness.Start(html: Page);
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "a.txt");
        File.WriteAllText(file, "x");
        Assert.True(host.Shell.CanOpenFiles);
        await host.Shell.OpenPathAsync(file, TestContext.Current.CancellationToken);
        await host.Shell.RevealPathAsync(_dir, TestContext.Current.CancellationToken);
        host.OpenUrl(new Uri(file).AbsoluteUri);
        Assert.Equal([("open", file), ("reveal", _dir), ("open", file)], host.Shell.Simulation.FileRequests.Select(r => (r.Action, r.Path)).ToArray());
        Assert.Empty(host.OpenedUrls);

        await Assert.ThrowsAsync<FileNotFoundException>(() => host.Shell.OpenPathAsync(Path.Combine(_dir, "missing"), TestContext.Current.CancellationToken));
        Assert.Throws<FileNotFoundException>(() => host.OpenUrl(new Uri(Path.Combine(_dir, "missing")).AbsoluteUri));
        Assert.Throws<ArgumentException>(() => host.OpenUrl("file://example.com/etc/hosts"));
        Assert.Equal(3, host.Shell.Simulation.FileRequests.Count);

        // A link in a page never opens a local file: the app decides that, not the page.
        Exception? failed = null;
        host.LinkOpenFailed += (_, e) => failed = e;
        host.OpenLink(new Uri(file).AbsoluteUri);
        Assert.IsType<ArgumentException>(failed);
        Assert.Equal(3, host.Shell.Simulation.FileRequests.Count);
    }

    [Fact]
    public async Task HarnessReportsSecretPresenceAndFileRequestsWithoutTheValue()
    {
        using var host = _harness.Start(html: Page);
        Directory.CreateDirectory(_dir);
        await host.Shell.SetSecretAsync("svc", "bob", "hunter2-value", TestContext.Current.CancellationToken);
        await host.Shell.RevealPathAsync(_dir, TestContext.Current.CancellationToken);
        HarnessTests.Drive(host, null, async s =>
        {
            var some = await s.Call("secret_get", """{"service":"svc","account":"bob"}""");
            Assert.True(some.Json.GetProperty("present").GetBoolean());
            Assert.Equal(13, some.Json.GetProperty("length").GetInt32());
            Assert.DoesNotContain("hunter2", some.Json.ToString());
            var none = await s.Call("secret_get", """{"service":"svc","account":"nobody"}""");
            Assert.False(none.Json.GetProperty("present").GetBoolean());
            Assert.True((await s.Call("secret_get", """{"service":"svc"}""")).IsError);

            var files = (await s.Call("opened_files", """{"clear":true}""")).Json.GetProperty("requests");
            Assert.Equal(1, files.GetArrayLength());
            Assert.Equal("reveal", files[0].GetProperty("action").GetString());
            Assert.Equal(_dir, files[0].GetProperty("path").GetString());
            Assert.Equal(0, (await s.Call("opened_files", "{}")).Json.GetProperty("requests").GetArrayLength());
            return 0;
        });
    }

    // Runs where the job started a private session bus with a Secret Service on it and named it (ONEAPP_TEST_KEYRING_BUS); the default store
    // is read from DBUS_SESSION_BUS_ADDRESS, so the job sets both to that bus.
    [Fact]
    public void SecretsRoundTripThroughTheSystemStore()
    {
        // Windows has Credential Manager in every session; the test deletes the secret it made.
        var bus = Environment.GetEnvironmentVariable("ONEAPP_TEST_KEYRING_BUS");
        var onWindows = OperatingSystem.IsWindows();
        Assert.SkipUnless(onWindows || bus is { Length: > 0 } && bus == Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"), "no private Secret Service bus (ONEAPP_TEST_KEYRING_BUS)");
        bus = onWindows ? null : bus;
        using var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 200, DesktopServices = DesktopServicesMode.Real, SessionBusAddress = bus });
        var shell = host.Shell;
        Assert.False(shell.IsSimulated);
        var service = "oneapp-test-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            Assert.True(Pump(host, shell.SecretsAvailableAsync(TestContext.Current.CancellationToken)));
            Assert.Null(Pump(host, shell.GetSecretAsync(service, "alice", TestContext.Current.CancellationToken)));
            Pump(host, shell.SetSecretAsync(service, "alice", "tok-€-1", TestContext.Current.CancellationToken));
            Assert.Equal("tok-€-1", Pump(host, shell.GetSecretAsync(service, "alice", TestContext.Current.CancellationToken)));
            Assert.Equal((true, 9), shell.PeekSecret(service, "alice"));
            Pump(host, shell.SetSecretAsync(service, "alice", new byte[] { 0, 1, 2, 255 }, TestContext.Current.CancellationToken));
            Assert.Equal(new byte[] { 0, 1, 2, 255 }, Pump(host, shell.GetSecretBytesAsync(service, "alice", TestContext.Current.CancellationToken)));
            Assert.True(Pump(host, shell.DeleteSecretAsync(service, "alice", TestContext.Current.CancellationToken)));
            Assert.False(Pump(host, shell.DeleteSecretAsync(service, "alice", TestContext.Current.CancellationToken)));
            Assert.Equal((false, 0), shell.PeekSecret(service, "alice"));
        }
        finally
        {
            Pump(host, shell.DeleteSecretAsync(service, "alice", TestContext.Current.CancellationToken));
        }
    }

    // The shell completes its tasks on the UI thread as the host steps, so step this thread (the one that made the host) until the task is done.
    private static T Pump<T>(AppHost host, Task<T> task)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The shell's task did not complete in 30 s.");
            }

            host.Step(10);
        }

        return task.GetAwaiter().GetResult();
    }

    private static void Pump(AppHost host, Task task) => Pump(host, task.ContinueWith(_ => 0, TaskContinuationOptions.ExecuteSynchronously));
}
#endif
