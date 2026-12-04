using System.IO.Compression;
using System.Text;
using OneApp.Cli;
using OneApp.Cli.Packaging;

namespace OneApp.Cli.Tests;

/// <summary>The defects fixed in the installer pass: finding dotnet, publisher quoting, deb changelog and tracing library, AppImage entry rewriting.</summary>
public sealed class InstallPolishTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-polish-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // ---- finding dotnet ----

    [Fact]
    public void DotnetIsFoundInDotnetRootWhenPathHasNone()
    {
        var found = DotnetHost.Find(k => k == "DOTNET_ROOT" ? "/opt/sdk" : null, "/usr/bin", "/nowhere/shared/Microsoft.NETCore.App/10.0.0/", p => p == Path.Combine("/opt/sdk", "dotnet"), windows: false);
        Assert.Equal(Path.Combine("/opt/sdk", "dotnet"), found);
    }

    [Fact]
    public void DotnetIsFoundBesideTheRuntimeThisToolRunsOn()
    {
        // The lookup makes the runtime folder absolute, which on Windows adds a drive letter, so the expected root is made absolute the same way.
        var root = Path.GetFullPath("/srv/net");
        var runtime = Path.Combine(root, "shared", "Microsoft.NETCore.App", "10.0.0") + Path.DirectorySeparatorChar;
        var found = DotnetHost.Find(_ => null, "/usr/bin", runtime, p => p == Path.Combine(root, "dotnet"), windows: false);
        Assert.Equal(Path.Combine(root, "dotnet"), found);
    }

    [Fact]
    public void DotnetIsFoundInTheHomeInstallFolder()
    {
        var found = DotnetHost.Find(k => k == "HOME" ? "/users/someone" : null, "", "", p => p == Path.Combine("/users/someone", ".dotnet", "dotnet"), windows: false);
        Assert.EndsWith(Path.Combine(".dotnet", "dotnet"), found, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingDotnetSaysWhatToDo()
    {
        var ex = Assert.Throws<CliException>(() => DotnetHost.Find(k => k == "HOME" ? "/users/someone" : null, "/usr/bin", "/x/shared/Microsoft.NETCore.App/10.0.0/", _ => false, windows: false));
        Assert.Equal("dotnet_missing", ex.Code);
        Assert.Contains("DOTNET_ROOT", ex.Message, StringComparison.Ordinal);
        Assert.Contains("/usr/bin", ex.Message, StringComparison.Ordinal);
    }

    // ---- publisher quoting ----

    [Theory]
    [InlineData("CN=Recursive AI, LLC", "CN=\"Recursive AI, LLC\"")]
    [InlineData("CN=Recursive AI, LLC, O=Recursive AI, LLC, L=Austin, S=Texas, C=US", "CN=\"Recursive AI, LLC\", O=\"Recursive AI, LLC\", L=Austin, S=Texas, C=US")]
    [InlineData("CN=Example", "CN=Example")]
    [InlineData("CN=\"Recursive AI, LLC\", O=X", "CN=\"Recursive AI, LLC\", O=X")]
    public void ThePublisherAShellStrippedQuotesFromIsPutBack(string given, string expected) =>
        Assert.Equal(expected, Packager.RepairPublisher(given));

    [Fact]
    public void ARepairedPublisherReadsAsTheSameNameAsTheCertificateSubject()
    {
        var subject = new System.Security.Cryptography.X509Certificates.X500DistinguishedName("CN=\"Recursive AI, LLC\", O=\"Recursive AI, LLC\"");
        MsixSigner.CheckPublisher(subject, Packager.RepairPublisher("CN=Recursive AI, LLC, O=Recursive AI, LLC"));
    }

    [Theory]
    [InlineData("CN=Recursive", true)]
    [InlineData("CN=Recursive AI Test, LLC", true)]
    [InlineData("CN=Other", false)]
    [InlineData("CN=Recursive AI Test, LLC, O=Recursive AI Test, LLC", false)]
    public void APublisherCutShortByAShellIsTheCertificatesSubject(string given, bool cutShort) =>
        Assert.Equal(cutShort, Packager.IsCutShort(given, "CN=\"Recursive AI Test, LLC\", O=\"Recursive AI Test, LLC\""));

    [Fact]
    public async Task WordsLeftOverFromASplitArgumentAreAnErrorThatSaysWhy()
    {
        var ex = await Assert.ThrowsAsync<CliException>(() => Packager.PackageAsync(new CliArgs(["package", "app", "--format", "msix", "--publisher", "CN=Recursive", "AI", "Test,"])));
        Assert.Equal("stray_arguments", ex.Code);
        Assert.Contains("OneAppPublisher", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Recursive AI, LLC <oss@example.org>", "\"Recursive AI, LLC\" <oss@example.org>")]
    [InlineData("Someone <someone@example.org>", "Someone <someone@example.org>")]
    [InlineData("\"Recursive AI, LLC\" <oss@example.org>", "\"Recursive AI, LLC\" <oss@example.org>")]
    [InlineData("J. Smith <j@example.org>", "\"J. Smith\" <j@example.org>")]
    public void AMaintainerNameWithACommaIsQuoted(string given, string expected) =>
        Assert.Equal(expected, DebPackage.QuoteContact(given));

    [Fact]
    public void ATempFolderWithASpaceIsNamedAsTheCauseOfAMissingLinker()
    {
        // The failure is MSBuild's script runner on Linux and macOS; Windows runs the same publish without it, so it gets no hint.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The temp-folder hint applies to Linux and macOS only.");
        var old = Environment.GetEnvironmentVariable("TMPDIR");
        try
        {
            Environment.SetEnvironmentVariable("TMPDIR", "/tmp/a folder/");
            Assert.Contains("TMPDIR", Installer.TempSpaceHint(), StringComparison.Ordinal);
            Environment.SetEnvironmentVariable("TMPDIR", "/tmp/nospace/");
            Assert.Equal("", Installer.TempSpaceHint());
        }
        finally
        {
            Environment.SetEnvironmentVariable("TMPDIR", old);
        }
    }

    // ---- deb ----

    [Fact]
    public void DebChangelogIsInDebianFormat()
    {
        var text = Packager.Changelog("demo-app", "1.2.3", "Someone <someone@example.org>", 1_700_000_000);
        Assert.StartsWith("demo-app (1.2.3) unstable; urgency=medium\n\n  * Release 1.2.3.\n\n -- Someone <someone@example.org>  Tue, 14 Nov 2023 22:13:20 +0000\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void CopyrightIsMachineReadableWithALicenseParagraph()
    {
        var p = new Dictionary<string, string> { ["OneAppLicense"] = "MIT", ["OneAppHomepage"] = "https://example.org" };
        var text = Packager.Copyright(p, "Demo", "demo-app", "Someone <someone@example.org>", 1_700_000_000);
        Assert.StartsWith("Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/\n", text, StringComparison.Ordinal);
        Assert.Contains("\nFiles: *\nCopyright: 2023 Someone <someone@example.org>\nLicense: MIT\n", text, StringComparison.Ordinal);
        Assert.Contains("\n\nLicense: MIT\n ", text, StringComparison.Ordinal);
    }

    [Fact]
    public void GzipOfTheChangelogRoundTripsAndIsReproducible()
    {
        var data = Encoding.UTF8.GetBytes("text\n");
        var a = Packager.Gzip(data);
        Assert.Equal(a, Packager.Gzip(data));
        using var gz = new GZipStream(new MemoryStream(a), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        gz.CopyTo(ms);
        Assert.Equal(data, ms.ToArray());
    }

    [Fact]
    public void TheTraceProviderIsLeftOutSoNoLttngDependencyIsRecorded()
    {
        var sub = Directory.CreateDirectory(Path.Combine(_dir, "stage", "sub")).FullName;
        File.WriteAllText(Path.Combine(sub, "libcoreclrtraceptprovider.so"), "x");
        File.WriteAllText(Path.Combine(_dir, "stage", "app.dll"), "x");
        Packager.DropRuntimeTracing(Path.Combine(_dir, "stage"));
        Assert.False(File.Exists(Path.Combine(sub, "libcoreclrtraceptprovider.so")));
        Assert.True(File.Exists(Path.Combine(_dir, "stage", "app.dll")));
    }

    // ---- AppImage integration ----

    [Fact]
    public void TheInstalledEntryRunsTheInstalledFileAndRecordsIt()
    {
        var original = "[Desktop Entry]\nType=Application\nName=Demo\nExec=demo %U\nTryExec=demo\nIcon=org.example.Demo\nX-AppImage-Version=1.2.3\n";
        var entry = DesktopFile.Parse(original);
        Assert.Equal("1.2.3", entry.Get("X-AppImage-Version"));
        var text = entry.Rewrite("/users/u/Applications/Demo.AppImage %U", "/users/u/Applications/Demo.AppImage");
        Assert.Contains("Exec=/users/u/Applications/Demo.AppImage %U\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("TryExec", text, StringComparison.Ordinal);
        Assert.Equal("/users/u/Applications/Demo.AppImage", DesktopFile.Parse(text).Get(AppImageInstaller.InstalledKey));
        Assert.Equal("Demo", DesktopFile.Parse(text).Get("Name"));
        // Installing again over the result keeps one Exec and one record.
        var again = DesktopFile.Parse(text).Rewrite("/b %U", "/b");
        Assert.Single(again.Split('\n'), l => l.StartsWith("Exec=", StringComparison.Ordinal));
        Assert.Single(again.Split('\n'), l => l.StartsWith(AppImageInstaller.InstalledKey, StringComparison.Ordinal));
    }
}
