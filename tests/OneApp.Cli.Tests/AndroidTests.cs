using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using OneApp.Cli;
using OneApp.Cli.Android;

namespace OneApp.Cli.Tests;

public sealed class AndroidTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-android-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("1.2.3", 10203)]
    [InlineData("0.0.1", 1)]
    [InlineData("2.10.0-beta.1", 21000)]
    public void TheVersionCodeGrowsWithTheVersion(string version, int code) =>
        Assert.Equal(code, AndroidPackager.VersionCode(null, version));

    [Fact]
    public void AnExplicitVersionCodeWinsAndABadOneIsRefused()
    {
        Assert.Equal(77, AndroidPackager.VersionCode("77", "1.0.0"));
        Assert.Equal("bad_version_code", Assert.Throws<CliException>(() => AndroidPackager.VersionCode("x1", "1.0.0")).Code);
    }

    [Fact]
    public void TheTargetSdkDefaultsBelowEdgeToEdgeAndAcceptsALevel()
    {
        Assert.Equal(AndroidPackager.DefaultTargetSdk, AndroidPackager.TargetSdk(null));
        Assert.Equal(36, AndroidPackager.TargetSdk("36"));
        Assert.Equal("bad_target_sdk", Assert.Throws<CliException>(() => AndroidPackager.TargetSdk("12")).Code);
    }

    [Fact]
    public void TheManifestNamesTheLibraryAndAsksOnlyForWhatTheAppDoes()
    {
        var release = AndroidPackager.Manifest("org.example.notes", "Notes & Co", "Notes", debuggable: false, internet: false, ["android.permission.POST_NOTIFICATIONS"], "unspecified", icon: true);
        var doc = System.Xml.Linq.XDocument.Parse(release);
        Assert.Contains("android.permission.POST_NOTIFICATIONS", release, StringComparison.Ordinal);
        Assert.DoesNotContain("android.permission.INTERNET", release, StringComparison.Ordinal);
        Assert.Contains("android:debuggable='false'", release, StringComparison.Ordinal);
        Assert.Contains("android:value='Notes'", release, StringComparison.Ordinal);
        Assert.Contains("android:icon='@mipmap/ic_launcher'", release, StringComparison.Ordinal);
        Assert.Contains("Notes &amp; Co", release, StringComparison.Ordinal);
        Assert.NotNull(doc.Root);
        // The share provider is always there: a share of files hands the receiver a content address it serves.
        Assert.Contains("<provider android:name='dev.oneplatform.OnePlatformShareProvider' android:authorities='org.example.notes.oneplatform.share' android:exported='false' android:grantUriPermissions='true'/>", release, StringComparison.Ordinal);

        var dev = AndroidPackager.Manifest("org.example.notes", "Notes", "Notes", debuggable: true, internet: true, [], "portrait", icon: false);
        Assert.Contains("android.permission.INTERNET", dev, StringComparison.Ordinal);
        Assert.Contains("android:debuggable='true'", dev, StringComparison.Ordinal);
        Assert.DoesNotContain("android:icon", dev, StringComparison.Ordinal);
    }

    [Fact]
    public void CleartextIsOffByDefaultAndTrueOrAHostListOpensIt()
    {
        var off = AndroidPackager.Manifest("org.example.notes", "Notes", "Notes", debuggable: true, internet: true, [], "unspecified", icon: false, cleartext: AndroidCleartext.Parse(null));
        Assert.DoesNotContain("Cleartext", off, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("networkSecurityConfig", off, StringComparison.Ordinal);
        Assert.True(AndroidCleartext.Parse("false").IsOff);

        var all = AndroidPackager.Manifest("org.example.notes", "Notes", "Notes", debuggable: false, internet: true, [], "unspecified", icon: false, cleartext: AndroidCleartext.Parse("TRUE"));
        Assert.Contains("android:usesCleartextTraffic='true'", all, StringComparison.Ordinal);
        Assert.DoesNotContain("networkSecurityConfig", all, StringComparison.Ordinal);

        var some = AndroidCleartext.Parse("10.0.2.2; *.example.com;10.0.2.2");
        var manifest = AndroidPackager.Manifest("org.example.notes", "Notes", "Notes", debuggable: false, internet: true, [], "unspecified", icon: false, cleartext: some);
        Assert.Contains("android:networkSecurityConfig='@xml/oneapp_network_security_config'", manifest, StringComparison.Ordinal);
        Assert.DoesNotContain("usesCleartextTraffic", manifest, StringComparison.Ordinal);
        System.Xml.Linq.XDocument.Parse(manifest);
        var config = System.Xml.Linq.XDocument.Parse(some.ConfigXml());
        var domains = config.Descendants("domain").Select(d => (d.Value, (string?)d.Attribute("includeSubdomains"))).ToArray();
        Assert.Equal([("10.0.2.2", "false"), ("example.com", "true")], domains);
        Assert.Equal("true", (string?)config.Descendants("domain-config").Single().Attribute("cleartextTrafficPermitted"));
    }

    [Theory]
    [InlineData("a b")]
    [InlineData("<x>")]
    [InlineData("*.")]
    [InlineData("http://host")]
    public void ACleartextEntryThatIsNotAHostIsRefused(string value) =>
        Assert.Equal("bad_cleartext", Assert.Throws<CliException>(() => AndroidCleartext.Parse(value)).Code);

    [Fact]
    public void ASignedPackageKeepsItsEntriesAndCarriesAVerifiableV2Signature()
    {
        var input = Path.Combine(_dir, "in.apk");
        var output = Path.Combine(_dir, "out.apk");
        var payload = RandomNumberGenerator.GetBytes((3 * 1024 * 1024) + 123);
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        {
            using (var s = zip.CreateEntry("lib/x86_64/libapp.so", CompressionLevel.NoCompression).Open())
            {
                s.Write(payload);
            }

            using var m = zip.CreateEntry("AndroidManifest.xml").Open();
            m.Write("<manifest/>"u8);
        }

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        using var cert = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12, "p"), "p", X509KeyStorageFlags.Exportable);
        var sha = ApkSigner.Sign(input, output, cert);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(cert.RawData)).ToLowerInvariant(), sha);

        using (var read = ZipFile.OpenRead(output))
        {
            Assert.Equal(2, read.Entries.Count);
            using var s = read.GetEntry("lib/x86_64/libapp.so")!.Open();
            var back = new MemoryStream();
            s.CopyTo(back);
            Assert.Equal(payload, back.ToArray());
        }

        // The signing block sits right before the central directory, ends in its magic, and its signature verifies against the certificate.
        var bytes = File.ReadAllBytes(output);
        var eocd = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4b, 0x05, 0x06 });
        var cdOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(eocd + 16));
        Assert.Equal("APK Sig Block 42", System.Text.Encoding.ASCII.GetString(bytes, cdOffset - 16, 16));
        var blockSize = (long)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(cdOffset - 24));
        var blockStart = cdOffset - (int)blockSize - 8;
        Assert.Equal((ulong)blockSize, BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(blockStart)));
        Assert.Equal(0x7109871au, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(blockStart + 16)));

        var at = blockStart + 20;
        int Next(ref int p) { var n = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(p)); p += 4; return n; }
        Next(ref at);            // signers sequence
        Next(ref at);            // the signer
        var signedLen = Next(ref at);
        var signedData = bytes.AsSpan(at, signedLen).ToArray();
        at += signedLen;
        Next(ref at);            // signatures sequence
        Next(ref at);            // the signature record
        Assert.Equal(0x0103u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at)));
        at += 4;
        var sigLen = Next(ref at);
        var signature = bytes.AsSpan(at, sigLen).ToArray();
        Assert.True(cert.GetRSAPublicKey()!.VerifyData(signedData, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void ABundleHasTheBaseModuleLayoutBothAbisAndASignatureThatCoversEveryEntry()
    {
        var module = Path.Combine(_dir, "module.zip");
        using (var zip = ZipFile.Open(module, ZipArchiveMode.Create))
        {
            foreach (var n in new[] { "AndroidManifest.xml", "resources.pb", "res/mipmap/ic.png" })
            {
                using var s = zip.CreateEntry(n).Open();
                s.Write("x"u8);
            }
        }

        var dex = Path.Combine(_dir, "classes.dex");
        File.WriteAllBytes(dex, [1, 2, 3]);
        var arm = Path.Combine(_dir, "arm.so");
        var x64 = Path.Combine(_dir, "x64.so");
        File.WriteAllBytes(arm, [4, 5]);
        File.WriteAllBytes(x64, [6, 7, 8]);

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        using var cert = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12, "p"), "p", X509KeyStorageFlags.Exportable);
        var output = Path.Combine(_dir, "app.aab");
        var sha = BundleWriter.Write(module, dex, [("arm64-v8a", arm), ("x86_64", x64)], "app", output, cert);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(cert.RawData)).ToLowerInvariant(), sha);

        using var read = ZipFile.OpenRead(output);
        var names = read.Entries.Select(e => e.FullName).ToHashSet();
        foreach (var n in new[] { "BundleConfig.pb", "base/manifest/AndroidManifest.xml", "base/resources.pb", "base/res/mipmap/ic.png", "base/dex/classes.dex", "base/lib/arm64-v8a/libapp.so", "base/lib/x86_64/libapp.so", "META-INF/MANIFEST.MF", "META-INF/ONEAPP.SF", "META-INF/ONEAPP.RSA" })
        {
            Assert.Contains(n, names);
        }

        // The manifest lists a digest for every entry; the signature file digests the manifest; the block verifies against the certificate.
        string Text(string n) { using var r = new StreamReader(read.GetEntry(n)!.Open()); return r.ReadToEnd(); }
        var mf = Text("META-INF/MANIFEST.MF");
        foreach (var e in read.Entries.Where(e => !e.FullName.StartsWith("META-INF/", StringComparison.Ordinal)))
        {
            using var s = e.Open();
            var ms = new MemoryStream();
            s.CopyTo(ms);
            Assert.Contains($"Name: {e.FullName}\r\nSHA-256-Digest: {Convert.ToBase64String(SHA256.HashData(ms.ToArray()))}", mf, StringComparison.Ordinal);
        }

        var sf = Text("META-INF/ONEAPP.SF");
        Assert.Contains("SHA-256-Digest-Manifest: " + Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(mf))), sf, StringComparison.Ordinal);
        var block = new MemoryStream();
        using (var s = read.GetEntry("META-INF/ONEAPP.RSA")!.Open())
        {
            s.CopyTo(block);
        }

        // PKCS #1 v1.5 signatures are deterministic, so the block must hold exactly the signature of the signature file.
        var expected = rsa.SignData(System.Text.Encoding.UTF8.GetBytes(sf), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Assert.True(block.ToArray().AsSpan().IndexOf(expected) >= 0);
    }

    [Fact]
    public void ADebugBuildNeedsNoKeyAndAReleaseBuildRefusesToUseTheDebugKey()
    {
        var config = new SigningConfig(new CliArgs([]), _ => null, new Dictionary<string, string>(), _dir, null, Path.Combine(_dir, "signing.json"));
        Assert.True(AndroidSigning.Resolve(config, release: false).IsDebugKey);
        Assert.Equal("android_release_key_missing", Assert.Throws<CliException>(() => AndroidSigning.Resolve(config, release: true)).Code);
    }

    [Fact]
    public void AReleaseKeyStoreComesFromTheEnvironmentWithItsPassword()
    {
        var store = Path.Combine(_dir, "release.p12");
        File.WriteAllBytes(store, [1]);
        var env = new Dictionary<string, string> { ["ONEAPP_ANDROID_KEYSTORE"] = store, ["ONEAPP_ANDROID_KEYSTORE_PASSWORD"] = "pw" };
        var config = new SigningConfig(new CliArgs([]), n => env.GetValueOrDefault(n), new Dictionary<string, string>(), _dir, null, Path.Combine(_dir, "signing.json"));
        var settings = AndroidSigning.Resolve(config, release: true);
        Assert.Equal(store, settings.KeyStore);
        Assert.Equal("pw", settings.Password);
        Assert.False(settings.IsDebugKey);
    }

    [Fact]
    public void ANegativeSwipeDistanceParses() =>
        Assert.Equal(-300, new CliArgs(["swipe", "--dy", "-300"]).Int("dy"));
}
