using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using OneApp.Cli;
using OneApp.Cli.Packaging;

namespace OneApp.Cli.Tests;

public sealed class PackagingTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oneapp-cli-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static DebControl Control(string description = "A test app") =>
        new("demo-app", "1.2.3", "amd64", "Someone <someone@example.org>", description, ["libc6 (>= 2.31)", "libvulkan1"], ["xdg-desktop-portal"], Homepage: "https://example.org");

    // ---- deb ----

    [Fact]
    public void DebIsAnArArchiveOfDebianBinaryControlAndData()
    {
        var path = Path.Combine(_dir, "demo.deb");
        var payload = new byte[3000];
        new Random(1).NextBytes(payload);
        var files = new List<PackageEntry>
        {
            PackageEntry.Bytes("usr/lib/demo-app/demo", payload, (UnixFileMode)0b111_101_101),
            PackageEntry.Link("usr/bin/demo-app", "../lib/demo-app/demo"),
        };
        DebPackage.Write(path, Control(), files, mtime: 1_700_000_000);

        var bytes = File.ReadAllBytes(path);
        Assert.Equal("!<arch>\n", Encoding.ASCII.GetString(bytes, 0, 8));
        var members = ReadAr(bytes);
        Assert.Equal(["debian-binary", "control.tar.gz", "data.tar.gz"], members.Select(m => m.Name));
        Assert.Equal("2.0\n", Encoding.ASCII.GetString(members[0].Data));

        var control = ReadTar(Gunzip(members[1].Data));
        Assert.Equal(["./control", "./md5sums"], control.Select(t => t.Name));
        var text = Encoding.UTF8.GetString(control[0].Data);
        Assert.StartsWith("Package: demo-app\nVersion: 1.2.3\nArchitecture: amd64\nMaintainer: Someone <someone@example.org>\n", text);
        Assert.Contains("Depends: libc6 (>= 2.31), libvulkan1\n", text);
        Assert.Contains("Recommends: xdg-desktop-portal\n", text);
        Assert.Contains("Installed-Size: 3\n", text);
        Assert.Contains("Description: A test app\n", text);
        Assert.Matches("^[0-9a-f]{32}  usr/lib/demo-app/demo\n$", Encoding.ASCII.GetString(control[1].Data));

        var data = ReadTar(Gunzip(members[2].Data));
        Assert.Equal(["./usr", "./usr/bin", "./usr/bin/demo-app", "./usr/lib", "./usr/lib/demo-app", "./usr/lib/demo-app/demo"], data.Select(t => t.Name.TrimEnd('/')));
        var exe = data.Single(t => t.Name.EndsWith("/demo", StringComparison.Ordinal));
        Assert.Equal(payload, exe.Data);
        Assert.Equal(0b111_101_101, exe.Mode);
        Assert.Equal('2', data.Single(t => t.Name.EndsWith("demo-app", StringComparison.Ordinal) && t.Name.Contains("/bin/", StringComparison.Ordinal)).Type);
        Assert.All(data, t => Assert.Equal("root", t.Owner));
    }

    [Fact]
    public void ControlDescriptionContinuationLinesAreIndentedAndBlankOnesAreADot()
    {
        var text = DebPackage.ControlText(Control("Short line\nSecond paragraph\n\nThird"), 1);
        Assert.Contains("Description: Short line\n Second paragraph\n .\n Third\n", text);
    }

    [Fact]
    public void LongPathsSplitAcrossTheTarPrefixField()
    {
        var path = "usr/lib/demo-app/" + string.Join('/', Enumerable.Repeat("a-long-folder-name", 6)) + "/file.bin";
        Assert.True(path.Length > 100);
        var ms = new MemoryStream();
        var tar = new TarWriter(ms, 0);
        tar.Write(PackageEntry.Bytes(path, [1, 2, 3]));
        tar.Finish();
        var entry = Assert.Single(ReadTar(ms.ToArray()));
        Assert.Equal("./" + path, entry.Name);
        Assert.Equal([1, 2, 3], entry.Data);
    }

    [Fact]
    public void ATarPathWithNoPossibleSplitIsRejected()
    {
        var tar = new TarWriter(new MemoryStream(), 0);
        var ex = Assert.Throws<CliException>(() => tar.Write(PackageEntry.Bytes(new string('x', 120), [1])));
        Assert.Equal("path_too_long", ex.Code);
    }

    [Theory]
    [InlineData("My App", "my-app")]
    [InlineData("shelldemo", "shelldemo")]
    [InlineData("Demo_App+2", "demo-app+2")]
    public void PackageNamesFollowPolicy(string input, string expected) => Assert.Equal(expected, DebPackage.PackageName(input));

    [Theory]
    [InlineData("abc")]
    [InlineData("1 0")]
    [InlineData("")]
    public void BadVersionsAreRejected(string v) => Assert.Equal("bad_version", Assert.Throws<CliException>(() => DebPackage.CheckVersion(v)).Code);

    [Fact]
    public void DependenciesComeFromNeededLibrariesAndRunTimeOnes()
    {
        var (depends, recommends) = Packager.Resolve(["libc.so.6", "libm.so.6", "libz.so.1", "libstdc++.so.6"], (2, 34), "libfoo1 (>= 1.0), libbar2");
        Assert.Equal(
            ["libc6 (>= 2.34)", "libstdc++6", "libvulkan1", "libwayland-client0", "libx11-6", "libxkbcommon0", "zlib1g", "libfoo1 (>= 1.0)", "libbar2"],
            depends);
        Assert.Contains("xdg-desktop-portal", recommends);
        // The runtime's optional tracing library is neither a dependency nor an error, whichever name the distribution gives it.
        var (traced, _) = Packager.Resolve(["libc.so.6", "liblttng-ust.so.0", "liblttng-ust.so.1"], (2, 34), null);
        Assert.DoesNotContain(traced, d => d.Contains("lttng", StringComparison.Ordinal));

        var ex = Assert.Throws<CliException>(() => Packager.Resolve(["libmystery.so.3"], null, null));
        Assert.Equal("unknown_library", ex.Code);
    }

    [Fact]
    public void ProgramsAboveTheGlibcBaselineGetAWarning()
    {
        Assert.Null(Packager.FloorWarning(null));
        Assert.Null(Packager.FloorWarning((2, 34)));
        Assert.Null(Packager.FloorWarning((2, 17)));
        Assert.Contains("glibc 2.43", Packager.FloorWarning((2, 43)));
        Assert.Contains("OneAppGlibcCompat", Packager.FloorWarning((2, 38)));
    }

    [Fact]
    public void ElfReaderFindsNeededLibrariesInASystemBinary()
    {
        var sh = File.Exists("/bin/sh") ? Path.GetFullPath("/bin/sh") : null;
        if (sh is null || ElfInfo.Read(sh) is not { } info)
        {
            Assert.Skip("no 64-bit ELF /bin/sh on this machine");
            return;
        }

        Assert.Contains("libc.so.6", info.Needed);
        Assert.NotNull(info.GlibcVersion);
        Assert.Null(ElfInfo.Parse("not an elf file at all, just text and more text and more text and more text....."u8.ToArray()));
    }

    [Theory]
    [InlineData("", "d41d8cd98f00b204e9800998ecf8427e")]
    [InlineData("abc", "900150983cd24fb0d6963f7d28e17f72")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345678901234567890", "57edf4a22be3c955ac49da2e2107b67a")]
    public void Md5MatchesTheRfcVectors(string text, string expected) =>
        Assert.Equal(expected, Convert.ToHexStringLower(Md5.Hash(new MemoryStream(Encoding.ASCII.GetBytes(text)))));

    // ---- desktop entry ----

    [Fact]
    public void DesktopEntryAsksLaunchersForAnActivationToken()
    {
        var text = Installer.DesktopEntry("org.example.Demo", new Dictionary<string, string>(), "/usr/bin/demo", hasIcon: false);
        Assert.Contains("\nStartupNotify=true\n", text);
        Assert.Contains("\nStartupWMClass=org.example.Demo\n", text);
    }

    [Fact]
    public void DesktopEntryEscapesValuesAndQuotesTheExec()
    {
        var p = new Dictionary<string, string> { ["OneAppName"] = "Back\\slash\nName", ["OneAppComment"] = "Line one\nline two", ["OneAppCategories"] = "Utility" };
        var text = Installer.DesktopEntry("org.example.Demo", p, "/opt/my app/100% $demo", hasIcon: true);
        Assert.Contains("Name=Back\\\\slash\\nName\n", text);
        Assert.Contains("Comment=Line one\\nline two\n", text);
        Assert.Contains("Exec=\"/opt/my app/100%% \\\\$demo\" %U\n", text);
        Assert.Contains("Icon=org.example.Demo\n", text);
        Assert.Contains("Categories=Utility;\n", text);
        Assert.StartsWith("[Desktop Entry]\nType=Application\n", text);
    }

    [Theory]
    [InlineData("/usr/bin/demo", "/usr/bin/demo")]
    [InlineData("/opt/a b/demo", "\"/opt/a b/demo\"")]
    [InlineData("/opt/100%/demo", "/opt/100%%/demo")]
    [InlineData("/opt/q\"uote", "\"/opt/q\\\\\"uote\"")]
    public void ExecQuoteFollowsTheDesktopEntrySpec(string path, string expected) => Assert.Equal(expected, Installer.ExecQuote(path));

    [Fact]
    public void AppImageDesktopEntryCarriesTheVersion()
    {
        var text = Packager.AppImageDesktop("org.example.Demo", new() { ["OneAppName"] = "Demo" }, "demo", "2.0.1", hasIcon: true);
        Assert.EndsWith("X-AppImage-Version=2.0.1\n", text);
        Assert.Contains("Exec=demo %U\n", text);
    }

    // ---- squashfs ----

    [Fact]
    public void SquashfsImageIsReadBackByUnsquashfs()
    {
        if (Which("unsquashfs") is not { } tool)
        {
            Assert.Skip("unsquashfs is not installed");
            return;
        }

        var big = new byte[300_000];
        new Random(7).NextBytes(big);
        var text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("compressible line\n", 5000)));
        var entries = new List<PackageEntry>
        {
            PackageEntry.Bytes("AppRun", "#!/bin/sh\n"u8.ToArray(), (UnixFileMode)0b111_101_101),
            PackageEntry.Bytes("usr/bin/prog", big, (UnixFileMode)0b111_101_101),
            PackageEntry.Bytes("usr/share/text.txt", text),
            PackageEntry.Bytes("usr/share/empty", []),
            PackageEntry.Dir("usr/share/emptydir"),
        };
        for (var i = 0; i < 600; i++)
        {
            entries.Add(PackageEntry.Bytes($"usr/many/file-{i:D4}", Encoding.ASCII.GetBytes("n" + i)));
        }

        var image = Path.Combine(_dir, "image.squashfs");
        using (var fs = new FileStream(image, FileMode.Create, FileAccess.ReadWrite))
        {
            SquashfsWriter.Write(fs, entries, 1_700_000_000);
        }

        Assert.Equal(0, new FileInfo(image).Length % 4096);
        var outDir = Path.Combine(_dir, "unpacked");
        var (code, output) = Run(tool, "-d", outDir, image);
        Assert.True(code == 0, output);
        Assert.Equal(big, File.ReadAllBytes(Path.Combine(outDir, "usr/bin/prog")));
        Assert.Equal(text, File.ReadAllBytes(Path.Combine(outDir, "usr/share/text.txt")));
        Assert.Empty(File.ReadAllBytes(Path.Combine(outDir, "usr/share/empty")));
        Assert.True(Directory.Exists(Path.Combine(outDir, "usr/share/emptydir")));
        Assert.Equal("n599", File.ReadAllText(Path.Combine(outDir, "usr/many/file-0599")));
        Assert.Equal(600, Directory.GetFiles(Path.Combine(outDir, "usr/many")).Length);
        if (!OperatingSystem.IsWindows())
        {
            Assert.NotEqual(UnixFileMode.None, File.GetUnixFileMode(Path.Combine(outDir, "AppRun")) & UnixFileMode.UserExecute);
        }
    }

    // ---- helpers ----

    private sealed record ArMember(string Name, byte[] Data);

    private sealed record TarEntry(string Name, byte[] Data, int Mode, char Type, string Owner);

    private static List<ArMember> ReadAr(byte[] bytes)
    {
        var list = new List<ArMember>();
        var at = 8;
        while (at < bytes.Length)
        {
            var header = Encoding.ASCII.GetString(bytes, at, 60);
            Assert.Equal("`\n", header[58..]);
            var size = int.Parse(header[48..58].Trim());
            list.Add(new ArMember(header[..16].Trim().TrimEnd('/'), bytes[(at + 60)..(at + 60 + size)]));
            at += 60 + size + (size % 2);
        }

        return list;
    }

    private static byte[] Gunzip(byte[] data)
    {
        using var z = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        var ms = new MemoryStream();
        z.CopyTo(ms);
        return ms.ToArray();
    }

    private static List<TarEntry> ReadTar(byte[] tar)
    {
        var list = new List<TarEntry>();
        var at = 0;
        while (at + 512 <= tar.Length && tar[at] != 0)
        {
            var h = tar.AsSpan(at, 512);
            static string Field(ReadOnlySpan<byte> s) => Encoding.UTF8.GetString(s[..(s.IndexOf((byte)0) is var n and >= 0 ? n : s.Length)]);
            var name = Field(h[..100]);
            var prefix = Field(h.Slice(345, 155));
            if (prefix.Length > 0)
            {
                name = prefix + "/" + name;
            }

            Assert.Equal("ustar", Field(h.Slice(257, 6)));
            var size = Convert.ToInt32(Field(h.Slice(124, 12)), 8);
            var mode = Convert.ToInt32(Field(h.Slice(100, 8)), 8);

            // The checksum is the sum of all header bytes with the checksum field read as spaces.
            long sum = 0;
            for (var i = 0; i < 512; i++)
            {
                sum += i is >= 148 and < 156 ? ' ' : h[i];
            }

            Assert.Equal(sum, Convert.ToInt64(Field(h.Slice(148, 8)).Trim(), 8));
            list.Add(new TarEntry(name, tar[(at + 512)..(at + 512 + size)], mode, (char)h[156], Field(h.Slice(265, 32))));
            at += 512 + (size + 511) / 512 * 512;
        }

        return list;
    }

    private static string? Which(string tool) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Select(d => Path.Combine(d, tool)).FirstOrDefault(File.Exists);

    private static (int Code, string Output) Run(string tool, params string[] args)
    {
        var start = new ProcessStartInfo(tool) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args)
        {
            start.ArgumentList.Add(a);
        }

        using var p = Process.Start(start)!;
        var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, o);
    }
}
