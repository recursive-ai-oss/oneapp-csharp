using System.Buffers.Binary;
using System.Formats.Asn1;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using OneApp.Cli;
using OneApp.Cli.Packaging;

namespace OneApp.Cli.Tests;

public sealed class SigningConfigTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-signing-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static readonly IReadOnlyDictionary<string, string> NoProject = new Dictionary<string, string>();

    private SigningConfig Config(string[] argv, Dictionary<string, string>? env = null, Dictionary<string, string>? project = null, string? file = null) =>
        new(new CliArgs(argv), name => env?.GetValueOrDefault(name), project ?? NoProject, Path.Combine(_dir, "proj"), file, Path.Combine(_dir, "cfg", "signing.json"));

    [Fact]
    public void NothingConfiguredMeansAdHocAndNoCertificate()
    {
        var c = Config([]);
        Assert.Equal(new MacSigningSettings("-", null), c.Mac());
        Assert.Null(c.Windows());
    }

    [Fact]
    public void AFlagBeatsTheEnvironmentWhichBeatsTheProjectWhichBeatsTheFile()
    {
        var file = """{"identity": "from file"}""";
        var project = new Dictionary<string, string> { ["OneAppSignIdentity"] = "from project" };
        Assert.Equal("from file", Config([], file: file).Mac().Identity);
        Assert.Equal("from project", Config([], project: project, file: file).Mac().Identity);
        Assert.Equal("from env", Config([], new() { ["ONEAPP_SIGN_IDENTITY"] = "from env" }, project, file).Mac().Identity);
        Assert.Equal("from flag", Config(["--identity", "from flag"], new() { ["ONEAPP_SIGN_IDENTITY"] = "from env" }, project, file).Mac().Identity);
    }

    [Fact]
    public void NotaryNeedsAllThreeSettingsAndNamesTheMissingOnes()
    {
        var ex = Assert.Throws<CliException>(() => Config([], new() { ["ONEAPP_SIGN_IDENTITY"] = "Developer ID Application: X", ["ONEAPP_NOTARY_KEY_ID"] = "ABC" }).Mac());
        Assert.Equal("notary_incomplete", ex.Code);
        Assert.Contains("API key file", ex.Message);
        Assert.Contains("issuer id", ex.Message);
        Assert.DoesNotContain("the key id", ex.Message);
        Assert.Equal(2, ex.ExitCode);
    }

    [Fact]
    public void ANotaryKeyFileThatDoesNotExistIsATypedError()
    {
        var env = new Dictionary<string, string> { ["ONEAPP_SIGN_IDENTITY"] = "Developer ID Application: X", ["ONEAPP_NOTARY_KEY"] = Path.Combine(_dir, "AuthKey.p8"), ["ONEAPP_NOTARY_KEY_ID"] = "K", ["ONEAPP_NOTARY_ISSUER"] = "I" };
        Assert.Equal("notary_key_missing", Assert.Throws<CliException>(() => Config([], env).Mac()).Code);
    }

    [Fact]
    public void NotarizingWithoutADeveloperIdentityIsATypedError()
    {
        var key = Path.Combine(_dir, "AuthKey.p8");
        File.WriteAllText(key, "x");
        var env = new Dictionary<string, string> { ["ONEAPP_NOTARY_KEY"] = key, ["ONEAPP_NOTARY_KEY_ID"] = "K", ["ONEAPP_NOTARY_ISSUER"] = "I" };
        Assert.Equal("notary_needs_identity", Assert.Throws<CliException>(() => Config([], env).Mac()).Code);
    }

    [Fact]
    public void CompleteNotarySettingsFromTheFileResolveRelativeToIt()
    {
        var key = Path.Combine(_dir, "cfg", "AuthKey.p8");
        Directory.CreateDirectory(Path.GetDirectoryName(key)!);
        File.WriteAllText(key, "x");
        var file = """{"identity": "Developer ID Application: X", "notaryKey": "AuthKey.p8", "notaryKeyId": "K", "notaryIssuer": "I"}""";
        var mac = Config([], file: file).Mac();
        Assert.Equal(new NotarySettings(key, "K", "I"), mac.Notary);
    }

    [Fact]
    public void NoNotarizeSwitchesItOffEvenWhenConfigured()
    {
        var env = new Dictionary<string, string> { ["ONEAPP_SIGN_IDENTITY"] = "Developer ID Application: X", ["ONEAPP_NOTARY_KEY_ID"] = "K" };
        Assert.Null(Config(["--no-notarize"], env).Mac().Notary);
    }

    [Fact]
    public void AWindowsCertificateFileComesWithItsPasswordFromTheEnvironment()
    {
        var env = new Dictionary<string, string> { ["ONEAPP_WINDOWS_CERT"] = Path.Combine(_dir, "c.pfx"), ["ONEAPP_WINDOWS_CERT_PASSWORD"] = "pw", ["ONEAPP_TIMESTAMP_URL"] = "http://timestamp.example.com" };
        var w = Config([], env).Windows()!;
        Assert.Equal(Path.Combine(_dir, "c.pfx"), w.CertificateFile);
        Assert.Equal("pw", w.Password);
        Assert.Equal("http://timestamp.example.com", w.TimestampUrl);
        Assert.Null(w.Thumbprint);
    }

    [Fact]
    public void AProjectCertificatePathIsRelativeToTheProjectAndThePasswordNeverComesFromIt()
    {
        var project = new Dictionary<string, string> { ["OneAppCertificate"] = "certs/app.pfx" };
        var w = Config([], project: project).Windows()!;
        Assert.Equal(Path.Combine(_dir, "proj", "certs", "app.pfx"), w.CertificateFile);
        Assert.Equal("", w.Password);
    }

    [Fact]
    public void AThumbprintIsNormalisedAndChecked()
    {
        var w = Config(["--cert-thumbprint", "ab cd ef 01 23 45 67 89 ab cd ef 01 23 45 67 89 ab cd ef 01"]).Windows()!;
        Assert.Equal("ABCDEF0123456789ABCDEF0123456789ABCDEF01", w.Thumbprint);
        Assert.Equal("bad_thumbprint", Assert.Throws<CliException>(() => Config(["--cert-thumbprint", "xyz"]).Windows()).Code);
    }

    [Fact]
    public void ACertificateFileAndAThumbprintTogetherConflict()
    {
        var ex = Assert.Throws<CliException>(() => Config(["--cert", "a.pfx", "--cert-thumbprint", new string('A', 40)]).Windows());
        Assert.Equal("cert_conflict", ex.Code);
    }

    [Fact]
    public void ATimestampUrlMustBeHttp()
    {
        Assert.Equal("bad_timestamp_url", Assert.Throws<CliException>(() => Config(["--timestamp-url", "ftp://x"]).Windows()).Code);
        Assert.Equal("bad_timestamp_url", Assert.Throws<CliException>(() => Config(["--timestamp-url", "timestamp.example.com"]).Windows()).Code);
    }

    [Fact]
    public void AnUnreadableSigningFileIsATypedErrorNamingIt()
    {
        var ex = Assert.Throws<CliException>(() => Config([], file: "{ not json"));
        Assert.Equal("bad_signing_config", ex.Code);
        Assert.Contains("signing.json", ex.Message);
    }
}

