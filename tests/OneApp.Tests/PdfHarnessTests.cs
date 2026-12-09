#if ONEAPP_HARNESS
using System.Text.Json;
using Xunit;

namespace OneApp.Tests;

/// <summary>The <c>export_pdf</c> verb: an agent types into the page over the harness and gets a PDF with what it typed.</summary>
[Collection("Harness listeners")]
public sealed class PdfHarnessTests : IDisposable
{
    private readonly HarnessTests _h = new();

    public void Dispose() => _h.Dispose();

    private static string Escaped(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);

    [Fact]
    public void ThePageWithItsTypedValuesIsExportedOverMcp()
    {
        using var host = _h.Start();
        var whole = Path.Combine(PdfTools.OutDir, "harness-whole.pdf");
        var part = Path.Combine(PdfTools.OutDir, "harness-part.pdf");
        var (wholeJson, partJson, badMargin, noMatch) = HarnessTests.Drive(host, null, async s =>
        {
            Assert.Contains(await s.Client.ListToolsAsync(), t => t.Name == "export_pdf");
            Assert.False((await s.Call("type", """{"selector":"#name","text":"Ada"}""")).IsError);
            await s.Call("click", """{"selector":"#count"}""");
            var all = await s.Call("export_pdf", $$"""{"path":"{{Escaped(whole)}}","page":"a4"}""");
            var one = await s.Call("export_pdf", $$"""{"path":"{{Escaped(part)}}","selector":"#counter","margin":20}""");
            var bad = await s.Call("export_pdf", $$"""{"path":"{{Escaped(part)}}","margin":-4}""");
            var none = await s.Call("export_pdf", $$"""{"path":"{{Escaped(part)}}","selector":"#nothing-here"}""");
            return (all.Json, one.Json, bad.IsError, none.IsError);
        });

        Assert.Equal(1, wholeJson.GetProperty("pages").GetInt32());
        Assert.True(wholeJson.GetProperty("bytes").GetInt32() > 1000);
        Assert.Equal(JsonValueKind.Array, wholeJson.GetProperty("diagnostics").ValueKind);
        var text = PdfTools.Text(File.ReadAllBytes(whole), "harness-whole");
        Assert.Contains("Ada", text);
        Assert.Contains("Clicked 1 time", text);
        Assert.True(badMargin);
        Assert.True(noMatch);
        Assert.Equal(1, partJson.GetProperty("pages").GetInt32());
        var partText = PdfTools.Text(File.ReadAllBytes(part), "harness-part");
        Assert.Contains("Clicked 1 time", partText);
        Assert.DoesNotContain("Ada", partText);
    }
}
#endif
