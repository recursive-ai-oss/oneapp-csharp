using System.IO.Compression;
using OneApp.Cli;
using OneApp.Cli.Android;

namespace OneApp.Cli.Tests;

/// <summary>Files a project marks as assets reach the packages: the published list is read safely and an Android package carries the files and the list the platform layer unpacks from.</summary>
public sealed class AppAssetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-assets-" + Guid.NewGuid().ToString("N")[..8]);

    public AppAssetTests() => Directory.CreateDirectory(Path.Combine(_dir, "img"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private void Publish(params string[] names)
    {
        foreach (var n in names.Where(n => !n.Contains("..", StringComparison.Ordinal)))
        {
            var path = Path.Combine(_dir, n);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, n);
        }

        File.WriteAllLines(Path.Combine(_dir, "oneapp-assets.txt"), names);
    }

    [Fact]
    public void AnEmptyPublishHasNoAssets() => Assert.Empty(AppAssetList.Read(_dir));

    [Fact]
    public void TheListGivesNamesAndFiles()
    {
        Publish("img/logo.png", "data/a.txt");
        var assets = AppAssetList.Read(_dir);
        Assert.Equal(["img/logo.png", "data/a.txt"], assets.Select(a => a.Name));
        Assert.All(assets, a => Assert.True(File.Exists(a.File)));
    }

    [Theory]
    [InlineData("../outside.png")]
    [InlineData("/etc/passwd")]
    [InlineData("img//x.png")]
    public void ANameThatLeavesTheFolderIsRefused(string name)
    {
        Publish();
        File.WriteAllLines(Path.Combine(_dir, "oneapp-assets.txt"), [name]);
        Assert.Equal("bad_asset", Assert.Throws<CliException>(() => AppAssetList.Read(_dir)).Code);
    }

    [Fact]
    public void ANamedFileThatIsMissingIsRefused()
    {
        Publish();
        File.WriteAllLines(Path.Combine(_dir, "oneapp-assets.txt"), ["img/gone.png"]);
        Assert.Equal("asset_missing", Assert.Throws<CliException>(() => AppAssetList.Read(_dir)).Code);
    }

    [Fact]
    public void AnAndroidPackageGetsTheFilesAndTheContentList()
    {
        Publish("img/logo.png", "img/bg.png");
        var logged = new List<string>();
        var assets = AndroidPackager.AppAssets(_dir, logged.Add);
        Assert.Equal(["img/logo.png", "img/bg.png", "oneplatform-content.txt"], assets.Select(a => a.Name));
        Assert.Equal("img/logo.png\nimg/bg.png\n", File.ReadAllText(assets[^1].File));
        Assert.Single(logged);
    }

    [Fact]
    public void TheBundleCarriesAssetsUnderBaseAssets()
    {
        Publish("img/logo.png");
        var assets = AndroidPackager.AppAssets(_dir, _ => { });
        var module = Path.Combine(_dir, "module.zip");
        using (var zip = ZipFile.Open(module, ZipArchiveMode.Create))
        {
            using var s = zip.CreateEntry("AndroidManifest.xml").Open();
            s.Write("x"u8);
        }

        var dex = Path.Combine(_dir, "classes.dex");
        File.WriteAllBytes(dex, [1]);
        var lib = Path.Combine(_dir, "lib.so");
        File.WriteAllBytes(lib, [2]);
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Test", rsa, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var output = Path.Combine(_dir, "app.aab");
        BundleWriter.Write(module, dex, [("arm64-v8a", lib)], "app", output, cert, assets);
        using var read = ZipFile.OpenRead(output);
        var names = read.Entries.Select(e => e.FullName).ToHashSet();
        Assert.Contains("base/assets/img/logo.png", names);
        Assert.Contains("base/assets/oneplatform-content.txt", names);
    }
}
