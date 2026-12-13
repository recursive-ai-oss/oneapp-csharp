using OneApp.Rendering;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// Installed fonts on pages: families by name, collection faces, per-script fallback, the language picking Han forms, generic keywords and the
/// switch. The fonts are built in the tests and handed to the app as its font folders, so nothing depends on what the machine has installed.
/// </summary>
public sealed class SystemFontTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oneapp-fonts-" + Guid.NewGuid().ToString("N"));

    public SystemFontTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private static readonly (int, int)[] Latin = [(0x41, 0x5A), (0x61, 0x7A)];
    private static readonly (int, int)[] Han = [(0x65E5, 0x65E5), (0x672C, 0x672C), (0x4E2D, 0x4E2D)];

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static AppHost Host(string html, string[]? folders, bool systemFonts = true) =>
        AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 600, Height = 200, SystemFonts = systemFonts, SystemFontFolders = folders });

    private static float Width(AppHost host, string id)
    {
        host.Step(0);
        return host.BoundsOf(id)!.Value.W;
    }

    private static string Span(string id, string family, string text, string attrs = "") =>
        $"<span id={id} {attrs} style=\"display:inline-block;font-size:20px;font-family:{family}\">{text}</span>";

    [Fact]
    public void AnInstalledFamilyIsFoundByName()
    {
        Write("alpha.ttf", TestFonts.Font(new("Test Alpha", Latin)));
        var html = Span("a", "'Test Alpha', serif", "ABC");

        using var on = Host(html, [_dir]);
        Assert.Equal(60, Width(on, "a"), 0.5);

        using var off = Host(html, [_dir], systemFonts: false);
        Assert.NotEqual(60, Width(off, "a"), 1);
    }

    [Fact]
    public void ACollectionFaceIsFoundByName()
    {
        Write("han.ttc", TestFonts.Collection(new("Test Han JP", Han, Advance: 1000), new("Test Han SC", Han, Advance: 500)));
        using var host = Host(Span("sc", "'Test Han SC', serif", "日") + Span("jp", "'Test Han JP', serif", "日"), [_dir]);
        Assert.Equal(10, Width(host, "sc"), 0.5);
        Assert.Equal(20, Width(host, "jp"), 0.5);
    }

    [Fact]
    public void ACharacterNoListedFamilyHasComesFromAnInstalledFontForItsScript()
    {
        Write("ar.ttf", TestFonts.Font(new("Test Arabic Text", [(0x0627, 0x064A)], Advance: 800)));
        Write("th.ttf", TestFonts.Font(new("Test Thai Text", [(0x0E01, 0x0E2E)], Advance: 600)));
        var html = Span("ar", "sans-serif", "اب") + Span("th", "sans-serif", "กข");

        using var on = Host(html, [_dir]);
        Assert.Equal(32, Width(on, "ar"), 0.5);
        Assert.Equal(24, Width(on, "th"), 0.5);

        using var off = Host(html, [_dir], systemFonts: false);
        Assert.NotEqual(32, Width(off, "ar"), 0.5);
    }

    [Fact]
    public void TheLanguagePicksTheForms()
    {
        Write("cjk.ttc", TestFonts.Collection(
            new("Noto Sans CJK JP", Han, Advance: 1000),
            new("Noto Sans CJK SC", Han, Advance: 500),
            new("Noto Sans CJK KR", Han, Advance: 250)));
        var html = "<p id=none>x</p>" + Span("ja", "serif", "日", "lang=ja") + Span("sc", "serif", "日", "lang=zh-Hans") + Span("cn", "serif", "日", "lang=zh-CN") + Span("kr", "serif", "日", "lang=ko");
        using var host = Host(html, [_dir]);
        Assert.Equal(20, Width(host, "ja"), 0.5);
        Assert.Equal(10, Width(host, "sc"), 0.5);
        Assert.Equal(10, Width(host, "cn"), 0.5);
        Assert.Equal(5, Width(host, "kr"), 0.5);
    }

    [Fact]
    public void SystemUiMapsToTheInstalledInterfaceFont()
    {
        foreach (var name in new[] { "Segoe UI", "Helvetica Neue", "Roboto", "Cantarell" })
        {
            Write(name + ".ttf", TestFonts.Font(new(name, Latin, Advance: 700)));
        }

        var html = Span("a", "system-ui", "ABC");
        using var on = Host(html, [_dir]);
        Assert.Equal(42, Width(on, "a"), 0.5);

        using var off = Host(html, [_dir], systemFonts: false);
        Assert.NotEqual(42, Width(off, "a"), 0.5);
    }

    [Fact]
    public void SystemUiOnApplePlatformsIsTheSystemFontNotHelveticaNeue()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsIOS())
        {
            Assert.Skip("the system font's name is Apple's");
        }

        // The system interface font is installed as "System Font" (SFNS.ttf); Helvetica Neue is only what an older system has.
        Write("Helv.ttf", TestFonts.Font(new("Helvetica Neue", Latin, Advance: 700)));
        Write("Sys.ttf", TestFonts.Font(new("System Font", Latin, Advance: 500)));
        using var host = Host(Span("a", "system-ui", "ABC"), [_dir]);
        Assert.Equal(30, Width(host, "a"), 0.5);
    }

    [Fact]
    public void SystemUiWithoutInstalledFontsDrawsAsThePackagedFontsDo()
    {
        var empty = Path.Combine(_dir, "empty");
        Directory.CreateDirectory(empty);
        var html = Span("a", "system-ui", "ABC") + Span("b", "sans-serif", "ABC");
        using var host = Host(html, [empty]);
        Assert.Equal(Width(host, "b"), Width(host, "a"), 0.01);
    }

    [Fact]
    public void ThePackagedFontsStillWinOverAnInstalledFontOfTheSameName()
    {
        Write("lib.ttf", TestFonts.Font(new("Liberation Sans", Latin, Advance: 100)));
        var html = Span("a", "'Liberation Sans'", "ABC");
        using var on = Host(html, [_dir]);
        using var off = Host(html, null, systemFonts: false);
        Assert.Equal(Width(off, "a"), Width(on, "a"), 0.01);
    }

    [Fact]
    public void TheEnvironmentSwitchTurnsThemOff()
    {
        Write("alpha.ttf", TestFonts.Font(new("Test Alpha", Latin)));
        var html = Span("a", "'Test Alpha', serif", "ABC");
        var old = Environment.GetEnvironmentVariable("ONEAPP_SYSTEM_FONTS");
        try
        {
            Environment.SetEnvironmentVariable("ONEAPP_SYSTEM_FONTS", "off");
            using var host = Host(html, [_dir]);
            Assert.NotEqual(60, Width(host, "a"), 1);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ONEAPP_SYSTEM_FONTS", old);
        }
    }

    [Fact]
    public void TheIndexReadsFacesWithoutLoadingFonts()
    {
        Write("deep/er/x.ttc", TestFonts.Collection(new("Fam One", Latin, Weight: 700, LegacyFamily: "Fam One Bold"), new("Fam Two", Latin, Italic: true)));
        Write("notes.txt", "not a font"u8.ToArray());
        Write("broken.ttf", [0, 1, 0, 0, 0, 5, 0, 0]);
        var index = new SystemFontIndex([_dir]);
        Assert.Equal(2, index.FaceCount);
        Assert.Equal(["Fam One", "Fam One Bold", "Fam Two"], index.Families());
        var one = index.GetFaces("Fam One Bold");
        Assert.Single(one);
        Assert.Equal(700, one[0].Weight);
        Assert.Equal(0, one[0].FaceIndex);
        Assert.Equal(1, index.GetFaces("fam two")[0].FaceIndex);
        Assert.Equal(OneRender.Style.FontStyleKind.Italic, index.GetFaces("Fam Two")[0].Style);
        Assert.NotNull(index.FindByName("FamTwo-400"));
        Assert.Same(index.GetFaces("Fam Two")[0], index.GetFaces("Fam Two")[0]);
    }

    [Fact]
    public void AFaceWhoseOnlyItalicMarkIsTheHeadTablesIsItalic()
    {
        // iOS's Helvetica Neue Medium Italic carries the italic bit in head.macStyle but not in OS/2; read as upright it would be chosen for upright medium text.
        Write("m.ttc", TestFonts.Collection(new("Fam Med", Latin, Weight: 500), new("Fam Med", Latin, Weight: 500, HeadItalicOnly: true)));
        var faces = new SystemFontIndex([_dir]).GetFaces("Fam Med");
        Assert.Equal(2, faces.Count);
        Assert.Equal(OneRender.Style.FontStyleKind.Normal, faces[0].Style);
        Assert.Equal(OneRender.Style.FontStyleKind.Italic, faces[1].Style);
    }

    [Fact]
    public void AFaceWhoseOnlyItalicMarkIsItsStyleNameIsItalic()
    {
        // iOS's Helvetica Neue Medium Italic has no italic bit in OS/2 or head and no italic angle; only the name says "Medium Italic".
        Write("n.ttc", TestFonts.Collection(new("Fam Name", Latin, Weight: 500, StyleName: "Medium"), new("Fam Name", Latin, Weight: 500, StyleName: "Medium Italic")));
        var faces = new SystemFontIndex([_dir]).GetFaces("Fam Name");
        Assert.Equal(OneRender.Style.FontStyleKind.Normal, faces[0].Style);
        Assert.Equal(OneRender.Style.FontStyleKind.Italic, faces[1].Style);
    }

    [Fact]
    public void FallbackSearchesByCoverageWhenNoKnownFamilyIsInstalled()
    {
        Write("a.ttf", TestFonts.Font(new("Odd Face Alpha", [(0x0900, 0x097F)])));
        Write("b.ttf", TestFonts.Font(new("Odd Face Bravo", [(0x0980, 0x09FF)])));
        var index = new SystemFontIndex([_dir]);
        Assert.Equal("Odd Face Alpha", index.Describe(0x0915, null)!.Value.Family);
        Assert.Equal("Odd Face Bravo", index.Describe(0x0995, null)!.Value.Family);
        Assert.Null(index.Describe(0x0E01, null));
    }

    [Fact]
    public void KanaAndHangulChooseTheirOwnLanguageWhateverTheTag()
    {
        Write("cjk.ttc", TestFonts.Collection(new("Noto Sans CJK JP", [(0x3042, 0x3042)]), new("Noto Sans CJK KR", [(0xAC00, 0xAC00)]), new("Noto Sans CJK SC", [(0x3042, 0x3042), (0xAC00, 0xAC00)])));
        var index = new SystemFontIndex([_dir]);
        Assert.Equal("Noto Sans CJK JP", index.Describe(0x3042, "zh-Hans")!.Value.Family);
        Assert.Equal("Noto Sans CJK KR", index.Describe(0xAC00, "zh-Hans")!.Value.Family);
    }

    [Fact]
    public void FontconfigDirectoriesAndIncludesAreReadAsData()
    {
        var fonts = Path.Combine(_dir, "fonts-a");
        var more = Path.Combine(_dir, "fonts-b");
        var conf = Path.Combine(_dir, "conf.d");
        Directory.CreateDirectory(conf);
        File.WriteAllText(Path.Combine(_dir, "fonts.conf"), $"<?xml version=\"1.0\"?>\n<!DOCTYPE fontconfig SYSTEM \"urn:fontconfig:fonts.dtd\">\n<fontconfig><dir>{fonts}</dir><include ignore_missing=\"yes\">{conf}</include><include ignore_missing=\"yes\">/nonexistent/x.conf</include></fontconfig>");
        File.WriteAllText(Path.Combine(conf, "10-extra.conf"), $"<fontconfig><dir prefix=\"xdg\">fonts-c</dir><dir>{more}</dir></fontconfig>");
        var dirs = new List<string>();
        FontFolders.ParseConfig(Path.Combine(_dir, "fonts.conf"), dirs, "/xdg", "/users/u", [], 0);
        Assert.Equal([fonts, Path.Combine("/xdg", "fonts-c"), more], dirs);
    }

    [Fact]
    public void DesktopFontChoicesAreReadFromTheSettingsFiles()
    {
        File.WriteAllText(Path.Combine(_dir, "kdeglobals"), "[General]\nfont=Fira Sans,10,-1,5,50,0,0,0,0,0\nfixed=Fira Code,10,-1,5,50,0,0,0,0,0\n[Other]\nfont=No\n");
        Assert.Equal(("Fira Sans", "Fira Code"), FontFolders.ReadDesktopFonts(_dir));
    }

    [Fact]
    public void AndroidFallbackOrderAndLanguageChooseTheFace()
    {
        Write("fonts/CJKjp.ttf", TestFonts.Font(new("Droid Han JP", Han)));
        Write("fonts/CJKsc.ttf", TestFonts.Font(new("Droid Han SC", Han)));
        var xml = Path.Combine(_dir, "fonts.xml");
        File.WriteAllText(xml, "<familyset version=\"23\"><family name=\"sans-serif\"><font weight=\"400\">Roboto.ttf</font></family>"
            + "<family lang=\"ja\"><font weight=\"400\">CJKjp.ttf</font></family><family lang=\"zh-Hans\"><font weight=\"400\">CJKsc.ttf</font></family></familyset>");
        var index = new SystemFontIndex([Path.Combine(_dir, "fonts")], xml);
        Assert.Equal("CJKsc.ttf", index.Describe(0x65E5, "zh-Hans")!.Value.File);
        Assert.Equal("CJKjp.ttf", index.Describe(0x65E5, "ja")!.Value.File);
    }

    [Fact]
    public void Cmap4AndCmap12LookupsAgreeWithTheirTables()
    {
        // Format 4: A-Z map to glyphs by delta; the 0xFFFF end segment maps nothing.
        var t = new byte[4 + 8 + 14 + 16 + 16];
        void U16(int at, int v) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(t.AsSpan(at), (ushort)v);
        U16(2, 1);
        U16(4, 3);
        U16(6, 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(t.AsSpan(8), 12);
        int s = 12;
        U16(s, 4);
        U16(s + 6, 4);
        int end = s + 14;
        U16(end, 0x5A);
        U16(end + 2, 0xFFFF);
        U16(end + 6, 0x41);
        U16(end + 8, 0xFFFF);
        U16(end + 10, 0xFFC0 + 0);
        U16(end + 12, 1);
        Assert.True(SfntFile.CmapHas(t, 0x41));
        Assert.True(SfntFile.CmapHas(t, 0x5A));
        Assert.False(SfntFile.CmapHas(t, 0x5B));
        Assert.False(SfntFile.CmapHas(t, 0x10000));

        var face = TestFonts.Font(new("X", [(0x1F600, 0x1F64F)]));
        var path = Write("emoji.ttf", face);
        var index = new SystemFontIndex([_dir]);
        Assert.NotNull(index.Describe(0x1F610, null));
        Assert.Null(index.Describe(0x1F650, null));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void TinyXmlSkipsPrologCommentsAndTheDoctype()
    {
        var tokens = TinyXml.Tokenize("<?xml version=\"1.0\"?><!DOCTYPE a [<!ENTITY x \"y\">]><!-- <dir>no</dir> --><a k=\"1 &gt; 0\"><b/>t &amp; u</a>");
        Assert.Equal(["a", "b", "t & u", "a"], tokens.Select(t => t.Name));
        Assert.Equal("1 > 0", tokens[0].Attributes["k"]);
        Assert.True(tokens[1].SelfClosing);
    }

    private static int MissingAfterShaping(AppHost host, string text) =>
        host.Drawer.Fonts.TextProvider.Shaper.Shape(text.AsSpan(), new OneRender.Text.FontRequest([OneRender.Text.FontFamilyName.OfGeneric(OneRender.Text.GenericFamily.SansSerif)], 16)).MissingGlyphCount;

    [Fact]
    public void TheInstalledColourEmojiFontIsReadOnTheFirstEmojiAndNotBefore()
    {
        var path = Write("emoji.ttf", TestFonts.Font(new("Test Color Emoji", [(0x1F600, 0x1F600)])));
        var good = File.ReadAllBytes(path);
        Assert.NotNull(new SystemFontIndex([_dir]).FindColorEmojiFace());

        // Text only: the page starts and draws text without reading the emoji file. The file is damaged afterwards, so a read at start would have
        // kept the good copy and the emoji below would still shape.
        using var host = Host("<body>plain text</body>", [_dir]);
        host.Step(0);
        File.WriteAllBytes(path, [0, 1, 2, 3]);
        Assert.Equal(0, MissingAfterShaping(host, "plain"));
        Assert.True(MissingAfterShaping(host, "\U0001F600") > 0);

        // The first emoji reads it.
        File.WriteAllBytes(path, good);
        using var second = Host("<body>plain text</body>", [_dir]);
        second.Step(0);
        Assert.Equal(0, MissingAfterShaping(second, "\U0001F600"));
    }

    [Fact]
    public void AMonochromeEmojiFamilyIsNotTheColourEmojiFace()
    {
        Write("mono.ttf", TestFonts.Font(new("Noto Emoji", [(0x1F600, 0x1F600)])));
        Assert.Null(new SystemFontIndex([_dir]).FindColorEmojiFace());
    }
}
