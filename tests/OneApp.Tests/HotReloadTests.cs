#if ONEAPP_HARNESS
using System.Text.Json;
using OneApp.HotReload;
using System.Runtime.CompilerServices;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>Hot reload with a fake build: what a finished build does to the running app, and what a client of the harness sees.</summary>
[Collection("Harness listeners")]
public sealed class HotReloadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "oneapp-hr-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly HarnessTests _harness = new();

    public HotReloadTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        File.WriteAllText(Path.Combine(_root, "src", "App.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(_root, "src", "Probe.css"), "#outer { padding: 8px; }");
        File.WriteAllText(Path.Combine(_root, "src", "Probe.html"), "<div id=\"outer\"></div>");
        File.WriteAllText(Path.Combine(_root, "src", "Probe.cs"), "// code");
    }

    public void Dispose()
    {
        _harness.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private string Src(string name) => Path.Combine(_root, "src", name);

    private sealed class FakeBuild(Func<string, BuildOutcome> run) : IReloadBuild
    {
        public int Runs { get; private set; }

        public BuildOutcome Run(string project, string configuration, string outDir, string generatedDir)
        {
            Runs++;
            Directory.CreateDirectory(generatedDir);
            return run(generatedDir);
        }
    }

    private static void WriteGenerated(string dir, string key, string css) =>
        File.WriteAllText(Path.Combine(dir, "OneApp.Tests.Probe.oui.g.cs"),
            "__s0.Context.AddStyleSheet(\"" + key + "\", __Css());\n    private static string __Css() => \"" + css.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal) + "\";\n");

    private static BuildOutcome Ok() => new(true, [], string.Empty);

    private static BuildOutcome Broken(string id, string message) => new(false, [new ReloadDiagnostic("error", id, message, "Probe.html", 3, 5)], string.Empty);

    private (AppHost Host, Probe Probe, HotReloader Reloader, FakeBuild Build, List<ReloadResult> Restarts) Open(Func<string, BuildOutcome> build, bool listen = false)
    {
        var probe = new Probe { Name = "Ada" };
        var host = AppHost.Create(new AppOptions(probe)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 400,
            Height = 300,
            Harness = listen ? "unix:" + _harness.SocketPath("hr") : null,
        });
        host.Step(0);
        var fake = new FakeBuild(build);
        var restarts = new List<ReloadResult>();
        var reloader = new HotReloader(
            host,
            new ReloadConfig { Project = Src("App.csproj"), AssemblyName = "App", WorkRoot = Path.Combine(_root, "work"), Debounce = TimeSpan.FromHours(1) },
            fake,
            (_, result) =>
            {
                restarts.Add(result);
                return true;
            },
            watch: false);
        host.UseReloader(reloader);
        return (host, probe, reloader, fake, restarts);
    }

    // The reload runs on a worker (as the file watcher's timer does) and posts its UI work to the host, so the test thread runs the loop.
    private static void Reload(AppHost host, HotReloader reloader, params string[] changed)
    {
        foreach (var f in changed)
        {
            reloader.Changed(f);
        }

        var task = Task.Run(reloader.RunPending);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            host.Step(5);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "the reload did not finish");
        }

        task.GetAwaiter().GetResult();
        host.Step(0);
    }

    private static string Head(AppHost host)
    {
        var doc = host.Page!.MutableDocument!;
        return doc.SerializeChildren(doc.DocumentElement.FirstChild);
    }

    [Fact]
    public void ABuildThatChangesNoShownStylesheetIsNotReportedAsApplied()
    {
        string key = "", shown = "";
        var (host, _, reloader, build, restarts) = Open(dir => { WriteGenerated(dir, key, shown); return Ok(); });
        using (host)
        {
            (key, shown) = host.MainWindow.Screen.Components!.StyleSheets.First();
            File.WriteAllText(Src("Probe.css"), "#outer { padding: 8px; } /* a comment */");
            Reload(host, reloader, Src("Probe.css"));

            Assert.Equal(ReloadKind.Unchanged, reloader.Last!.Kind);
            Assert.Empty(reloader.Last.Sheets);
            Assert.Contains("nothing on screen changed", reloader.Last.Summary, StringComparison.Ordinal);
            Assert.Empty(restarts);
        }
    }

    [Fact]
    public void AStylesheetEditIsAppliedInPlaceAndTheComponentKeepsItsState()
    {
        string key = "";
        var (host, probe, reloader, build, restarts) = Open(dir => { WriteGenerated(dir, key, "#outer { padding: 40px; }"); return Ok(); });
        using (host)
        {
            key = host.MainWindow.Screen.Components!.StyleSheets.First().Key;
            probe.Count = 7;
            host.Step(0);
            Assert.DoesNotContain("padding: 40px", Head(host));

            File.WriteAllText(Src("Probe.css"), "#outer { padding: 40px; }");
            Reload(host, reloader, Src("Probe.css"));

            Assert.Equal(1, build.Runs);
            Assert.Empty(restarts);
            Assert.Equal(ReloadKind.Applied, reloader.Last!.Kind);
            Assert.Equal(1, reloader.Generation);
            Assert.Equal([key], reloader.Last.Sheets);
            Assert.Contains("padding: 40px", Head(host));
            Assert.Equal(7, probe.Count);
            Assert.False(host.IsClosed);
        }
    }


    private static string ProbeTemplate([CallerFilePath] string here = "") => File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "Components", "Probe.html"));

    private static void Wheel(AppHost host, string id, float dy)
    {
        var b = host.BoundsOf(id)!.Value;
        host.Platform.Injector.PointerMove(host.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
        host.Platform.Injector.Wheel(host.Window.Id, 0, -dy);
        host.Step(0);
    }

    [Fact]
    public void ATemplateEditIsAppliedInPlaceWithStateFocusAndScrollKept()
    {
        var (host, probe, reloader, build, restarts) = Open(_ => Ok());
        using (host)
        {
            var original = ProbeTemplate();
            File.WriteAllText(Src("Probe.html"), original);
            // Re-read the baseline: the file now holds the component's template, so the next save is a change against it.
            var scrolling = original.Replace("<ul id=\"list\">", "<ul id=\"list\" style=\"height:40px;overflow:auto\">");
            probe.Items = [.. Enumerable.Range(1, 30)];
            probe.Count = 4;
            host.Step(0);

            Reload(host, reloader, Src("Probe.html"));
            Assert.Equal(ReloadKind.Applied, reloader.Last!.Kind);
            File.WriteAllText(Src("Probe.html"), scrolling);
            Reload(host, reloader, Src("Probe.html"));
            Assert.Equal(ReloadKind.Applied, reloader.Last!.Kind);
            Assert.Equal("Template applied in place; component state, focus and scroll kept.", reloader.Last.Summary);

            // Type into the field, scroll the list, then edit the template again.
            var b = host.BoundsOf("name")!.Value;
            host.Platform.Injector.PointerMove(host.Window.Id, b.X + 10, b.Y + 5);
            host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, true);
            host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, false);
            host.Platform.Injector.Text(host.Window.Id, "abc");
            host.Step(0);
            var typed = probe.Name;
            Wheel(host, "list", 2);
            var top = host.Page!.Layout.ScrollTop(host.Page.Page.Document.Root.QuerySelector("#list"));
            Assert.True(top > 0, "the list scrolled");

            File.WriteAllText(Src("Probe.html"), scrolling.Replace("<p id=\"echo\">{Name}</p>", "<p id=\"echo\" class=\"edited\">{Name}!</p>"));
            Reload(host, reloader, Src("Probe.html"));

            Assert.Equal(ReloadKind.Applied, reloader.Last!.Kind);
            Assert.Equal(0, build.Runs);
            Assert.Empty(restarts);
            Assert.False(host.IsClosed);
            Assert.Equal(4, probe.Count);
            Assert.Equal(typed, probe.Name);
            Assert.Contains("abc", typed);
            Assert.Equal(typed + "!", host.TextOf("echo"));
            Assert.Single(host.Page.Page.Document.Root.QuerySelectorAll("#echo.edited"));
            Assert.Equal("name", host.Page.FocusedElement.Id);
            Assert.Equal(typed, host.Page.GetValue(host.Page.FocusedElement));
            Assert.Equal(top, host.Page.Layout.ScrollTop(host.Page.Page.Document.Root.QuerySelector("#list")));
        }
    }

    [Fact]
    public void ATemplateThatNeedsANewMemberFallsBackToARebuildAndATemplateWithErrorsIsRejected()
    {
        var (host, probe, reloader, build, restarts) = Open(_ => Ok());
        using (host)
        {
            var original = ProbeTemplate();
            File.WriteAllText(Src("Probe.html"), original);
            Reload(host, reloader, Src("Probe.html"));

            File.WriteAllText(Src("Probe.html"), original.Replace("<p id=\"echo\">{Name}</p>", "<p id=\"echo\">{Name.ToUpper()}</p>"));
            Reload(host, reloader, Src("Probe.html"));
            Assert.Equal(1, build.Runs);
            Assert.Equal(ReloadKind.Restarted, Assert.Single(restarts).Kind);
        }

        var (host2, _, reloader2, build2, restarts2) = Open(_ => Ok());
        using (host2)
        {
            var original = ProbeTemplate();
            File.WriteAllText(Src("Probe.html"), original);
            Reload(host2, reloader2, Src("Probe.html"));
            File.WriteAllText(Src("Probe.html"), original.Replace("<p id=\"echo\">{Name}</p>", "<p id=\"echo\"><blink>{Name}</blink></p>"));
            Reload(host2, reloader2, Src("Probe.html"));
            Assert.Equal(ReloadKind.Failed, reloader2.Last!.Kind);
            Assert.NotEmpty(reloader2.Last.Diagnostics);
            Assert.StartsWith("OUI", reloader2.Last.Diagnostics[0].Id);
            Assert.Equal(0, build2.Runs);
            Assert.Empty(restarts2);
            Assert.False(host2.IsClosed);
            Assert.Equal("Ada", host2.TextOf("echo"));
        }
    }

    [Fact]
    public void ComponentStateIsCarriedToTheNextBuild()
    {
        var a = new Probe { Name = "Ada", Count = 9, Items = [1, 2] };
        var file = Path.Combine(_root, "state.json");
        ComponentState.Capture(a, file);
        var b = new Probe();
        var host = AppHost.Create(new AppOptions(b) { Backend = PlatformBackendKind.Headless, UseGpu = false });
        using (host)
        {
            Assert.Equal(3, ComponentState.Restore(b, file));
            Assert.Equal(9, b.Count);
            Assert.Equal("Ada", b.Name);
            Assert.Empty(b.Items);
        }
    }

    [Fact]
    public void ASavedFileWithTheSameContentBuildsNothing()
    {
        var (host, _, reloader, build, _) = Open(_ => Ok());
        using (host)
        {
            File.WriteAllText(Src("Probe.css"), "#outer { padding: 8px; }");
            Reload(host, reloader, Src("Probe.css"), Path.Combine(_root, "src", "obj", "x.cs"), Src("notes.txt"));
            Assert.Equal(0, build.Runs);
            Assert.Null(reloader.Last);
        }
    }

    [Fact]
    public void ATemplateEditNeedsNewCodeSoTheAppRestartsFromTheNewBuild()
    {
        var (host, _, reloader, build, restarts) = Open(_ => Ok());
        using (host)
        {
            File.WriteAllText(Src("Probe.html"), ProbeTemplate().Replace("<p id=\"echo\">{Name}</p>", "<p id=\"echo\">{Name.ToUpper()}</p>"));
            Reload(host, reloader, Src("Probe.html"));

            Assert.Equal(1, build.Runs);
            var result = Assert.Single(restarts);
            Assert.Equal(ReloadKind.Restarted, result.Kind);
            Assert.Equal(["Probe.html"], result.Files);
            Assert.True(host.IsClosed, "the old process quits once the new one has started");
            Assert.Equal(result, reloader.Last);
            Assert.Contains("\"name\":\"Name\"", File.ReadAllText(Path.Combine(_root, "work", "state.json")));
        }
    }

    [Fact]
    public void ANewStylesheetFileIsACodeChange()
    {
        var (host, _, reloader, _, restarts) = Open(_ => Ok());
        using (host)
        {
            File.WriteAllText(Src("Other.css"), ".x { color: red; }");
            Reload(host, reloader, Src("Other.css"));
            Assert.Single(restarts);
        }
    }

    [Fact]
    public void AFailedBuildLeavesTheAppAsItWasAndReportsTheDiagnostics()
    {
        var failing = true;
        var (host, probe, reloader, _, restarts) = Open(_ => failing ? Broken("OUI0021", "Unknown binding 'Nme'.") : Ok());
        using (host)
        {
            probe.Count = 3;
            File.WriteAllText(Src("Probe.html"), "<div id=\"outer\">{Nme}</div>");
            Reload(host, reloader, Src("Probe.html"));

            var failed = reloader.Last!;
            Assert.Equal(ReloadKind.Failed, failed.Kind);
            Assert.Equal("OUI0021", Assert.Single(failed.Diagnostics).Id);
            Assert.Empty(restarts);
            Assert.False(host.IsClosed);
            Assert.Equal(3, probe.Count);

            // The fix is saved: the template change that was never applied is still outstanding, so even a stylesheet-only save restarts.
            failing = false;
            File.WriteAllText(Src("Probe.css"), "#outer { padding: 1px; }");
            Reload(host, reloader, Src("Probe.css"));
            Assert.Single(restarts);
            Assert.Equal(2, reloader.Generation);
        }
    }

    [Fact]
    public void DotnetBuildOutputBecomesDiagnostics()
    {
        const string output = """
            /w/Notes/NotesApp.css(12,9): error OUI0101: CSS property 'frobnicate' is not supported [/w/Notes/Notes.csproj]
            /w/Notes/NotesApp.css(12,9): error OUI0101: CSS property 'frobnicate' is not supported [/w/Notes/Notes.csproj]
            /w/Notes/Program.cs(3,1): warning CS8618: Non-nullable property 'X' [/w/Notes/Notes.csproj]
            MSBUILD : error MSB1009: Project file does not exist.
            Build FAILED.
            """;
        var list = DotnetBuild.Parse(output);
        Assert.Equal(3, list.Count);
        Assert.Equal(("OUI0101", "/w/Notes/NotesApp.css", 12, 9), (list[0].Id, list[0].File, list[0].Line, list[0].Column));
        Assert.Equal("warning", list[1].Severity);
        Assert.Equal("MSB1009", list[2].Id);
        Assert.Null(list[2].File);
    }

    [Fact]
    public void TheGeneratedStylesheetLiteralIsReadBackExactly()
    {
        var css = ".a[data-oui-1]{content:\"x\\y\";}\n.b{color:red}\t\u2028";
        var literal = css.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal).Replace("\u2028", "\\u2028", StringComparison.Ordinal);
        Assert.Equal(css, GeneratedStyles.Unescape(literal));
        Assert.Null(GeneratedStyles.Unescape("bad\\q"));
        Assert.Null(GeneratedStyles.Unescape("cut\\u12"));
    }

    [Fact]
    public void TheReloadVerbWaitsForTheNextReloadAndReportsHowItEnded()
    {
        var (host, _, reloader, _, _) = Open(_ => Broken("OUI0021", "Unknown binding 'Nme'."), listen: true);
        using (host)
        {
            File.WriteAllText(Src("Probe.html"), "<div>{Nme}</div>");
            var started = false;
            HarnessTests.Drive(host, null, async s =>
            {
                var before = (await s.Call("reload")).Json;
                Assert.True(before.GetProperty("enabled").GetBoolean());
                Assert.Equal(0, before.GetProperty("generation").GetInt32());
                Assert.Equal(JsonValueKind.Null, before.GetProperty("last").ValueKind);
                Assert.True((await s.Call("reload", """{"wait":true,"timeoutMs":50}""")).IsError);

                reloader.Changed(Src("Probe.html"));
                started = true;
                // since 0: the build may finish before this call reaches the app (a busy host), and "the next reload" is then the one already done.
                _ = Task.Run(reloader.RunPending);
                var waited = await s.Call("reload", """{"wait":true,"since":0,"timeoutMs":20000}""");
                Assert.False(waited.IsError, waited.Json.ToString());
                var last = waited.Json.GetProperty("last");
                Assert.Equal("failed", last.GetProperty("result").GetString());
                Assert.Equal("OUI0021", last.GetProperty("diagnostics")[0].GetProperty("id").GetString());
                Assert.Equal(3, last.GetProperty("diagnostics")[0].GetProperty("line").GetInt32());
                Assert.Equal("Probe.html", last.GetProperty("files")[0].GetString());
                return 0;
            });
            Assert.True(started);
        }
    }

    [Fact]
    public void ReloadSaysItIsOffWhenNoReloaderRuns()
    {
        using var host = _harness.Start();
        HarnessTests.Drive(host, null, async s =>
        {
            var state = (await s.Call("reload")).Json;
            Assert.False(state.GetProperty("enabled").GetBoolean());
            Assert.True((await s.Call("reload", """{"wait":true}""")).IsError);
            return 0;
        });
    }
}
#endif
