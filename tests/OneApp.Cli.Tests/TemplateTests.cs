using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Xml.Linq;

namespace OneApp.Cli.Tests;

/// <summary>Checks the files of the <c>dotnet new</c> template without generating an app: the version it defaults to, and that it references only our packages.</summary>
public sealed class TemplateTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static string Content(string file) => Path.Combine(Root, "src", "OneApp.Templates", "content", "MyApp", file);

    [Fact]
    public void EveryProjectFileOfTheTemplateAndTheRepoIsWellFormedXml()
    {
        // A comment holding "--" (a command-line option written out, say) is not XML, and MSBuild refuses the whole project.
        var files = Directory.EnumerateFiles(Path.Combine(Root, "src", "OneApp.Templates", "content"), "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, "samples"), "*.csproj", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Root, "Directory.*", SearchOption.TopDirectoryOnly));
        foreach (var file in files)
        {
            var ex = Record.Exception(() => XDocument.Load(file));
            Assert.True(ex is null, file + ": " + ex?.Message);
        }

        // The same comment, written with a path that holds "--", is what the test shows is refused.
        Assert.ThrowsAny<System.Xml.XmlException>(() => XDocument.Parse("<Project><!-- run it in /tmp/a--b --></Project>"));
    }

    [Fact]
    public void DefaultVersionIsTheVersionBeingBuilt()
    {
        var props = XDocument.Load(Path.Combine(Root, "Directory.Build.props"));
        var version = props.Descendants("Version").Single().Value;
        using var template = JsonDocument.Parse(File.ReadAllText(Content(".template.config/template.json")));
        var symbol = template.RootElement.GetProperty("symbols").GetProperty("oneappVersion");

        Assert.Equal(version, symbol.GetProperty("defaultValue").GetString());
        // Every place the project and the tool manifest name the version carries the placeholder the symbol replaces.
        var placeholder = symbol.GetProperty("replaces").GetString()!;
        Assert.Equal(2, File.ReadAllText(Content("MyApp.csproj")).Split(placeholder).Length - 1);
        Assert.Contains(placeholder, File.ReadAllText(Content(".config/dotnet-tools.json")));
    }

    [Fact]
    public void AppReferencesOnlyRecursiveAiPackages()
    {
        var project = XDocument.Load(Content("MyApp.csproj"));
        var packages = project.Descendants("PackageReference").Select(e => (string)e.Attribute("Include")!).ToList();

        Assert.Contains("RecursiveAI.OneApp", packages);
        Assert.Contains("RecursiveAI.OneApp.Kit", packages);
        // The markup build comes with OneUI transitively; the app does not name it.
        Assert.DoesNotContain("RecursiveAI.OneUI", packages);
        Assert.All(packages, p => Assert.StartsWith("RecursiveAI.", p, StringComparison.Ordinal));
        Assert.Empty(project.Descendants("ProjectReference"));
    }

    [Fact]
    public void IconIsSquareAndLargeEnoughForAnAndroidLauncher()
    {
        // PNG: 8-byte signature, then the IHDR chunk (length, type, width, height as big-endian 32-bit integers).
        var png = File.ReadAllBytes(Content("icon.png"));
        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));

        Assert.Equal(width, height);
        Assert.True(width >= 432, "the icon is " + width + " px; oneapp package --format apk warns below 432");
    }

    [Fact]
    public void PageStyleKeepsClearOfTheSystemBars()
    {
        var css = File.ReadAllText(Content("MainPage.css"));

        foreach (var side in new[] { "top", "right", "bottom", "left" })
        {
            Assert.Contains("env(safe-area-inset-" + side + ", 0px)", css, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ApplicationIdIsReplacedEverywhereItAppears()
    {
        using var template = JsonDocument.Parse(File.ReadAllText(Content(".template.config/template.json")));
        var id = template.RootElement.GetProperty("symbols").GetProperty("appId").GetProperty("replaces").GetString()!;

        Assert.Contains(id, File.ReadAllText(Content("MyApp.csproj")));
        Assert.Contains(id, File.ReadAllText(Content("Program.cs")));
    }

    [Fact]
    public void BrowserProjectReferencesOnlyOurPackagesAndIsLeftOutUnlessAsked()
    {
        var project = XDocument.Load(Content("MyApp.Browser/MyApp.Browser.csproj"));
        var packages = project.Descendants("PackageReference").Select(e => (string)e.Attribute("Include")!).ToList();

        Assert.Contains("RecursiveAI.OneApp.Browser", packages);
        Assert.All(packages, p => Assert.StartsWith("RecursiveAI.", p, StringComparison.Ordinal));
        Assert.Equal("Microsoft.NET.Sdk.WebAssembly", (string)project.Root!.Attribute("Sdk")!);
        Assert.Equal("false", project.Descendants("WasmFingerprintAssets").Single().Value);
        Assert.Empty(project.Descendants("ProjectReference"));
        using var template = JsonDocument.Parse(File.ReadAllText(Content(".template.config/template.json")));
        Assert.Equal("bool", template.RootElement.GetProperty("symbols").GetProperty("browser").GetProperty("datatype").GetString());
        // The folder is excluded when the option is off, and the desktop project keeps out of it when it is on.
        Assert.Contains("MyApp.Browser/**", template.RootElement.GetProperty("sources")[0].GetProperty("modifiers")[0].GetProperty("exclude")[0].GetString(), StringComparison.Ordinal);
        Assert.Contains("MyApp.Browser/**", File.ReadAllText(Content("MyApp.csproj")), StringComparison.Ordinal);
        // Both projects name the version placeholder the symbol replaces.
        Assert.Contains("0.0.0-oneapp", File.ReadAllText(Content("MyApp.Browser/MyApp.Browser.csproj")), StringComparison.Ordinal);
    }

    [Fact]
    public void GitIgnoreLeavesOutWhatPackagingWrites()
    {
        var lines = File.ReadAllLines(Content(".gitignore")).Select(l => l.Trim()).ToList();

        foreach (var entry in new[] { "bin/", "obj/", "dist/", "*.apk", "*.aab", "*.ipa", "*.msix", "*.AppImage", "*.deb", "*.dmg" })
        {
            Assert.Contains(entry, lines);
        }
    }
}
