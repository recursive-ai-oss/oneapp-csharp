using OneRender.Interaction;
using OneRender.Tree;

namespace OneApp.Tests;

/// <summary>HTML inside an SVG <c>foreignObject</c> is a live part of the page: a click reaches its button and typing reaches its field.</summary>
public sealed class ForeignObjectTests
{
    private const string Html = """
        <body style="margin:0">
        <svg width="300" height="120" xmlns="http://www.w3.org/2000/svg">
          <rect width="300" height="120" fill="#e8eefc"/>
          <foreignObject x="10" y="10" width="280" height="100">
            <div xmlns="http://www.w3.org/1999/xhtml">
              <input id="name" type="text" style="width:200px">
              <button id="go" type="button">Greet</button>
            </div>
          </foreignObject>
        </svg>
        <p id="out">none</p>
        </body>
        """;

    [Fact]
    public void AButtonAndAFieldInsideAForeignObjectTakeAClickAndTyping()
    {
        using var host = AppHost.Create(new AppOptions(Html)
        {
            Backend = OnePlatform.PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 320,
            Height = 200,
            Setup = page => page.Events.AddEventListener(EventTarget.Of(page.FindElement("go")), "click", _ =>
                page.SetTextContent(page.FindElement("out"), "Hello, " + page.GetValue(page.FindElement("name")) + "!")),
        });
        host.Step(0);
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        var field = host.BoundsOf("name")!.Value;
        inj.PointerMove(id, field.X + 10, field.Y + (field.H / 2));
        inj.PointerButton(id, OnePlatform.MouseButton.Left, true);
        inj.PointerButton(id, OnePlatform.MouseButton.Left, false);
        inj.Text(id, "Ada");
        host.Step(0);
        var button = host.BoundsOf("go")!.Value;
        inj.PointerMove(id, button.X + (button.W / 2), button.Y + (button.H / 2));
        inj.PointerButton(id, OnePlatform.MouseButton.Left, true);
        inj.PointerButton(id, OnePlatform.MouseButton.Left, false);
        host.Step(0);
        Assert.Equal("Hello, Ada!", host.TextOf("out"));
    }
}
