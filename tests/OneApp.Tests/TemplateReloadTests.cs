#if ONEAPP_HARNESS
using System.Diagnostics;
using System.Reflection;
using OneApp.HotReload;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>Hot reload on the app a person gets from <c>dotnet new oneapp</c>: the real build, the real generated stylesheet, a CSS save.</summary>
public sealed class TemplateReloadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "oneapp-tpl-" + Guid.NewGuid().ToString("N")[..8]);

    private string? _savedSources;
    private bool _setSources;

    public void Dispose()
    {
        if (_setSources)
        {
            Environment.SetEnvironmentVariable("RestoreAdditionalProjectSources", _savedSources);
        }

        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static string PackageCache() =>
        Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } set
            ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

    // The template's files as they are, with the package references pointed at this checkout's projects so the test runs the code under test.
    private string CreateApp()
    {
        var content = Path.Combine(RepoRoot(), "src", "OneApp.Templates", "content", "MyApp");
        var app = Path.Combine(_root, "MyApp");
        Directory.CreateDirectory(app);
        foreach (var f in new[] { "Greeter.cs", "MainPage.cs", "MainPage.css", "MainPage.html", "Program.cs", "icon.png" })
        {
            File.Copy(Path.Combine(content, f), Path.Combine(app, f));
        }

        var project = File.ReadAllText(Path.Combine(content, "MyApp.csproj"));
        var src = Path.Combine(RepoRoot(), "src");
        project = project
            .Replace("<PackageReference Include=\"RecursiveAI.OneApp\" Version=\"0.0.0-oneapp\" />", "<ProjectReference Include=\"" + Path.Combine(src, "OneApp", "OneApp.csproj") + "\" />", StringComparison.Ordinal)
            .Replace("<PackageReference Include=\"RecursiveAI.OneApp.Kit\" Version=\"0.0.0-oneapp\" />", "<ProjectReference Include=\"" + Path.Combine(src, "OneApp.Kit", "OneApp.Kit.csproj") + "\" />", StringComparison.Ordinal)
            .Replace("<PublishAot>true</PublishAot>", "<PublishAot>false</PublishAot>", StringComparison.Ordinal)
            .Replace("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>", "", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(app, "MyApp.csproj"), project);
        // A project that is not the repo's own restores from the default sources; the repo's central versions would not apply.
        File.WriteAllText(Path.Combine(_root, "Directory.Build.props"), "<Project />");
        // The packages this checkout is pinned to may be previews that only a local feed or the machine's package cache has. That cache already holds every
        // package the test project restored, so the app restores from it and from nuget.org for anything else, whatever feed this run was set up with.
        // It also restores from the extra sources this test project was built with (recorded in its assembly metadata), then from
        // ONEAPP_TEST_RESTORE_SOURCES if set (paths separated by semicolons), which adds to them.
        var built = typeof(TemplateReloadTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "RestoreSources")?.Value ?? "";
        var sources = (built + ";" + (Environment.GetEnvironmentVariable("ONEAPP_TEST_RESTORE_SOURCES") ?? ""))
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(path => path.Contains("://", StringComparison.Ordinal) ? path : Path.GetFullPath(path))
            .Distinct()
            .ToList();
        var extra = string.Concat(sources.Select((path, i) => "<add key=\"extra" + i + "\" value=\"" + System.Security.SecurityElement.Escape(path) + "\" />"));
        // The app's project references (this checkout's OneApp and Kit) are restored on their own, from the folder they sit in rather than the app's, so
        // the app's NuGet.Config does not reach them; the extra sources go to every project in the build as a property instead.
        _savedSources = Environment.GetEnvironmentVariable("RestoreAdditionalProjectSources");
        _setSources = true;
        Environment.SetEnvironmentVariable("RestoreAdditionalProjectSources", string.Join(';', sources.Concat((_savedSources ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))));
        File.WriteAllText(
            Path.Combine(_root, "NuGet.Config"),
            "<configuration><packageSources><clear />" + (Directory.Exists(PackageCache()) ? "<add key=\"cache\" value=\"" + PackageCache() + "\" />" : "") + extra + "<add key=\"nuget.org\" value=\"https://api.nuget.org/v3/index.json\" /></packageSources></configuration>");
        return Path.Combine(app, "MyApp.csproj");
    }

    [Fact]
    public async Task ACssSaveOnTheTemplateAppIsAppliedAndRestylesThePage()
    {
        var project = CreateApp();
        var work = Path.Combine(_root, "work");
        var build = new DotnetBuild();
        var first = build.Run(project, "Debug", Path.Combine(work, "first") + Path.DirectorySeparatorChar, Path.Combine(work, "gen0"));
        Assert.True(first.Succeeded, first.Output);

        var asm = Assembly.LoadFrom(Path.Combine(work, "first", "MyApp.dll"));
        // Program.cs does this with plain code; the test loads the assembly, so it sets the page's Greeter parameter the same way.
        var pageType = asm.GetType("MyApp.MainPage")!;
        var page = (OneUI.Components.Component)Activator.CreateInstance(pageType)!;
        pageType.GetProperty("Greeter")!.SetValue(page, Activator.CreateInstance(asm.GetType("MyApp.Greeter")!));
        using var host = AppHost.Create(new AppOptions(page)
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 480,
            Height = 360,
        });
        host.Step(0);
        var before = host.BoundsOf("count")!.Value;

        var css = Path.Combine(Path.GetDirectoryName(project)!, "MainPage.css");
        var reloader = new HotReloader(
            host,
            new ReloadConfig { Project = project, AssemblyName = "MyApp", WorkRoot = Path.Combine(work, "reload"), Debounce = TimeSpan.FromHours(1) },
            build,
            (_, _) => true,
            watch: false);
        host.UseReloader(reloader);
        File.WriteAllText(css, File.ReadAllText(css).Replace("calc(24px +", "calc(60px +", StringComparison.Ordinal));
        reloader.Changed(css);
        var task = Task.Run(reloader.RunPending, TestContext.Current.CancellationToken);
        var clock = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            host.Step(5);
            Assert.True(clock.Elapsed < TimeSpan.FromMinutes(3), "the reload did not finish");
        }

        await task;
        host.Step(0);

        var last = reloader.Last!;
        Assert.True(last.Kind == ReloadKind.Applied, last.Kind + ": " + last.Summary);
        Assert.Single(last.Sheets);
        var after = host.BoundsOf("count")!.Value;
        // 24 px of page padding became 60: the card, and the button in it, moved right by the difference, and down by at least that
        // (the card is narrower now, so its description wraps onto a second line).
        Assert.Equal(before.X + 36, after.X, 0.5);
        Assert.True(after.Y >= before.Y + 36, $"before {before} after {after}");
    }
}
#endif