public sealed class NotarizationTests
{
    private static readonly NotarySettings Notary = new("/keys/AuthKey_K.p8", "KEYID", "ISSUER-ID");

    [Fact]
    public void SubmitWaitsForTheVerdictAndTakesTheApiKey()
    {
        Assert.Equal(
            ["notarytool", "submit", "/out/App.dmg", "--key", "/keys/AuthKey_K.p8", "--key-id", "KEYID", "--issuer", "ISSUER-ID", "--wait", "--output-format", "json"],
            Notarization.SubmitArguments("/out/App.dmg", Notary));
        Assert.Equal(["stapler", "staple", "/out/App.dmg"], Notarization.StapleArguments("/out/App.dmg"));
        Assert.Equal(["notarytool", "log", "abc", "--key", "/keys/AuthKey_K.p8", "--key-id", "KEYID", "--issuer", "ISSUER-ID"], Notarization.LogArguments("abc", Notary));
    }

    [Fact]
    public async Task AnAcceptedSubmissionIsStapledOnEveryFile()
    {
        var calls = new List<string>();
        await Notarization.RunAsync("/out/App.dmg", ["/out/App.dmg", "/Apps/App.app"], Notary, (program, args) =>
        {
            calls.Add(program + " " + string.Join(' ', args));
            return Task.FromResult(args[0] == "notarytool" ? (0, """{"id":"u-1","status":"Accepted","message":"Processing complete"}""") : (0, "The staple and validate action worked!"));
        });
        Assert.Equal(3, calls.Count);
        Assert.StartsWith("/usr/bin/xcrun notarytool submit /out/App.dmg", calls[0], StringComparison.Ordinal);
        Assert.Equal("/usr/bin/xcrun stapler staple /out/App.dmg", calls[1]);
        Assert.Equal("/usr/bin/xcrun stapler staple /Apps/App.app", calls[2]);
    }

