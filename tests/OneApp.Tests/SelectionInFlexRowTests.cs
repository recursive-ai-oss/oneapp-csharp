#if ONEAPP_HARNESS
namespace OneApp.Tests;

/// <summary>
/// A list row is a flex row: a round badge with two letters, then a column of a name and a line of grey text that do not wrap.
/// A person double-clicks the grey text, or drags across it, and expects those words to be selected.
/// </summary>
[Collection("Harness listeners")]
public sealed class SelectionInFlexRowTests : IDisposable
{
    private const string Page = """
        <!DOCTYPE html>
        <body style="margin:0;font:14px/20px sans-serif">
        <div style="box-sizing:border-box;display:flex;align-items:center;gap:12px;padding:8px 12px">
          <span style="display:flex;align-items:center;justify-content:center;flex-shrink:0;width:32px;height:32px;border-radius:9999px;background:#eee;font-size:12px">P0</span>
          <span style="display:flex;flex:1;flex-direction:column;min-width:0">
            <span id="name" style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis">Person 0</span>
            <span id="mail" style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis;font-size:12px;line-height:16px">person0@example.com</span>
          </span>
        </div>
        </body>
        """;

    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void DoubleClickingTextBesideABadgeSelectsThatText()
    {
        using var host = _harness.Start(html: Page);
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("double_click", """{"selector":"#mail"}""");
            var got = (await s.Call("selection", """{"action":"get"}""")).Json;
            // The double click lands inside the grey text; the word chosen is that text, never the badge's "P0".
            Assert.DoesNotContain("P0", got.GetProperty("text").GetString());
            // Chrome breaks the address at its dots, so the word is "example" or, from the middle of a box wider than the text, "com".
            Assert.True(got.GetProperty("text").GetString() is "example" or "com", "selected: " + got.GetProperty("text").GetString());
            return 0;
        });
    }

    [Fact]
    public void DraggingFromTheNameToTheGreyLineSelectsBothLines()
    {
        using var host = _harness.Start(html: Page);
        HarnessTests.Drive(host, null, async s =>
        {
            var drag = await s.Call("drag", """{"selector":"#name","toSelector":"#mail"}""");
            var text = drag.Json.GetProperty("selectedText").GetString();
            Assert.Contains("Person 0", text);
            Assert.DoesNotContain("P0", text);
            return 0;
        });
    }

    [Fact]
    public void DoubleClickingJustBeforeAPunctuationMarkOnItSelectsTheMark()
    {
        using var host = _harness.Start(html: """
            <!DOCTYPE html>
            <body style="margin:0;font:40px/48px sans-serif"><span style="white-space:nowrap">person0@example.com</span><br><span id="before">person0</span></body>
            """);
        HarnessTests.Drive(host, null, async s =>
        {
            // The left part of the "@": the nearest caret position is the one between "0" and "@".
            var before = (await s.Call("query", """{"selector":"#before"}""")).Json.GetProperty("matches")[0].GetProperty("bounds");
            await s.Call("double_click", System.FormattableString.Invariant($$"""{"x":{{before.GetProperty("width").GetDouble() + 6}},"y":24}"""));
            Assert.Equal("@", (await s.Call("selection", """{"action":"get"}""")).Json.GetProperty("text").GetString());
            return 0;
        });
    }
}
#endif
