using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// A typed key reaches the page as itself (keydown with isComposing false) and its character arrives once, as text. A handler that cancels
/// the key cancels the character, and one that only stops the event's propagation does not.
/// </summary>
public sealed class TypedKeyTests
{
    private static AppHost Open(TypingProbe probe) =>
        AppHost.Create(new AppOptions(probe) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 500, Height = 400 });

    private static void Type(AppHost host, string id, Key key, string text)
    {
        var b = host.BoundsOf(id)!.Value;
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
        inj.Key(host.Window.Id, key, true);
        inj.Text(host.Window.Id, text);
        inj.Key(host.Window.Id, key, false);
        host.Step(0);
    }

    private static string Content(AppHost host, string id)
    {
        var p = host.Page!;
        var el = p.FindElement(id);
        return id is "rich" or "rich-stop" ? p.GetTextContent(el) : p.GetValue(el);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("area")]
    public void ATypedLetterIsOneOrdinaryKeyAndOneCharacter(string id)
    {
        var probe = new TypingProbe();
        using var host = Open(probe);
        host.Step(0);
        Type(host, id, Key.A, "a");
        Assert.Equal("a", Content(host, id));
        Assert.Equal(["keydown:a:composing=False"], probe.Log);
    }

    [Fact]
    public void AContentEditableTakesTheTypedLetterOnce()
    {
        var probe = new TypingProbe();
        using var host = Open(probe);
        host.Step(0);
        Type(host, "rich", Key.A, "a");
        Assert.Equal(1, Content(host, "rich").Count(c => c == 'a'));
        Assert.Equal(["keydown:a:composing=False"], probe.Log);
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("rich-stop")]
    public void APageThatStopsTheKeydownStillGetsTheText(string id)
    {
        var probe = new TypingProbe();
        using var host = Open(probe);
        host.Step(0);
        Type(host, id, Key.B, "b");
        Assert.Contains("b", Content(host, id));
        Assert.Equal(1, Content(host, id).Count(c => c == 'b'));
        Assert.Equal(["keydown:b:composing=False"], probe.Log);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("cancelpress")]
    public void ACancelledKeyTypesNothing(string id)
    {
        var probe = new TypingProbe();
        using var host = Open(probe);
        host.Step(0);
        Type(host, id, Key.C, "c");
        Assert.Equal("", Content(host, id));
        // The next, uncancelled key in another field still types.
        Type(host, "plain", Key.D, "d");
        Assert.Equal("d", Content(host, "plain"));
    }
}