    [Fact]
    public async Task ARejectedSubmissionCarriesTheIdAndAppleLog()
    {
        var ex = await Assert.ThrowsAsync<CliException>(() => Notarization.RunAsync("/out/App.dmg", ["/out/App.dmg"], Notary, (_, args) =>
            Task.FromResult(args[1] == "submit" ? (1, """{"id":"u-9","status":"Invalid"}""") : (0, "The binary is not signed with a valid Developer ID certificate."))));
        Assert.Equal("notarize_rejected", ex.Code);
        Assert.Contains("u-9", ex.Message);
        Assert.Contains("not signed with a valid Developer ID", ex.Message);
    }

    [Fact]
    public async Task AToolFailureWithNoVerdictIsNotarizeFailed()
    {
        var ex = await Assert.ThrowsAsync<CliException>(() => Notarization.RunAsync("/out/App.dmg", ["/out/App.dmg"], Notary, (_, _) => Task.FromResult((69, "Error: HTTP status code: 401. Invalid credentials."))));
        Assert.Equal("notarize_failed", ex.Code);
        Assert.Contains("401", ex.Message);
    }

    [Fact]
    public async Task AFailedStapleIsStapleFailed()
    {
        var ex = await Assert.ThrowsAsync<CliException>(() => Notarization.RunAsync("/out/App.dmg", ["/out/App.dmg"], Notary, (_, args) =>
            Task.FromResult(args[0] == "notarytool" ? (0, """{"id":"u","status":"Accepted"}""") : (65, "Could not find the ticket"))));
        Assert.Equal("staple_failed", ex.Code);
    }

    [Fact]
    public void TheVerdictIsReadFromJsonWithNoiseAroundIt()
    {
        Assert.Equal(("abc", "Accepted"), Notarization.ParseVerdict("Conducting pre-submission checks...\n{\"id\": \"abc\", \"status\": \"Accepted\"}\n"));
        Assert.Equal(("", ""), Notarization.ParseVerdict("no json here"));
    }
}

