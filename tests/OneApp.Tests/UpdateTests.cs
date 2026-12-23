using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using OneApp.Update;

namespace OneApp.Tests;

public sealed class UpdateTests : IDisposable
{
    private static readonly (string PrivateKey, string PublicKey) Key = UpdateManifest.CreateKey();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-update-test-" + Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public UpdateTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static UpdateRelease Release(string version, byte[] file, string target = "fake", string? min = null, string app = "org.example.app") =>
        new(app, version, min, DateTimeOffset.UtcNow, "Notes", [new UpdateFile(target, UpdateAppliers.CurrentArch, "app.bin", file.Length, Convert.ToHexStringLower(SHA256.HashData(file)))]);

    // Serves a manifest and one file with range support; counts what was asked.
    private sealed class Handler(string manifest, byte[] file) : HttpMessageHandler
    {
        public List<string?> Ranges { get; } = [];

        public int FileRequests;

        public byte[] File { get; set; } = file;

        public int StopAfter { get; set; } = -1;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("update.json", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(manifest) });
            }

            FileRequests++;
            Ranges.Add(request.Headers.Range?.Ranges.First().From?.ToString());
            var from = (int)(request.Headers.Range?.Ranges.First().From ?? 0);
            var end = StopAfter >= 0 && from == 0 ? StopAfter : File.Length;
            var slice = File[from..end];
            var response = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = new ByteArrayContent(slice) };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, end - 1, File.Length);
            return Task.FromResult(response);
        }
    }

    private sealed class FakeApplier(string target = "fake") : IUpdateApplier
    {
        public string? Applied;
        public bool Exited;

        public InstallKind Kind => InstallKind.AppImage;

        public string Target => target;

        public string Arch => UpdateAppliers.CurrentArch;

        public string? ManagedBy => null;

        public Task ApplyAsync(string file, string version, Action exit, CancellationToken cancellationToken)
        {
            Applied = File.ReadAllText(file);
            exit();
            Exited = true;
            return Task.CompletedTask;
        }
    }

    private AppUpdater Updater(string current, string manifest, byte[] file, out Handler handler, FakeApplier? applier = null, string? publicKey = null, string app = "org.example.app")
    {
        handler = new Handler(manifest, file);
        return new AppUpdater(new AppUpdaterOptions
        {
            ManifestUrl = "http://updates.test/update.json",
            PublicKey = publicKey ?? Key.PublicKey,
            CurrentVersion = current,
            AppId = app,
            HttpClient = new HttpClient(handler),
            DownloadFolder = Path.Combine(_dir, "dl"),
            Applier = applier ?? new FakeApplier(),
            Exit = () => { },
        });
    }

    [Fact]
    public void ManifestRoundTrips()
    {
        var text = UpdateManifest.Sign(Release("2.0.0", [1, 2, 3], min: "1.5.0"), Key.PrivateKey);
        var r = UpdateManifest.Verify(System.Text.Encoding.UTF8.GetBytes(text), Key.PublicKey);
        Assert.Equal("2.0.0", r.Version);
        Assert.Equal("1.5.0", r.MinimumVersion);
        Assert.Equal("Notes", r.Notes);
        Assert.Single(r.Files);
    }

    [Fact]
    public void TamperedManifestWrongKeyAndMissingKeyAreRefused()
    {
        var text = UpdateManifest.Sign(Release("2.0.0", [1]), Key.PrivateKey);
        var other = UpdateManifest.CreateKey();
        Assert.Equal(UpdateError.BadSignature, Assert.Throws<UpdateException>(() => UpdateManifest.Verify(System.Text.Encoding.UTF8.GetBytes(text), other.PublicKey)).Error);
        Assert.Equal(UpdateError.NoPublicKey, Assert.Throws<UpdateException>(() => UpdateManifest.Verify(System.Text.Encoding.UTF8.GetBytes(text), null)).Error);

        // Change one character of the payload: still valid base64 and JSON, so only the signature can notice.
        var payload = System.Text.Json.JsonDocument.Parse(text).RootElement.GetProperty("payload").GetString()!;
        var bytes = Convert.FromBase64String(payload);
        var changed = System.Text.Encoding.UTF8.GetString(bytes).Replace("2.0.0", "9.0.0", StringComparison.Ordinal);
        var tampered = text.Replace(payload, Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(changed)), StringComparison.Ordinal);
        Assert.Equal(UpdateError.BadSignature, Assert.Throws<UpdateException>(() => UpdateManifest.Verify(System.Text.Encoding.UTF8.GetBytes(tampered), Key.PublicKey)).Error);

        Assert.Equal(UpdateError.BadManifest, Assert.Throws<UpdateException>(() => UpdateManifest.Verify("{\"schema\":1}"u8, Key.PublicKey)).Error);
        Assert.Equal(UpdateError.BadManifest, Assert.Throws<UpdateException>(() => UpdateManifest.Verify("not json"u8, Key.PublicKey)).Error);
    }

    [Theory]
    [InlineData("1.0.0", "1.0.1", -1)]
    [InlineData("1.10.0", "1.9.0", 1)]
    [InlineData("2.0.0-beta.1", "2.0.0", -1)]
    [InlineData("2.0", "2.0.0", 0)]
    [InlineData("2.0.0-beta.2", "2.0.0-beta.10", -1)]
    public void VersionsOrderAsSemanticVersionsDo(string a, string b, int expected) => Assert.Equal(expected, Math.Sign(UpdateVersion.Compare(a, b)));

    [Fact]
    public async Task CheckDownloadApplyInstallsTheNewVersion()
    {
        var file = "version two"u8.ToArray();
        var applier = new FakeApplier();
        using var u = Updater("1.0.0", UpdateManifest.Sign(Release("2.0.0", file), Key.PrivateKey), file, out _, applier);
        var offer = await u.CheckAsync(Ct);
        Assert.Equal("2.0.0", offer!.Version);
        Assert.Equal(UpdateState.Available, u.State);
        var seen = new List<double>();
        await u.DownloadAsync(new Progress<double>(seen.Add), Ct);
        Assert.Equal(UpdateState.Ready, u.State);
        await u.ApplyAsync(Ct);
        Assert.Equal("version two", applier.Applied);
        Assert.True(applier.Exited);
    }

    [Fact]
    public async Task SameAndOlderVersionsAreNotInstalled()
    {
        var file = new byte[] { 1 };
        using var same = Updater("2.0.0", UpdateManifest.Sign(Release("2.0.0", file), Key.PrivateKey), file, out _);
        Assert.Null(await same.CheckAsync(Ct));
        Assert.Equal(UpdateState.UpToDate, same.State);

        using var downgrade = Updater("3.0.0", UpdateManifest.Sign(Release("2.0.0", file), Key.PrivateKey), file, out _);
        Assert.Equal(UpdateError.Downgrade, (await Assert.ThrowsAsync<UpdateException>(() => downgrade.CheckAsync(Ct))).Error);
        Assert.Equal(UpdateState.Failed, downgrade.State);
    }

    [Fact]
    public async Task ManifestChecksRefuseWrongKeyAppMinimumAndMissingFile()
    {
        var file = new byte[] { 1 };
        var signed = UpdateManifest.Sign(Release("2.0.0", file), Key.PrivateKey);
        using var wrongKey = Updater("1.0.0", signed, file, out _, publicKey: UpdateManifest.CreateKey().PublicKey);
        Assert.Equal(UpdateError.BadSignature, (await Assert.ThrowsAsync<UpdateException>(() => wrongKey.CheckAsync(Ct))).Error);

        using var wrongApp = Updater("1.0.0", signed, file, out _, app: "org.other");
        Assert.Equal(UpdateError.WrongApp, (await Assert.ThrowsAsync<UpdateException>(() => wrongApp.CheckAsync(Ct))).Error);

        using var below = Updater("1.0.0", UpdateManifest.Sign(Release("3.0.0", file, min: "2.0.0"), Key.PrivateKey), file, out _);
        Assert.Equal(UpdateError.BelowMinimum, (await Assert.ThrowsAsync<UpdateException>(() => below.CheckAsync(Ct))).Error);

        using var none = Updater("1.0.0", UpdateManifest.Sign(Release("2.0.0", file, target: "other"), Key.PrivateKey), file, out _);
        Assert.Equal(UpdateError.NoFileForThisSystem, (await Assert.ThrowsAsync<UpdateException>(() => none.CheckAsync(Ct))).Error);
    }

    [Fact]
    public async Task ADownloadWhoseHashDiffersIsDeletedAndRefused()
    {
        var file = "genuine bytes"u8.ToArray();
        using var u = Updater("1.0.0", UpdateManifest.Sign(Release("2.0.0", file), Key.PrivateKey), file, out var handler);
        await u.CheckAsync(Ct);
        handler.File = "forged  bytes"u8.ToArray(); // same length, other content
        Assert.Equal(UpdateError.DownloadMismatch, (await Assert.ThrowsAsync<UpdateException>(() => u.DownloadAsync(null, Ct))).Error);
        Assert.Empty(Directory.GetFiles(Path.Combine(_dir, "dl")));
        Assert.Equal(UpdateError.WrongState, (await Assert.ThrowsAsync<UpdateException>(() => u.ApplyAsync(Ct))).Error);
    }

    [Fact]
    public async Task AnInterruptedDownloadResumesWithARangeRequest()
    {
        var file = new byte[200_000];
        RandomNumberGenerator.Fill(file);
        using var u = Updater("1.0.0", UpdateManifest.Sign(Release("2.0.0", file), Key.PrivateKey), file, out var handler);
        await u.CheckAsync(Ct);
        handler.StopAfter = 70_000; // the first try gets 70 000 bytes, short of the size
        await Assert.ThrowsAsync<UpdateException>(() => u.DownloadAsync(null, Ct));
        handler.StopAfter = -1;
        await u.DownloadAsync(null, Ct);
        Assert.Equal(UpdateState.Ready, u.State);
        Assert.Equal("70000", handler.Ranges.Last());
    }

    [Fact]
    public async Task ManagedInstallationsSayWhoUpdatesThem()
    {
        var file = new byte[] { 1 };
        var handler = new Handler(UpdateManifest.Sign(Release("2.0.0", file, target: "managed"), Key.PrivateKey), file);
        using var u = new AppUpdater(new AppUpdaterOptions { ManifestUrl = "http://updates.test/update.json", PublicKey = Key.PublicKey, CurrentVersion = "1.0.0", HttpClient = new HttpClient(handler), DownloadFolder = _dir, Applier = new ManagedApplier("apt, with the newer .deb") });
        Assert.Equal("apt, with the newer .deb", u.ManagedBy);
        await u.CheckAsync(Ct);
        await u.DownloadAsync(null, Ct);
        Assert.Equal(UpdateError.ManagedElsewhere, (await Assert.ThrowsAsync<UpdateException>(() => u.ApplyAsync(Ct))).Error);
    }

    [Fact]
    public async Task AppImageIsReplacedByRenameAndRelaunched()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // AppImages are Linux files
        }

        var image = Path.Combine(_dir, "App.AppImage");
        File.WriteAllText(image, "old");
        File.SetUnixFileMode(image, (UnixFileMode)0b111_101_101);
        var update = Path.Combine(_dir, "new.bin");
        File.WriteAllText(update, "new");
        string? launched = null;
        var exited = false;
        await new AppImageApplier(image, (script, args) => launched = args[0]).ApplyAsync(update, "2.0.0", () => exited = true, Ct);
        Assert.Equal("new", File.ReadAllText(image));
        Assert.Equal(image, launched);
        Assert.True(exited);
        Assert.True((File.GetUnixFileMode(image) & UnixFileMode.UserExecute) != 0);
        Assert.Equal(["App.AppImage"], Directory.GetFiles(_dir).Select(Path.GetFileName).Where(n => n!.StartsWith("App", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AFailedAppImageApplyLeavesTheOldOneRunnable()
    {
        var image = Path.Combine(_dir, "App.AppImage");
        File.WriteAllText(image, "old");
        await Assert.ThrowsAsync<FileNotFoundException>(() => new AppImageApplier(image, (_, _) => { }).ApplyAsync(Path.Combine(_dir, "missing"), "2.0.0", () => { }, Ct));
        Assert.Equal("old", File.ReadAllText(image));
        Assert.Single(Directory.GetFiles(_dir, "App*"));
    }

    private string Folder(string name, params (string Path, string Text)[] files)
    {
        var dir = Path.Combine(_dir, name);
        foreach (var (path, text) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, path))!);
            File.WriteAllText(Path.Combine(dir, path), text);
        }

        return dir;
    }

    [Fact]
    public void WindowsSwapReplacesTheFolderKeepsTheUninstallerAndStartsTheNewProgram()
    {
        var install = Folder("install", ("app.exe", "old"), ("uninstall.ps1", "bye"), ("old-only.dll", "x"));
        var staging = Folder("staging", ("app.exe", "new"), ("lib.dll", "l"));
        string? started = null;
        Assert.True(UpdateHelper.Swap(0, install, staging, install + ".old", "app.exe", Path.Combine(install, "app.exe"), TimeSpan.Zero, (exe, _) => started = exe));
        Assert.Equal("new", File.ReadAllText(Path.Combine(install, "app.exe")));
        Assert.Equal("bye", File.ReadAllText(Path.Combine(install, "uninstall.ps1")));
        Assert.False(File.Exists(Path.Combine(install, "old-only.dll")));
        Assert.Equal(Path.Combine(install, "app.exe"), started);
        Assert.False(Directory.Exists(install + ".old"));
    }

    [Fact]
    public void WindowsSwapPutsTheOldFolderBackWhenTheNewOneCannotBeMoved()
    {
        var install = Folder("install", ("app.exe", "old"));
        string? started = null;
        Assert.False(UpdateHelper.Swap(0, install, Path.Combine(_dir, "no-such-staging"), install + ".old", "app.exe", "", TimeSpan.Zero, (exe, _) => started = exe));
        Assert.Equal("old", File.ReadAllText(Path.Combine(install, "app.exe")));
        Assert.NotNull(started);
    }

    [Fact]
    public void HelperModeIsRecognisedOnlyForItsExactArguments()
    {
        Assert.False(UpdateHelper.TryRun(["app"]));
        Assert.False(UpdateHelper.TryRun(["app", "--other", "1", "a", "b", "c", "d", "e", "f"]));
        Assert.False(UpdateHelper.TryRun(["app", UpdateHelper.Flag, "1"]));
    }

    [Fact]
    public void ZipExtractionRefusesEntriesOutsideTheFolder()
    {
        var zip = Path.Combine(_dir, "evil.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using var s = z.CreateEntry("../escape.txt").Open();
            s.WriteByte(1);
        }

        Assert.Throws<InvalidDataException>(() => UpdateZip.Extract(zip, Path.Combine(_dir, "out")));
        Assert.False(File.Exists(Path.Combine(_dir, "escape.txt")));
    }

    [Fact]
    public void ZipExtractionSkipsAppleDoubleMetadataButKeepsOrdinaryFiles()
    {
        var zip = Path.Combine(_dir, "ditto.zip");
        byte[] appleDouble = [0x00, 0x05, 0x16, 0x07, 0, 2, 0, 0, 1, 2, 3];
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (var (name, bytes) in new (string, byte[])[]
            {
                ("My.app/Contents/MacOS/app", "bin"u8.ToArray()),
                ("__MACOSX/My.app/Contents/MacOS/._app", appleDouble),
                ("My.app/Contents/MacOS/._app", appleDouble),
                ("My.app/Contents/Resources/._notes", "plain text"u8.ToArray()),
            })
            {
                using var s = z.CreateEntry(name).Open();
                s.Write(bytes);
            }
        }

        var output = Path.Combine(_dir, "ditto-out");
        UpdateZip.Extract(zip, output);
        Assert.Equal("bin", File.ReadAllText(Path.Combine(output, "My.app/Contents/MacOS/app")));
        Assert.False(File.Exists(Path.Combine(output, "My.app/Contents/MacOS/._app")));
        Assert.False(Directory.Exists(Path.Combine(output, "__MACOSX")));
        Assert.Equal("plain text", File.ReadAllText(Path.Combine(output, "My.app/Contents/Resources/._notes")));
    }

    [Fact]
    public async Task MacBundleOfAnotherTeamIsRefusedAndTheRunningOneUntouched()
    {
        var bundle = Folder("My.app", ("Contents/MacOS/app", "old"));
        var zip = Path.Combine(_dir, "mac.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using var w = new StreamWriter(z.CreateEntry("My.app/Contents/MacOS/app").Open());
            w.Write("new");
        }

        string? Fake(string tool, string[] a) => a[0] == "-dv" ? (a[^1] == bundle ? "TeamIdentifier=AAAA\n" : "TeamIdentifier=BBBB\n") + "\nexit=0" : "\nexit=0";
        var applier = new MacApplier(bundle, (_, _) => throw new InvalidOperationException("must not relaunch"), Fake);
        Assert.Equal(UpdateError.InstallRefused, (await Assert.ThrowsAsync<UpdateException>(() => applier.ApplyAsync(zip, "2.0.0", () => { }, Ct))).Error);
        Assert.Equal("old", File.ReadAllText(Path.Combine(bundle, "Contents/MacOS/app")));

        // The same team installs.
        string? Same(string tool, string[] a) => a[0] == "-dv" ? "TeamIdentifier=AAAA\n\nexit=0" : "\nexit=0";
        string[]? relaunched = null;
        await new MacApplier(bundle, (_, a) => relaunched = a, Same).ApplyAsync(zip, "2.0.0", () => { }, Ct);
        Assert.Equal("new", File.ReadAllText(Path.Combine(bundle, "Contents/MacOS/app")));
        Assert.Equal(bundle, relaunched![0]);
    }

    [Fact]
    public void MacAndMsixIdentitiesAreReadFromPaths()
    {
        Assert.Equal("/Apps/My.app", MacApplier.BundleOf("/Apps/My.app/Contents/MacOS/my"));
        Assert.Null(MacApplier.BundleOf("/usr/bin/my"));
        Assert.Null(MacApplier.TeamOf("TeamIdentifier=not set\n"));
        Assert.Equal("ABCDE12345", MacApplier.TeamOf("Identifier=x\nTeamIdentifier=ABCDE12345\n"));
        Assert.Equal("Org.App_8wekyb3d8bbwe", MsixApplier.FamilyName(@"C:\Program Files\WindowsApps\Org.App_2.0.0.0_x64__8wekyb3d8bbwe\app.exe"));
        Assert.Null(MsixApplier.FamilyName(@"C:\Users\me\app.exe"));
    }

    [Fact]
    public async Task AManagedInstallationIsOfferedANewerReleaseItCannotApply()
    {
        var file = new byte[] { 1 };
        var handler = new Handler(UpdateManifest.Sign(Release("2.0.0", file, target: "appimage"), Key.PrivateKey), file);
        using var u = new AppUpdater(new AppUpdaterOptions { ManifestUrl = "http://updates.test/update.json", PublicKey = Key.PublicKey, CurrentVersion = "1.0.0", HttpClient = new HttpClient(handler), DownloadFolder = _dir, Applier = new ManagedApplier("apt") });
        Assert.Equal("2.0.0", (await u.CheckAsync(Ct))?.Version);
        Assert.Equal(UpdateError.ManagedElsewhere, (await Assert.ThrowsAsync<UpdateException>(() => u.DownloadAsync(null, Ct))).Error);
        Assert.Equal(0, handler.FileRequests);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task AFileOfAnotherSizeThanTheManifestSaysIsAMismatch(int delta)
    {
        var file = new byte[] { 1, 2, 3, 4 };
        var listed = new byte[file.Length + delta];
        using var u = Updater("1.0.0", UpdateManifest.Sign(Release("2.0.0", listed), Key.PrivateKey), file, out _);
        await u.CheckAsync(Ct);
        Assert.Equal(UpdateError.DownloadMismatch, (await Assert.ThrowsAsync<UpdateException>(() => u.DownloadAsync(null, Ct))).Error);
        Assert.Empty(Directory.GetFiles(Path.Combine(_dir, "dl")));
    }
}
