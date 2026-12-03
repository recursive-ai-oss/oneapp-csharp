using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;
using OneApp.Cli;
using OneApp.Cli.Packaging;

namespace OneApp.Cli.Tests;

public sealed class MsixTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-msix-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static readonly MsixManifest Sample = new("org.example.Demo", "CN=Example", "1.2.3.0", "x64", "Demo & Co", "Example", "A demo", "demo.exe", "Assets/Logo.png");

    private string Make(out byte[] big)
    {
        big = new byte[150_000];
        new Random(7).NextBytes(big);
        var exe = Path.Combine(_dir, "demo.exe");
        File.WriteAllBytes(exe, big);
        var other = Path.Combine(_dir, "data file.txt");
        File.WriteAllText(other, "hello");
        var file = Path.Combine(_dir, "demo.msix");
        MsixPackage.Write(file, Sample, [("demo.exe", exe), ("data/data file.txt", other)], [1, 2, 3], new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc));
        return file;
    }

    [Fact]
    public void PackageIsAZipWithTheManifestBlockMapAndContentTypes()
    {
        var file = Make(out var big);
        using var zip = ZipFile.OpenRead(file);
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("AppxManifest.xml", names);
        Assert.Contains("AppxBlockMap.xml", names);
        Assert.Contains("[Content_Types].xml", names);
        Assert.Contains("data/data%20file.txt", names);
        Assert.Contains("Assets/Logo.png", names);

        using var exe = zip.GetEntry("demo.exe")!.Open();
        var read = new MemoryStream();
        exe.CopyTo(read);
        Assert.Equal(big, read.ToArray());

        var manifest = XDocument.Load(zip.GetEntry("AppxManifest.xml")!.Open());
        XNamespace ns = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
        var identity = manifest.Root!.Element(ns + "Identity")!;
        Assert.Equal("org.example.Demo", (string?)identity.Attribute("Name"));
        Assert.Equal("CN=Example", (string?)identity.Attribute("Publisher"));
        Assert.Equal("demo.exe", (string?)manifest.Descendants(ns + "Application").Single().Attribute("Executable"));
        XNamespace uap = "http://schemas.microsoft.com/appx/manifest/uap/windows10";
        Assert.Equal("Demo & Co", (string?)manifest.Descendants(uap + "VisualElements").Single().Attribute("DisplayName"));
    }

    [Fact]
    public void BlockMapHasASha256PerSixtyFourKibAndTheHeaderSize()
    {
        var file = Make(out var big);
        using var zip = ZipFile.OpenRead(file);
        XNamespace ns = "http://schemas.microsoft.com/appx/2010/blockmap";
        var map = XDocument.Load(zip.GetEntry("AppxBlockMap.xml")!.Open());
        var entry = map.Descendants(ns + "File").Single(f => (string?)f.Attribute("Name") == "demo.exe");
        Assert.Equal(big.Length, (int)entry.Attribute("Size")!);
        Assert.Equal(30 + "demo.exe".Length, (int)entry.Attribute("LfhSize")!);
        var hashes = entry.Elements(ns + "Block").Select(b => (string)b.Attribute("Hash")!).ToList();
        Assert.Equal(3, hashes.Count);
        Assert.Equal(Convert.ToBase64String(SHA256.HashData(big.AsSpan(0, 65536))), hashes[0]);
        Assert.Equal(Convert.ToBase64String(SHA256.HashData(big.AsSpan(131072))), hashes[2]);

        // The name in the map is the plain Windows path, not the zip's percent-encoded one.
        Assert.Contains(map.Descendants(ns + "File"), f => (string?)f.Attribute("Name") == "data\\data file.txt");
    }

    [Theory]
    [InlineData("1", "1.0.0.0")]
    [InlineData("1.2.3", "1.2.3.0")]
    [InlineData("1.2.3-preview.4", "1.2.3.0")]
    public void VersionsBecomeFourNumbers(string given, string expected) => Assert.Equal(expected, MsixPackage.FourPartVersion(given));

    [Theory]
    [InlineData("1.x")]
    [InlineData("70000.1")]
    [InlineData("1.2.3.4.5")]
    public void BadVersionsAreRefused(string given) => Assert.Equal("bad_version", Assert.Throws<CliException>(() => MsixPackage.FourPartVersion(given)).Code);

    [Theory]
    [InlineData("ab")]
    [InlineData("has space")]
    [InlineData(".leading")]
    public void BadIdentityNamesAreRefused(string name) => Assert.Equal("bad_identity", Assert.Throws<CliException>(() => MsixPackage.CheckIdentityName(name)).Code);

    [Fact]
    public void TheInstallScriptShutsTheRunningAppDownSoAnUpgradeCanProceed()
    {
        var script = WindowsInstaller.InstallScript(@"C:\Users\a b\it's\app_1.0.0.0_x64.msix", "org.example.Demo");
        Assert.Contains("-ForceApplicationShutdown", script, StringComparison.Ordinal);
        Assert.Contains("-ForceUpdateFromAnyVersion", script, StringComparison.Ordinal);
        Assert.Contains(@"-Path 'C:\Users\a b\it''s\app_1.0.0.0_x64.msix'", script, StringComparison.Ordinal);
        Assert.EndsWith("(Get-AppxPackage -Name 'org.example.Demo' | Select-Object -First 1).PackageFullName", script, StringComparison.Ordinal);
    }
}
