using System.Runtime.CompilerServices;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The examples in the README files are the code in the tests, so they stay compiling and true.</summary>
public sealed class ReadmeTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Where())!, "..", ".."));

    private static string Where([CallerFilePath] string path = "") => path;

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root, .. parts])).ReplaceLineEndings("\n");

    private static string Snippet()
    {
        string text = Read("tests", "OneApp.Tests", "ReadmeProgram.cs");
        int a = text.IndexOf("// snippet:begin", StringComparison.Ordinal) + "// snippet:begin".Length;
        int b = text.IndexOf("// snippet:end", a, StringComparison.Ordinal);
        return string.Join("\n", text[a..b].Trim('\n').Split('\n').Select(l => l.Length >= 8 ? l[8..] : l.Trim()));
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("src/OneApp/PACKAGE.md")]
    public void TheMinimalAppIsTheTestedCode(string file)
    {
        string doc = Read(file.Split('/'));
        Assert.Contains(Read("tests", "OneApp.Tests", "Components", "Counter.html").Trim(), doc, StringComparison.Ordinal);
        Assert.Contains(Read("tests", "OneApp.Tests", "Components", "Counter.cs").Replace("namespace OneApp.Tests;\n\n", "").Trim(), doc, StringComparison.Ordinal);
        Assert.Contains("using OneApp;\n\n" + Snippet(), doc, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMinimalAppRunsAndCounts()
    {
        using var host = AppHost.Create(new AppOptions(new Counter()) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300 });
        host.Step(0);
        Assert.Equal("Clicked 0 times", host.TextOf("add"));
        var b = host.BoundsOf("add")!.Value;
        host.Platform.Injector.PointerMove(host.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, true);
        host.Platform.Injector.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
        Assert.Equal("Clicked 1 times", host.TextOf("add"));
    }

    [Theory]
    [InlineData("PACKAGE.md", "src/OneApp/PACKAGE.md")]
    [InlineData("PACKAGE.md", "src/OneApp.Kit/PACKAGE.md")]
    [InlineData("PACKAGE.md", "src/OneApp.Browser/PACKAGE.md")]
    [InlineData("PACKAGE.md", "src/OneApp.Cli/PACKAGE.md")]
    public void PackageReadmesHaveAbsoluteLinksOnly(string unused, string file)
    {
        Assert.NotNull(unused);
        Assert.DoesNotMatch(@"\]\((?!https?://|#)", Read(file.Split('/')));
    }

    [Fact]
    public void TheBrowserExampleIsTheDocumentedOne()
    {
        string browser = Read("docs", "browser.md");
        string define = browser[browser.IndexOf("BrowserApp.Define(", StringComparison.Ordinal)..browser.IndexOf("```", browser.IndexOf("BrowserApp.Define(", StringComparison.Ordinal), StringComparison.Ordinal)].Trim();
        Assert.Contains(define, Read("src", "OneApp.Browser", "PACKAGE.md"), StringComparison.Ordinal);
    }
}