public sealed class MsixSigningTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-msix-sign-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static X509Certificate2 SelfSigned(string subject, bool codeSigning = true, bool ecdsa = false)
    {
        var name = new X500DistinguishedName(subject);
        CertificateRequest request;
        if (ecdsa)
        {
            request = new CertificateRequest(name, ECDsa.Create(ECCurve.NamedCurves.nistP256), HashAlgorithmName.SHA256);
        }
        else
        {
            request = new CertificateRequest(name, RSA.Create(2048), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(codeSigning ? "1.3.6.1.5.5.7.3.3" : "1.3.6.1.5.5.7.3.1")], critical: false));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    private string Package(bool reserve = true)
    {
        var exe = Path.Combine(_dir, "demo.exe");
        File.WriteAllBytes(exe, RandomNumberGenerator.GetBytes(70_000));
        var file = Path.Combine(_dir, "demo.msix");
        MsixPackage.Write(file, new MsixManifest("org.example.Demo", "CN=Example Test", "1.0.0.0", "x64", "Demo", "Example", "Demo", "demo.exe", "Assets/Logo.png"), [("demo.exe", exe)], [1, 2, 3], new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc), reserve);
        return file;
    }

    [Fact]
    public async Task ASignedPackageStillOpensAsAZipAndHoldsTheSignaturePart()
    {
        var file = Package();
        using var cert = SelfSigned("CN=Example Test");
        await MsixSigner.SignAsync(file, cert, null, null, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(file);
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("AppxSignature.p7x", names);
        Assert.Contains("demo.exe", names);
        using var part = zip.GetEntry("AppxSignature.p7x")!.Open();
        var head = new byte[4];
        part.ReadExactly(head);
        Assert.Equal("PKCX", Encoding.ASCII.GetString(head));
        Assert.Contains("AppxSignature.p7x", new StreamReader(zip.GetEntry("[Content_Types].xml")!.Open()).ReadToEnd(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSignatureIsOverTheFourPackageHashesAndVerifiesWithTheCertificate(bool ecdsa)
    {
        var file = Package();
        var unsigned = ReadAll(file);
        var info = MsixSigner.ReadZip(file);
        using var cert = SelfSigned("CN=Example Test", ecdsa: ecdsa);
        await MsixSigner.SignAsync(file, cert, null, null, TestContext.Current.CancellationToken);

        // Independent expectations from the unsigned bytes.
        var cdStart = (int)info.CentralOffset;
        var expected = new List<byte>(Encoding.ASCII.GetBytes("APPX"));
        void Add(string tag, byte[] hash) { expected.AddRange(Encoding.ASCII.GetBytes(tag)); expected.AddRange(hash); }
        Add("AXPC", SHA256.HashData(unsigned.AsSpan(0, cdStart)));
        Add("AXCD", SHA256.HashData([.. unsigned.AsSpan(cdStart, (int)info.CentralSize).ToArray(), .. MsixSigner.Zip64Trailer(info.Count, info.CentralSize, info.CentralOffset)]));
        using var z = ZipFile.OpenRead(file);
        Add("AXCT", SHA256.HashData(Read(z, "[Content_Types].xml")));
        Add("AXBM", SHA256.HashData(Read(z, "AppxBlockMap.xml")));

        var p7 = Read(z, "AppxSignature.p7x")[4..];
        var signed = new AsnReader(p7, AsnEncodingRules.DER).ReadSequence();
        Assert.Equal("1.2.840.113549.1.7.2", signed.ReadObjectIdentifier());
        var data = signed.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
        Assert.Equal(1, (int)data.ReadInteger());
        data.ReadSetOf();
        var encap = data.ReadSequence();
        Assert.Equal("1.3.6.1.4.1.311.2.1.4", encap.ReadObjectIdentifier());
        var contentReader = encap.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0));
        var contentDer = contentReader.PeekEncodedValue().ToArray();
        var content = contentReader.ReadSequence();
        var sip = content.ReadSequence();
        Assert.Equal("1.3.6.1.4.1.311.2.1.30", sip.ReadObjectIdentifier());
        var digestInfo = content.ReadSequence();
        digestInfo.ReadSequence();
        Assert.Equal(expected.ToArray(), digestInfo.ReadOctetString());

        var certs = data.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific, 0));
        Assert.Equal(cert.RawData, certs.ReadEncodedValue().ToArray());
        var signer = data.ReadSetOf().ReadSequence();
        Assert.Equal(1, (int)signer.ReadInteger());
        var issuer = signer.ReadSequence();
        Assert.Equal(cert.IssuerName.RawData, issuer.ReadEncodedValue().ToArray());
        Assert.Equal(cert.SerialNumberBytes.ToArray().SkipWhile(b => b == 0).ToArray(), issuer.ReadIntegerBytes().ToArray().SkipWhile(b => b == 0).ToArray());
        signer.ReadSequence();
        var attrsDer = signer.ReadEncodedValue().ToArray();
        signer.ReadSequence();
        var signature = signer.ReadOctetString();
        Assert.False(signer.HasData); // no timestamp asked for

        // The message-digest attribute is the hash of the content without its header, and the signature covers the attributes as a SET.
        var contentHash = SHA256.HashData(new AsnReader(contentDer, AsnEncodingRules.DER).PeekContentBytes().Span);
        Assert.True(attrsDer.AsSpan().IndexOf(contentHash) > 0);
        var signedAttrs = (byte[])attrsDer.Clone();
        signedAttrs[0] = 0x31;
        bool ok;
        if (ecdsa)
        {
            using var key = cert.GetECDsaPublicKey()!;
            ok = key.VerifyData(signedAttrs, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        else
        {
            using var key = cert.GetRSAPublicKey()!;
            ok = key.VerifyData(signedAttrs, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        Assert.True(ok);
    }

    [Fact]
    public void TheDirectoryDigestUsesTheZip64EndRecordsWindowsRebuilds()
    {
        // Layout fixed by a package Windows signtool signed: 5 entries, directory of 304 bytes at 72352.
        var t = MsixSigner.Zip64Trailer(5, 304, 72352);
        Assert.Equal(98, t.Length);
        Assert.Equal("504b06062c000000000000002d002d000000000000000000050000000000000005000000000000003001000000000000a0 1a010000000000".Replace(" ", ""), Convert.ToHexString(t.AsSpan(0, 56)).ToLowerInvariant());
        Assert.Equal("504b0607" + "00000000" + "d0 1b010000000000".Replace(" ", "") + "01000000", Convert.ToHexString(t.AsSpan(56, 20)).ToLowerInvariant());
        Assert.Equal("504b0506" + "0000" + "0000" + new string('f', 24) + "0000", Convert.ToHexString(t.AsSpan(76)).ToLowerInvariant());
    }

    [Fact]
    public async Task SigningTwiceIsRefused()
    {
        var file = Package();
        using var cert = SelfSigned("CN=Example Test");
        await MsixSigner.SignAsync(file, cert, null, null, TestContext.Current.CancellationToken);
        Assert.Equal("already_signed", (await Assert.ThrowsAsync<CliException>(() => MsixSigner.SignAsync(file, cert, null, null, TestContext.Current.CancellationToken))).Code);
    }

    [Fact]
    public void ThePublisherMustEqualTheCertificateSubject()
    {
        using var cert = SelfSigned("CN=Example Test, O=Example");
        MsixSigner.CheckPublisher(cert, "CN=Example Test, O=Example");
        MsixSigner.CheckPublisher(cert, "cn=Example Test,o=Example");
        var ex = Assert.Throws<CliException>(() => MsixSigner.CheckPublisher(cert, "CN=Someone Else"));
        Assert.Equal("publisher_mismatch", ex.Code);
        Assert.Contains("CN=Example Test", ex.Message);
        Assert.Contains("CN=Someone Else", ex.Message);
        Assert.Equal("bad_publisher", Assert.Throws<CliException>(() => MsixSigner.CheckPublisher(cert, "not a name")).Code);
    }

    [Fact]
    public void ACertificateFileLoadsWithItsPasswordAndAWrongOneIsATypedError()
    {
        using var cert = SelfSigned("CN=Example Test");
        var pfx = Path.Combine(_dir, "c.pfx");
        File.WriteAllBytes(pfx, cert.Export(X509ContentType.Pfx, "right"));
        using var loaded = MsixSigner.LoadCertificate(new WindowsSigningSettings(pfx, "right", null, null));
        Assert.Equal(cert.Thumbprint, loaded.Thumbprint);
        Assert.Equal("cert_password", Assert.Throws<CliException>(() => MsixSigner.LoadCertificate(new WindowsSigningSettings(pfx, "wrong", null, null))).Code);
        Assert.Equal("cert_missing", Assert.Throws<CliException>(() => MsixSigner.LoadCertificate(new WindowsSigningSettings(Path.Combine(_dir, "none.pfx"), "", null, null))).Code);
    }

    [Fact]
    public void ACertificateThatCannotSignCodeIsRefused()
    {
        using var cert = SelfSigned("CN=Server", codeSigning: false);
        var pfx = Path.Combine(_dir, "s.pfx");
        File.WriteAllBytes(pfx, cert.Export(X509ContentType.Pfx, "p"));
        Assert.Equal("cert_not_code_signing", Assert.Throws<CliException>(() => MsixSigner.LoadCertificate(new WindowsSigningSettings(pfx, "p", null, null))).Code);
    }

    [Fact]
    public void AThumbprintOffWindowsIsATypedError()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal("cert_store_unavailable", Assert.Throws<CliException>(() => MsixSigner.LoadCertificate(new WindowsSigningSettings(null, "", new string('A', 40), null))).Code);
    }

    [Fact]
    public async Task ATimestampTokenIsAttachedAsTheAuthenticodeCounterSignature()
    {
        var file = Package();
        using var cert = SelfSigned("CN=Example Test");
        var token = new AsnWriter(AsnEncodingRules.DER);
        using (token.PushSequence())
        {
            token.WriteObjectIdentifier("1.2.840.113549.1.7.2");
        }

        var response = new AsnWriter(AsnEncodingRules.DER);
        using (response.PushSequence())
        {
            using (response.PushSequence())
            {
                response.WriteInteger(0);
            }

            response.WriteEncodedValue(token.Encode());
        }

        var handler = new FakeTimestampHandler(response.Encode());
        using var http = new HttpClient(handler);
        await MsixSigner.SignAsync(file, cert, "http://timestamp.example.com/tsa", http, TestContext.Current.CancellationToken);
        Assert.Equal("application/timestamp-query", handler.ContentType);
        // A TimeStampReq: version 1, a SHA-256 imprint of 32 bytes, a nonce and certReq.
        var req = new AsnReader(handler.Body!, AsnEncodingRules.DER).ReadSequence();
        Assert.Equal(1, (int)req.ReadInteger());
        var imprint = req.ReadSequence();
        imprint.ReadSequence();
        Assert.Equal(32, imprint.ReadOctetString().Length);
        req.ReadInteger();
        Assert.True(req.ReadBoolean());

        using var z = ZipFile.OpenRead(file);
        var p7 = Read(z, "AppxSignature.p7x");
        Assert.True(p7.AsSpan().IndexOf(token.Encode()) > 0);
        Assert.True(p7.AsSpan().IndexOf(new byte[] { 0x2B, 0x06, 0x01, 0x04, 0x01, 0x82, 0x37, 0x03, 0x03, 0x01 }) > 0); // 1.3.6.1.4.1.311.3.3.1
    }

    [Fact]
    public async Task AnUnreachableOrRefusingTimestampServiceIsATypedErrorAndLeavesThePackageUnsigned()
    {
        var file = Package();
        var before = ReadAll(file);
        using var cert = SelfSigned("CN=Example Test");
        var refuse = new AsnWriter(AsnEncodingRules.DER);
        using (refuse.PushSequence())
        {
            using (refuse.PushSequence())
            {
                refuse.WriteInteger(2);
            }
        }

        using var http = new HttpClient(new FakeTimestampHandler(refuse.Encode()));
        var ex = await Assert.ThrowsAsync<CliException>(() => MsixSigner.SignAsync(file, cert, "http://timestamp.example.com/tsa", http, TestContext.Current.CancellationToken));
        Assert.Equal("timestamp_failed", ex.Code);
        Assert.Equal(before, ReadAll(file));

        using var down = new HttpClient(new FakeTimestampHandler(null));
        Assert.Equal("timestamp_failed", (await Assert.ThrowsAsync<CliException>(() => MsixSigner.SignAsync(file, cert, "http://timestamp.example.com/tsa", down, TestContext.Current.CancellationToken))).Code);
    }

    private static byte[] ReadAll(string file) => File.ReadAllBytes(file);

    private static byte[] Read(ZipArchive zip, string name)
    {
        using var s = zip.GetEntry(name)!.Open();
        var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private sealed class FakeTimestampHandler(byte[]? response) : HttpMessageHandler
    {
        public string? ContentType { get; private set; }

        public byte[]? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ContentType = request.Content!.Headers.ContentType!.MediaType;
            Body = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return response is null
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(response) };
        }
    }
}

public sealed class WindowsInstallerTests
{
    private static byte[] Png(int w, int h)
    {
        var png = new byte[40];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(8), 13);
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), (uint)h);
        return png;
    }

    [Fact]
    public void AnIconIsAPngInAnIcoWrapper()
    {
        var png = Png(48, 48);
        var ico = WindowsInstaller.IcoFromPng(png)!;
        Assert.Equal(22 + png.Length, ico.Length);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2)));
        Assert.Equal(48, ico[6]);
        Assert.Equal(22u, BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(18)));
        Assert.Equal(png, ico[22..]);
        Assert.Equal(0, WindowsInstaller.IcoFromPng(Png(256, 256))![6]);
        Assert.Null(WindowsInstaller.IcoFromPng(Png(512, 512)));
        Assert.Null(WindowsInstaller.IcoFromPng([1, 2, 3]));
    }

    [Fact]
    public void TheScriptsQuoteNamesWithApostrophes()
    {
        var shortcut = WindowsInstaller.ShortcutScript(@"C:\Start\Bob's App.lnk", @"C:\Apps\bob.exe", @"C:\Apps", @"C:\Apps\bob.ico", "It's Bob's");
        Assert.Contains(@"'C:\Start\Bob''s App.lnk'", shortcut, StringComparison.Ordinal);
        Assert.Contains("'It''s Bob''s'", shortcut, StringComparison.Ordinal);
        var uninstall = WindowsInstaller.UninstallScript("org.example.Bob", @"C:\Apps\bob", @"C:\Start\Bob.lnk");
        Assert.Contains(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\org.example.Bob", uninstall, StringComparison.Ordinal);
        Assert.Contains(@"rmdir /s /q ""C:\Apps\bob""", uninstall, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileNameDropsWhatAPathCannotHold()
    {
        Assert.Equal("MyApp", WindowsInstaller.FileName("My/App"));
        Assert.Equal("App", WindowsInstaller.FileName("/"));
    }
}

public sealed class CloudSigningTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-cloud-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static SigningConfig Config(string[] argv, Dictionary<string, string>? env = null, string? file = null) =>
        new(new CliArgs(argv), name => env?.GetValueOrDefault(name), new Dictionary<string, string>(), "/proj", file, "/cfg/signing.json");

    private static readonly Dictionary<string, string> Full = new()
    {
        ["ONEAPP_CLOUD_SIGN_ENDPOINT"] = "https://eus.codesigning.azure.net",
        ["ONEAPP_CLOUD_SIGN_ACCOUNT"] = "acct",
        ["ONEAPP_CLOUD_SIGN_PROFILE"] = "profile",
    };

    [Fact]
    public void TheServiceIsConfiguredFromTheEnvironmentTheFileOrFlags()
    {
        var w = Config([], Full).Windows()!;
        Assert.Equal(new CloudSigningSettings("https://eus.codesigning.azure.net", "acct", "profile", null, null), w.Cloud);
        Assert.Null(w.CertificateFile);

        var file = """{"cloudEndpoint": "https://wus2.codesigning.azure.net", "cloudAccount": "a2", "cloudProfile": "p2", "signtool": "tools/signtool.exe"}""";
        var f = Config([], file: file).Windows()!.Cloud!;
        Assert.Equal("a2", f.Account);
        Assert.Equal(Path.GetFullPath("/cfg/tools/signtool.exe"), f.Signtool);

        Assert.Equal("flag", Config(["--cloud-account", "flag"], Full).Windows()!.Cloud!.Account);
    }

    [Fact]
    public void AHalfConfiguredServiceNamesWhatIsMissing()
    {
        var ex = Assert.Throws<CliException>(() => Config([], new() { ["ONEAPP_CLOUD_SIGN_ACCOUNT"] = "acct" }).Windows());
        Assert.Equal("cloud_sign_incomplete", ex.Code);
        Assert.Contains("endpoint", ex.Message);
        Assert.Contains("certificate profile", ex.Message);
        Assert.DoesNotContain("account name", ex.Message);
    }

    [Fact]
    public void TheEndpointMustBeHttpsAndOnlyOneWayToSignIsAllowed()
    {
        var env = new Dictionary<string, string>(Full) { ["ONEAPP_CLOUD_SIGN_ENDPOINT"] = "http://x" };
        Assert.Equal("bad_cloud_endpoint", Assert.Throws<CliException>(() => Config([], env).Windows()).Code);
        env = new Dictionary<string, string>(Full) { ["ONEAPP_WINDOWS_CERT"] = "/c.pfx" };
        Assert.Equal("cert_conflict", Assert.Throws<CliException>(() => Config([], env).Windows()).Code);
    }

    [Fact]
    public void TheMetadataFileAndSigntoolCommandLineAreMicrosoftsDocumentedOnes()
    {
        var cloud = new CloudSigningSettings("https://eus.codesigning.azure.net", "acct", "profile", null, null);
        using var doc = System.Text.Json.JsonDocument.Parse(CloudSigner.MetadataJson(cloud));
        Assert.Equal("https://eus.codesigning.azure.net", doc.RootElement.GetProperty("Endpoint").GetString());
        Assert.Equal("acct", doc.RootElement.GetProperty("CodeSigningAccountName").GetString());
        Assert.Equal("profile", doc.RootElement.GetProperty("CertificateProfileName").GetString());
        Assert.Equal(
            ["sign", "/fd", "SHA256", "/tr", "http://timestamp.acs.microsoft.com", "/td", "SHA256", "/dlib", @"C:\t\Azure.CodeSigning.Dlib.dll", "/dmdf", @"C:\t\m.json", @"C:\o\app.msix"],
            CloudSigner.SigntoolArguments(@"C:\o\app.msix", @"C:\t\Azure.CodeSigning.Dlib.dll", @"C:\t\m.json", CloudSigner.DefaultTimestampUrl));
    }

    [Fact]
    public void SigntoolIsFoundInTheSdkNewestFirstThenOnPathAndItsAbsenceIsTyped()
    {
        var cloud = new CloudSigningSettings("https://e", "a", "p", null, null);
        string? Env(string n) => n == "ProgramFiles(x86)" ? "/pf" : n == "PATH" ? "/bin1" + Path.PathSeparator + "/bin2" : null;
        var sdk = Path.Combine("/pf", "Windows Kits", "10", "bin");
        string[] versions = [Path.Combine(sdk, "10.0.19041.0"), Path.Combine(sdk, "10.0.26100.0")];
        var all = new HashSet<string>(versions.Select(v => Path.Combine(v, "x64", "signtool.exe")));
        Assert.Equal(Path.Combine(versions[1], "x64", "signtool.exe"), CloudSigner.FindSigntool(cloud, Env, all.Contains, _ => versions));
        Assert.Equal(Path.Combine("/bin2", "signtool.exe"), CloudSigner.FindSigntool(cloud, Env, p => p == Path.Combine("/bin2", "signtool.exe"), _ => []));
        Assert.Equal("signtool_missing", Assert.Throws<CliException>(() => CloudSigner.FindSigntool(cloud, Env, _ => false, _ => [])).Code);
        Assert.Equal("signtool_missing", Assert.Throws<CliException>(() => CloudSigner.FindSigntool(cloud with { Signtool = "/nope/signtool.exe" }, Env, _ => false, _ => [])).Code);
    }

    [Fact]
    public void TheClientLibraryIsFoundWhereTheClientToolsInstallItAndItsAbsenceIsTyped()
    {
        var cloud = new CloudSigningSettings("https://e", "a", "p", null, null);
        var dll = Path.Combine("/local", "Microsoft", "MicrosoftArtifactSigningClientTools", "Azure.CodeSigning.Dlib.dll");
        Assert.Equal(dll, CloudSigner.FindDlib(cloud, n => n == "LOCALAPPDATA" ? "/local" : null, p => p == dll));
        var ex = Assert.Throws<CliException>(() => CloudSigner.FindDlib(cloud, _ => null, _ => false));
        Assert.Equal("cloud_dlib_missing", ex.Code);
        Assert.Contains("ONEAPP_CLOUD_SIGN_DLIB", ex.Message);
    }

    [Fact]
    public async Task SigningRunsSigntoolOnceAndReportsItsFailure()
    {
        var signtool = Path.Combine(_dir, "signtool.exe");
        var dlib = Path.Combine(_dir, "Azure.CodeSigning.Dlib.dll");
        File.WriteAllText(signtool, "");
        File.WriteAllText(dlib, "");
        var settings = new WindowsSigningSettings(null, "", null, null, new CloudSigningSettings("https://e", "a", "p", signtool, dlib));
        var seen = new List<string>();
        string? metadata = null;
        await CloudSigner.SignAsync("/o/app.msix", settings, (program, args) =>
        {
            metadata = args[args.ToList().IndexOf("/dmdf") + 1];
            seen.Add(program + "|" + string.Join(' ', args));
            Assert.True(File.Exists(args[args.ToList().IndexOf("/dmdf") + 1])); // the metadata file exists while signtool runs
            return Task.FromResult((0, ""));
        });
        Assert.Single(seen);
        Assert.StartsWith(signtool + "|sign /fd SHA256 /tr http://timestamp.acs.microsoft.com", seen[0], StringComparison.Ordinal);

        var ex = await Assert.ThrowsAsync<CliException>(() => CloudSigner.SignAsync("/o/app.msix", settings, (_, _) => Task.FromResult((1, "SignTool Error: no credentials"))));
        Assert.Equal("cloud_sign_failed", ex.Code);
        Assert.Contains("no credentials", ex.Message);
        Assert.False(File.Exists(metadata)); // the metadata file is removed afterwards
    }

    [Fact]
    public async Task CloudSigningOffWindowsWithoutAnInjectedRunnerIsATypedError()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var settings = new WindowsSigningSettings(null, "", null, null, new CloudSigningSettings("https://e", "a", "p", null, null));
        Assert.Equal("cloud_sign_unavailable", (await Assert.ThrowsAsync<CliException>(() => CloudSigner.SignAsync("/o/app.msix", settings))).Code);
    }
}
