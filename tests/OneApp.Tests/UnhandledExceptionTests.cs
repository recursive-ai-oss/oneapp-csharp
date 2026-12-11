using OnePlatform;

namespace OneApp.Tests;

/// <summary>Every kind of exception nothing caught reaches <see cref="AppHost.UnhandledException"/> with where it came from, and the app decides whether the loop goes on.</summary>
public sealed class UnhandledExceptionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-crash-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private AppHost Open(Action<AppHost>? setup = null, Action<OneRender.Interaction.InteractivePage>? page = null)
    {
        var host = AppHost.Create(new AppOptions("<button id=\"b\" style=\"width:100px;height:40px\">go</button>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 300,
            Height = 200,
            CrashReportDirectory = _dir,
            Setup = page,
        });
        setup?.Invoke(host);
        host.Step(0);
        return host;
    }

    private static void ClickButton(AppHost host)
    {
        var b = host.BoundsOf("b")!.Value;
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
    }

    [Fact]
    public void AnEventHandlerThatThrowsIsReportedAndTheAppCanGoOn()
    {
        var seen = new List<AppExceptionEventArgs>();
        using var host = Open(page: p => p.Events.AddEventListener(p.DocumentTarget, "click", _ => throw new InvalidOperationException("click failed")));
        host.UnhandledException += (_, e) => seen.Add(e); // an event handler's exception does not end the app unless the app says so
        ClickButton(host);
        Assert.True(host.Step(0));
        var one = Assert.Single(seen);
        Assert.Equal(UnhandledExceptionSource.EventHandler, one.Source);
        Assert.Equal("click failed", one.Exception.Message);
        Assert.True(one.CanContinue);
        Assert.StartsWith(_dir, one.CrashReportPath);
    }

    [Fact]
    public void AnAppThatDeclinesAnEventHandlersExceptionEndsTheLoopWithIt()
    {
        var seen = new List<AppExceptionEventArgs>();
        using var host = Open(page: p => p.Events.AddEventListener(p.DocumentTarget, "click", _ => throw new InvalidOperationException("click failed")));
        host.UnhandledException += (_, e) =>
        {
            seen.Add(e);
            e.Continue = false;
        };
        ClickButton(host);
        Assert.Throws<InvalidOperationException>(() => host.Step(0));
        Assert.Single(seen);
    }

    [Fact]
    public void PostedWorkThatThrowsIsReportedAsTheUiThread()
    {
        var seen = new List<AppExceptionEventArgs>();
        var ran = false;
        using var host = Open();
        host.UnhandledException += (_, e) =>
        {
            seen.Add(e);
            e.Continue = true;
        };
        host.Post(() => throw new InvalidOperationException("posted"));
        host.Post(() => ran = true);
        host.Step(0);
        Assert.Equal(UnhandledExceptionSource.UiThread, Assert.Single(seen).Source);
        Assert.True(ran, "the work after the failing one still runs");
    }

    [Fact]
    public void AContinuationOnTheUiContextIsReportedAsSuch()
    {
        var seen = new List<AppExceptionEventArgs>();
        using var host = Open();
        host.UnhandledException += (_, e) =>
        {
            seen.Add(e);
            e.Continue = true;
        };
        // What an async void method does with an exception it throws after an await.
        SynchronizationContext.Current!.Post(_ => throw new InvalidOperationException("continuation"), null);
        host.Step(0);
        Assert.Equal(UnhandledExceptionSource.UiContext, Assert.Single(seen).Source);
    }

    [Fact]
    public void RunOffersALoopExceptionAndStopsWhenTheAppDeclines()
    {
        var seen = new List<AppExceptionEventArgs>();
        using var host = Open();
        host.UnhandledException += (_, e) => seen.Add(e);
        host.Post(() => throw new InvalidOperationException("from the loop"));
        Assert.Throws<InvalidOperationException>(() => host.Run());
        Assert.Equal(UnhandledExceptionSource.UiThread, Assert.Single(seen).Source);
        Assert.False(seen[0].Continue);
    }

    [Fact]
    public void RunGoesOnWhenTheAppChoosesTo()
    {
        var count = 0;
        using var host = Open();
        host.UnhandledException += (_, e) =>
        {
            count++;
            e.Continue = true;
        };
        host.Post(() => throw new InvalidOperationException("first"));
        host.Post(host.Quit);
        host.Run();
        Assert.Equal(1, count);
    }

    [Fact]
    public void AnUnobservedTaskIsReportedAndDoesNotEndTheApp()
    {
        // The event is process-wide, so a task another test dropped may arrive here too: only this test's own exception counts. The task is faulted
        // before it is dropped (no pool thread has to get to it first), and the wait is bounded by time, not by a count of collections.
        var seen = new List<AppExceptionEventArgs>();
        using var host = Open();
        host.UnhandledException += (_, e) =>
        {
            lock (seen)
            {
                seen.Add(e);
            }
        };
        Fail();
        AppExceptionEventArgs? mine = null;
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (mine is null && DateTime.UtcNow < deadline)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            lock (seen)
            {
                mine = seen.Find(a => a.Exception.ToString().Contains("nobody awaited", StringComparison.Ordinal));
            }

            if (mine is null)
            {
                Thread.Sleep(20);
            }
        }

        Assert.NotNull(mine);
        Assert.Equal(UnhandledExceptionSource.UnobservedTask, mine.Source);
        Assert.True(mine.Continue);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Fail()
        {
            var source = new TaskCompletionSource();
            source.SetException(new InvalidOperationException("nobody awaited"));
        }
    }

    [Fact]
    public void ABackgroundThreadExceptionWritesACrashReportAndCannotContinue()
    {
        var seen = new List<AppExceptionEventArgs>();
        using var host = Open();
        host.UnhandledException += (_, e) =>
        {
            e.Continue = true; // ignored: the runtime ends the process
            seen.Add(e);
        };
        string? path = null;
        var thread = new Thread(() => path = host.ReportEndOfProcess(new InvalidOperationException("worker failed"), UnhandledExceptionSource.BackgroundThread));
        thread.Start();
        thread.Join();
        var one = Assert.Single(seen);
        Assert.False(one.CanContinue);
        Assert.Equal(path, one.CrashReportPath);
        var text = File.ReadAllText(path!);
        Assert.Contains("Source: BackgroundThread", text);
        Assert.Contains("worker failed", text);
        Assert.Contains("InvalidOperationException", text);
        Assert.Equal(_dir, Path.GetDirectoryName(path));
    }

    [Fact]
    public void ReportsCanBeSwitchedOffAndAnUnwritableFolderIsNotASecondCrash()
    {
        using var off = AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, CrashReports = false, CrashReportDirectory = _dir });
        Assert.Null(off.ReportEndOfProcess(new InvalidOperationException("x"), UnhandledExceptionSource.BackgroundThread));
        Assert.False(Directory.Exists(_dir));

        var file = Path.Combine(Path.GetTempPath(), "oneapp-crash-file-" + Guid.NewGuid().ToString("N")[..8]);
        File.WriteAllText(file, "not a folder");
        try
        {
            using var bad = AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false, CrashReportDirectory = file });
            Assert.Null(bad.ReportEndOfProcess(new InvalidOperationException("x"), UnhandledExceptionSource.BackgroundThread));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
