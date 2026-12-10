#if ONEAPP_HARNESS
using OneApp.Rendering;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The <c>fonts</c> harness verb names the font behind each run of text.</summary>
[Collection("Harness listeners")]
public sealed class FontsVerbTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "of" + Guid.NewGuid().ToString("N")[..8]);

    public FontsVerbTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void TheFontsVerbReportsTheFamilyOfEachRun()
    {
        File.WriteAllBytes(Path.Combine(_dir, "cjk.ttc"), TestFonts.Collection(
            new("Noto Sans CJK JP", [(0x65E5, 0x65E5)], Advance: 1000),
            new("Noto Sans CJK SC", [(0x65E5, 0x65E5)], Advance: 500)));
        using var host = AppHost.Create(new AppOptions("<p id=t lang=ja style='font-family:sans-serif'>ab日</p>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            SystemFontFolders = [_dir],
            Harness = "unix:" + Path.Combine(_dir, "h.sock"),
        });
        HarnessTests.Drive(host, null, async s =>
        {
            var json = (await s.Call("fonts", """{"selector":"#t"}""")).Json;
            Assert.True(json.GetProperty("systemFonts").GetBoolean());
            Assert.Equal("ja", json.GetProperty("lang").GetString());
            Assert.Equal(0, json.GetProperty("missing").GetInt32());
            var runs = json.GetProperty("runs").EnumerateArray().ToList();
            Assert.Equal("Liberation Sans", runs[0].GetProperty("family").GetString());
            Assert.False(runs[0].GetProperty("installed").GetBoolean());
            Assert.Equal("Noto Sans CJK JP", runs[1].GetProperty("family").GetString());
            Assert.True(runs[1].GetProperty("installed").GetBoolean());

            var zh = (await s.Call("fonts", """{"selector":"#t","lang":"zh-Hans"}""")).Json;
            Assert.Equal("Noto Sans CJK SC", zh.GetProperty("runs")[1].GetProperty("family").GetString());
            return 0;
        });
    }
}
#endif
