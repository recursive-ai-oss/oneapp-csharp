#if ONEAPP_HARNESS
using OnePlatform;
using Xunit;

namespace OneApp.Tests;

/// <summary>Moving selected text inside a field with the pointer, as a person does: press on the selection, drag, release elsewhere in the field.</summary>
[Collection("Harness listeners")]
public sealed class DragMoveTests : IDisposable
{
    private const string Html = """
        <body style="margin:0;font:16px/24px sans-serif">
        <input id="f" value="hello world" style="position:absolute;left:20px;top:20px;width:300px;height:30px;font:16px sans-serif;padding:2px 6px;box-sizing:border-box">
        </body>
        """;

    private readonly HarnessTests _h = new();

    public void Dispose() => _h.Dispose();

    private static string Ctrl => OperatingSystem.IsMacOS() ? "Meta" : "Ctrl";

    [Fact]
    public void DraggingTheSelectionMovesItAndOneUndoPutsItBack()
    {
        using var host = AppHost.Create(new AppOptions(Html)
        {
            Title = "Drag move",
            Width = 400,
            Height = 120,
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Harness = "unix:" + _h.SocketPath("dm"),
        });
        var dir = Path.Combine(Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath(), "dragmove");
        Directory.CreateDirectory(dir);
        HarnessTests.Drive(host, null, async s =>
        {
            async Task<string> Value() => (await s.Call("query", "{\"selector\":\"#f\"}")).Json.GetProperty("matches")[0].GetProperty("value").GetString()!;

            await s.Call("click", "{\"selector\":\"#f\"}");
            await s.Call("press", "{\"keys\":\"Home\"}");
            await s.Call("press", "{\"keys\":\"Shift+ArrowRight\",\"repeat\":5}");
            await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + Path.Combine(dir, "selected.png") + "\"}");

            // From inside the selected "hello" (26 px into the text) to past the end of the text.
            var drag = await s.Call("drag", "{\"x\":44,\"y\":35,\"toX\":250,\"toY\":35,\"steps\":12}");
            Assert.False(drag.IsError, drag.Json.ToString());
            await s.Call("capture", "{\"source\":\"raster\",\"path\":\"" + Path.Combine(dir, "moved.png") + "\"}");
            Assert.Equal(" worldhello", await Value());

            // One step undoes the whole move: the insertion and the deletion are a single edit.
            await s.Call("press", "{\"keys\":\"" + Ctrl + "+Z\"}");
            Assert.Equal("hello world", await Value());
            return 0;
        });
    }
}
#endif
