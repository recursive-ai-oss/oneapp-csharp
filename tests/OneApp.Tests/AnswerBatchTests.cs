using OneApp;
using OnePlatform;
using Xunit;

namespace OneApp.Tests;

// Spelling answers, link-open outcomes and single instance without a bus: the parts of the host that must not do work per item or throw on a missing service.
[Collection("Harness listeners")]
public sealed class AnswerBatchTests
{
    [Fact]
    public void AnswersThatArriveBeforeTheFlushShareOneFlush()
    {
        var scheduled = new List<Action>();
        var flushed = new List<int>();
        var batch = new AnswerBatch<int>(scheduled.Add, items => flushed.Add(items.Count));
        for (var i = 0; i < 2000; i++)
        {
            batch.Add(i);
        }

        Assert.Single(scheduled);
        Assert.Empty(flushed);
        scheduled[0]();
        Assert.Equal([2000], flushed);

        // The next answer starts a new batch.
        batch.Add(1);
        Assert.Equal(2, scheduled.Count);
        scheduled[1]();
        Assert.Equal([2000, 1], flushed);
        Assert.Equal(2, batch.Flushes);
    }

    [Fact]
    public void ADismissedOrUnavailableOpenReachesLinkOpenFailed()
    {
        using var host = AppHost.Create(new AppOptions("<body>x</body>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 200, Height = 100 });
        host.Step(0);
        var failures = new List<string>();
        host.LinkOpenFailed += (url, ex) => failures.Add(url + " " + ex.GetType().Name);
        host.ReportFileOpen("file:///a", Task.FromCanceled(new CancellationToken(true)));
        host.ReportFileOpen("file:///b", Task.FromException(new OnePlatform.Shell.ShellUnavailableException("Open", "a handler")));
        host.ReportFileOpen("file:///c", Task.CompletedTask);
        // The continuations run on the thread pool, which is busy while the other tests run: wait by the clock, not by a count of turns.
        var until = DateTime.UtcNow.AddSeconds(30);
        while (failures.Count < 2 && DateTime.UtcNow < until)
        {
            host.Step(10);
        }

        Assert.Equal(["file:///a OperationCanceledException", "file:///b ShellUnavailableException"], failures.Order().ToArray());
    }

    [Fact]
    public async Task SingleInstanceWithoutASessionBusFallsBackToTheLocalSocket()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "the bus-less fallback is a Linux path");
        var saved = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        var savedTmp = Environment.GetEnvironmentVariable("TMPDIR");
        Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", null);
        // The socket lives in the temp folder and a Unix socket path is limited to 108 characters; a build workspace's TMPDIR can be longer.
        Environment.SetEnvironmentVariable("TMPDIR", "/tmp");
        try
        {
            var options = new AppOptions("<body>x</body>")
            {
                Backend = PlatformBackendKind.Headless, UseGpu = false, AppId = "org.example.NoBus" + Environment.ProcessId, SingleInstance = true,
                DesktopServices = DesktopServicesMode.Real,
            };
            using var first = AppHost.CreateOrActivate(options, []);
            Assert.NotNull(first);
            first.Step(0);
            var second = Task.Run(() => AppHost.CreateOrActivate(options, ["--again"]), TestContext.Current.CancellationToken);
            for (var i = 0; i < 100 && !second.IsCompleted; i++)
            {
                first.Step(100);
            }

            Assert.Null(await second);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", saved);
            Environment.SetEnvironmentVariable("TMPDIR", savedTmp);
        }
    }
}
