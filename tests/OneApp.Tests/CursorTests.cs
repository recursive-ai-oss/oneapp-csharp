#if ONEAPP_HARNESS
using OnePlatform;
using OneRender.Style;
using OneUI;

namespace OneApp.Tests;

/// <summary>The window shows the CSS <c>cursor</c> of the element under the pointer, and the harness reports it.</summary>
[Collection("Harness listeners")]
public sealed class CursorTests : IDisposable
{
    private const string Page = """
        <body style="margin:0;font:14px sans-serif">
        <style>
          div#hov { cursor: default; } div#hov:hover { cursor: wait; }
          div#tall { height: 30px; }
        </style>
        <button id="btn" style="cursor:pointer;display:block;width:120px;height:30px">Go</button>
        <button id="plain" style="display:block;width:120px;height:30px">Plain</button>
        <input id="in" type="text" style="display:block;width:150px;height:24px">
        <input id="chk" type="checkbox">
        <input id="pw" type="password" style="display:block;width:150px;height:24px">
        <textarea id="ta" style="display:block;width:150px;height:40px"></textarea>
        <div id="ce" contenteditable="true" style="width:max-content;height:24px">edit me</div>
        <p id="txt" style="margin:0;width:max-content">Plain text</p>
        <div id="box" style="width:150px;height:20px;background:#eee"></div>
        <div id="grab" style="cursor:grab;width:150px;height:20px"></div>
        <div id="hov" style="width:150px;height:20px"></div>
        <div id="none" style="cursor:none;width:150px;height:20px"></div>
        <div id="img" style="cursor:url(missing.png) 2 2, crosshair;width:150px;height:20px"></div>
        </body>
        """;

    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void TheWindowShowsTheCursorOfWhatIsUnderThePointer()
    {
        using var host = _harness.Start(html: Page);
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<string> Over(string selector)
            {
                var r = await s.Call("hover", $$"""{"selector":"{{selector}}"}""");
                Assert.False(r.IsError, r.Json.ToString());
                var cursor = r.Json.GetProperty("effect").GetProperty("cursor").GetString()!;
                // The cursor verb and the window agree with the result.
                Assert.Equal(cursor, (await s.Call("cursor")).Json.GetProperty("cursor").GetString());
                Assert.Equal(cursor, CursorMapping.Keyword(host.MainWindow.Window.Cursor));
                return cursor;
            }

            Assert.Equal("pointer", await Over("#btn"));
            Assert.Equal("default", await Over("#plain"));
            Assert.Equal("text", await Over("#in"));
            Assert.Equal("text", await Over("#pw"));
            Assert.Equal("text", await Over("#ta"));
            Assert.Equal("text", await Over("#ce"));
            Assert.Equal("default", await Over("#chk"));
            Assert.Equal("text", await Over("#txt"));
            Assert.Equal("default", await Over("#box"));
            Assert.Equal("grab", await Over("#grab"));
            // A :hover rule that changes the cursor takes effect as the pointer arrives.
            Assert.Equal("wait", await Over("#hov"));
            Assert.Equal("crosshair", await Over("#img"));
            Assert.Equal("pointer", await Over("#btn"));

            var hidden = await s.Call("hover", """{"selector":"#none"}""");
            Assert.True(hidden.Json.GetProperty("effect").GetProperty("cursorHidden").GetBoolean());
            Assert.True(host.MainWindow.CursorHiddenByPage);
            var shown = await s.Call("hover", """{"selector":"#box"}""");
            Assert.False(shown.Json.GetProperty("effect").GetProperty("cursorHidden").GetBoolean());
            Assert.False(host.MainWindow.CursorHiddenByPage);
            return 0;
        });
    }

    [Fact]
    public void AChangeUnderAStillPointerChangesTheCursor()
    {
        using var host = _harness.Start(html: Page);
        HarnessTests.Drive(host, null, async s =>
        {
            await s.Call("hover", """{"selector":"#box"}""");
            Assert.Equal("default", (await s.Call("cursor")).Json.GetProperty("cursor").GetString());
            // The page restyles the element under the pointer; the pointer does not move.
            host.Post(() =>
            {
                host.MainWindow.Page!.MutableDocument!.GetElementById("box").SetAttribute("style", "cursor:help;width:150px;height:20px;background:#eee");
                host.MainWindow.Invalidate();
            });
            await s.Call("wait", """{"ms":50}""");
            Assert.Equal("help", (await s.Call("cursor")).Json.GetProperty("cursor").GetString());
            return 0;
        });
    }

    [Fact]
    public void EveryKeywordOfThePageEngineAndTheBuilderHasItsOwnShape()
    {
        foreach (var kind in Enum.GetValues<CursorKind>())
        {
            var name = kind.ToString();
            var expected = name == "PointingHand" ? SystemCursor.PointingHand : name is "Auto" or "None" or "Default" ? SystemCursor.Default : Enum.Parse<SystemCursor>(name);
            Assert.Equal(expected, CursorMapping.From(kind));
        }

        foreach (var shape in Enum.GetValues<CursorShape>())
        {
            var name = shape.ToString();
            var expected = name == "Hand" ? SystemCursor.PointingHand : name is "Auto" or "None" or "Default" ? SystemCursor.Default : Enum.Parse<SystemCursor>(name);
            Assert.Equal(expected, CursorMapping.From(shape));
        }

        Assert.Equal(SystemCursor.PointingHand, CursorMapping.From(CursorShape.Hand));
        Assert.Equal(SystemCursor.Text, CursorMapping.From(CursorShape.Text));
        Assert.Equal("pointer", CursorMapping.Keyword(SystemCursor.PointingHand));
        Assert.Equal("nesw-resize", CursorMapping.Keyword(SystemCursor.NeswResize));
    }
}
#endif
