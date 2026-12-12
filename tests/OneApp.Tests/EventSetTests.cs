using OnePlatform;
using OneUI.Components;

namespace OneApp.Tests;

/// <summary>
/// The extended DOM event set in a native window: pointer, wheel, keyboard, input, composition, clipboard, drag and selection events
/// reach component handlers with their fields, and what a handler decides (cancel, drop effect) reaches the page.
/// </summary>
public sealed class EventSetTests
{
    private static AppHost Open(EventProbe probe) =>
        AppHost.Create(new AppOptions(probe) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 500, Height = 400 });

    private static (float X, float Y) Center(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        return (b.X + (b.W / 2), b.Y + (b.H / 2));
    }

    private static void Click(AppHost host, string id)
    {
        var (x, y) = Center(host, id);
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, x, y);
        inj.PointerButton(host.Window.Id, MouseButton.Left, true);
        inj.PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
    }

    private static void Chord(AppHost host, Key modifier, Key key)
    {
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, modifier, true);
        inj.KeyPress(host.Window.Id, key);
        inj.Key(host.Window.Id, modifier, false);
        host.Step(0);
    }

    private static string Value(AppHost host) => host.Page!.GetValue(host.Page.FindElement("field"));

    [Fact]
    public void APasteHandlerCanReplaceThePasteWithItsOwnText()
    {
        var probe = new EventProbe { SanitisePaste = true };
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        host.Platform.Clipboard.SetText("  hello  ");
        Chord(host, Key.LeftControl, Key.V);
        Assert.Contains("paste:  hello  ", probe.Log);
        Assert.Equal("HELLO", probe.Pasted);
        Assert.Equal("", Value(host));
    }

    [Fact]
    public void WithoutAHandlerTheClipboardTextIsPasted()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        host.Platform.Clipboard.SetText("plain");
        Chord(host, Key.LeftControl, Key.V);
        Assert.Equal("plain", Value(host));
        Assert.Contains(probe.Log, l => l.StartsWith("beforeinput:insertFromPaste", StringComparison.Ordinal));
    }

    [Fact]
    public void ACanceledBeforeInputStopsTyping()
    {
        var probe = new EventProbe { BlockTyping = true };
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        host.Platform.Injector.Text(host.Window.Id, "a");
        host.Step(0);
        Assert.Contains("beforeinput:insertText:a", probe.Log);
        Assert.Equal("", Value(host));
        probe.BlockTyping = false;
        host.Platform.Injector.Text(host.Window.Id, "b");
        host.Step(0);
        Assert.Equal("b", Value(host));
    }

    [Fact]
    public void CompositionEventsCarryTheTextAndKeysReportComposing()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Composition(host.Window.Id, "ni");
        host.Step(0);
        inj.Composition(host.Window.Id, "你");
        host.Step(0);
        inj.Composition(host.Window.Id, "");
        inj.Text(host.Window.Id, "你");
        host.Step(0);
        Assert.Contains("compositionstart:", probe.Log.Select(l => l.Split(':')[0] + ":"));
        Assert.Contains("compositionupdate:你", probe.Log);
        Assert.Contains("compositionend:你", probe.Log);
        Assert.Equal("你", Value(host));
    }

    [Fact]
    public void ACommitThatDiffersFromThePreeditEndsTheCompositionWithTheCommittedText()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Composition(host.Window.Id, "ni");
        host.Step(0);
        inj.Composition(host.Window.Id, "");
        inj.Text(host.Window.Id, "你");
        host.Step(0);
        Assert.Equal("compositionend:你", probe.Log.Last(l => l.StartsWith("composition", StringComparison.Ordinal)));
        Assert.DoesNotContain(probe.Log, l => l.StartsWith("beforeinput:insertText:", StringComparison.Ordinal));
        Assert.Equal("你", Value(host));
    }

    [Fact]
    public void AResultSentBeforeThePreeditIsClearedEndsTheCompositionWithIt()
    {
        // Windows sends the committed string first and the cleared preedit after it.
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Composition(host.Window.Id, "ni");
        host.Step(0);
        inj.Text(host.Window.Id, "你");
        inj.Composition(host.Window.Id, "");
        host.Step(0);
        var compositionEvents = probe.Log.Where(l => l.StartsWith("composition", StringComparison.Ordinal)).ToList();
        Assert.Equal("compositionend:你", compositionEvents.Last());
        Assert.Equal(1, compositionEvents.Count(l => l.StartsWith("compositionend", StringComparison.Ordinal)));
        Assert.DoesNotContain(probe.Log, l => l.StartsWith("beforeinput:insertText:", StringComparison.Ordinal));
        Assert.Equal("你", Value(host));
    }

    [Fact]
    public void TheKeyThatStartsACompositionIsTheInputMethodsAndTypesNothing()
    {
        // Windows delivers the key and then the first preedit; the key must not type its own letter besides the preedit.
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, Key.N, true);
        inj.Composition(host.Window.Id, "ｎ");
        inj.Key(host.Window.Id, Key.N, false);
        host.Step(0);
        Assert.Equal("ｎ", Value(host));
        Assert.Contains(probe.Log, l => l.StartsWith("keydown:n:composing=True", StringComparison.Ordinal));
        Assert.DoesNotContain(probe.Log, l => l.StartsWith("beforeinput:insertText:", StringComparison.Ordinal));
    }

    [Fact]
    public void APlainTypedLetterIsNotComposing()
    {
        // UI Events: isComposing is true only while an input method composes. A key that types its letter without one is an ordinary key, and the
        // letter reaches the field once.
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Key(host.Window.Id, Key.A, true);
        inj.Text(host.Window.Id, "a");
        inj.Key(host.Window.Id, Key.A, false);
        host.Step(0);
        Assert.Equal("a", Value(host));
        Assert.Contains(probe.Log, l => l.StartsWith("keydown:a:composing=False", StringComparison.Ordinal));
        Assert.DoesNotContain(probe.Log, l => l.Contains("composing=True", StringComparison.Ordinal));
    }

    [Fact]
    public void KeysPressedDuringACompositionReportComposing()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Composition(host.Window.Id, "ni");
        host.Step(0);
        inj.KeyPress(host.Window.Id, Key.Enter);
        host.Step(0);
        Assert.Contains(probe.Log, l => l.StartsWith("keydown:Enter:composing=True", StringComparison.Ordinal));
    }

    [Fact]
    public void AClearedPreeditWithNoTextAfterItCancelsTheComposition()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Composition(host.Window.Id, "ni");
        host.Step(0);
        inj.Composition(host.Window.Id, "");
        host.Step(0);
        // The end waits a moment in case the commit's text follows in a later turn.
        Thread.Sleep(120);
        host.Step(0);
        Assert.Equal("compositionend:", probe.Log.Last(l => l.StartsWith("composition", StringComparison.Ordinal)));
        Assert.Equal("", Value(host));
        inj.Text(host.Window.Id, "a");
        host.Step(0);
        Assert.Equal("a", Value(host));
        Assert.Contains("beforeinput:insertText:a", probe.Log);
    }

    [Fact]
    public void AMousePointerEventSaysMouseWithItsButtons()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "box");
        Assert.Contains("pointerdown:mouse:p=0.5:buttons=1:primary=True", probe.Log);
        Assert.Contains(probe.Log, l => l.StartsWith("pointerup:mouse:p=0:buttons=0", StringComparison.Ordinal));
    }

    [Fact]
    public void APenPointerEventCarriesItsTypeAndPressure()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        var (x, y) = Center(host, "box");
        var inj = host.Platform.Injector;
        inj.TouchDown(host.Window.Id, 1, x, y, 0.8f, PointerKind.Pen);
        host.Step(0);
        Assert.NotNull(probe.LastPointer);
        Assert.Equal("pen", probe.LastPointer!.PointerType);
        Assert.Equal(0.8, probe.LastPointer.Pressure, 2);
        inj.TouchUp(host.Window.Id, 1, x, y);
        host.Step(0);
    }

    [Fact]
    public void ATouchPointerEventSaysTouch()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        var (x, y) = Center(host, "box");
        host.Platform.Injector.Tap(host.Window.Id, x, y);
        host.Step(0);
        Assert.Contains(probe.Log, l => l.StartsWith("pointerdown:touch", StringComparison.Ordinal));
    }

    [Fact]
    public void ShiftWheelScrollsHorizontallyAndHandlersSeeTheModifiers()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        var (x, y) = Center(host, "box");
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, x, y);
        inj.Key(host.Window.Id, Key.LeftShift, true);
        inj.Wheel(host.Window.Id, 0, -2);
        host.Step(0);
        inj.Key(host.Window.Id, Key.LeftShift, false);
        Assert.NotNull(probe.LastWheel);
        Assert.True(probe.LastWheel!.ShiftKey);
        Assert.Equal(WheelDeltaMode.Pixel, probe.LastWheel.DeltaMode);
        var box = host.Page!.FindElement("box");
        Assert.True(host.Page.Layout.ScrollLeft(box) > 0, "the box scrolled sideways");
    }

    [Fact]
    public void CtrlWheelIsDeliveredWithItsModifier()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        var (x, y) = Center(host, "box");
        var inj = host.Platform.Injector;
        inj.PointerMove(host.Window.Id, x, y);
        inj.Key(host.Window.Id, Key.LeftControl, true);
        inj.Wheel(host.Window.Id, 0, -1);
        host.Step(0);
        inj.Key(host.Window.Id, Key.LeftControl, false);
        Assert.Contains(probe.Log, l => l.StartsWith("wheel:ctrl=True", StringComparison.Ordinal));
    }

    [Fact]
    public void ClickCountsReachTheHandler()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "box");
        Click(host, "box");
        Click(host, "box");
        Assert.Equal([1, 2, 3], probe.Clicks.Select(c => c.Detail));
    }

    [Fact]
    public void KeyboardEventsCarryTheirLocation()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        host.Platform.Injector.KeyPress(host.Window.Id, Key.LeftShift);
        host.Step(0);
        Assert.Contains(probe.Log, l => l.StartsWith("keydown:Shift:composing=False:loc=1", StringComparison.Ordinal));
    }

    [Fact]
    public void ADraggableElementCanBeDroppedOnATarget()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        var (sx, sy) = Center(host, "src");
        var (dx, dy) = Center(host, "dst");
        var inj = host.Platform.Injector;
        var w = host.Window.Id;
        inj.PointerMove(w, sx, sy);
        inj.PointerButton(w, MouseButton.Left, true);
        host.Step(0);
        for (var i = 1; i <= 8; i++)
        {
            inj.PointerMove(w, sx + ((dx - sx) * i / 8), sy + ((dy - sy) * i / 8));
            host.Step(0);
        }

        inj.PointerButton(w, MouseButton.Left, false);
        host.Step(0);
        Assert.Contains("dragstart", probe.Log);
        Assert.True(probe.DroppedText == "payload", string.Join(",", probe.Log));
        Assert.True(probe.Log.Contains("dragend:Copy"), string.Join(",", probe.Log));
    }

    [Fact]
    public void SelectingTextFiresSelectionChange()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        var b = host.BoundsOf("text")!.Value;
        var inj = host.Platform.Injector;
        var w = host.Window.Id;
        inj.PointerMove(w, b.X + 2, b.Y + (b.H / 2));
        inj.PointerButton(w, MouseButton.Left, true);
        for (var i = 1; i <= 6; i++)
        {
            inj.PointerMove(w, b.X + 2 + (i * 12), b.Y + (b.H / 2));
            host.Step(0);
        }

        inj.PointerButton(w, MouseButton.Left, false);
        host.Step(0);
        Assert.Contains("selectionchange", probe.Log);
    }

    [Fact]
    public void APointerHandlerThatChangesStateDoesNotBreakThePage()
    {
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "box");
        Click(host, "box");
        Assert.Equal(4, probe.Hits);
    }

    [Fact]
    public void ACommitIsOneInputAndTheCompositionEndsWithTheCommittedText()
    {
        // UI Events: compositionstart, compositionupdate with the preedit, then for the commit compositionupdate and compositionend both carry the
        // committed string, with one beforeinput and one input between them (isComposing true: they belong to the composition) and nothing after.
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Composition(host.Window.Id, "ni");
        host.Step(0);
        inj.Composition(host.Window.Id, "");
        inj.Text(host.Window.Id, "你好");
        host.Step(0);
        var events = probe.Log.Where(l => l.StartsWith("composition", StringComparison.Ordinal) || l.StartsWith("input:", StringComparison.Ordinal) || l.StartsWith("beforeinput:", StringComparison.Ordinal)).ToList();
        Assert.Equal(
            [
                "compositionstart:",
                "compositionupdate:ni",
                "beforeinput:insertCompositionText:ni",
                "input:insertCompositionText:ni:composing=True",
                "compositionupdate:你好",
                "beforeinput:insertCompositionText:你好",
                "input:insertCompositionText:你好:composing=True",
                "compositionend:你好",
            ],
            events);
        Assert.Equal("你好", Value(host));
    }

    [Fact]
    public void ACommitWhoseClearedPreeditArrivedInAnEarlierTurnStillEndsWithTheText()
    {
        // Wayland sends the cleared preedit and the commit in one `done`, but the app may take them in two turns of its loop.
        var probe = new EventProbe();
        using var host = Open(probe);
        host.Step(0);
        Click(host, "field");
        var inj = host.Platform.Injector;
        inj.Composition(host.Window.Id, "ni");
        host.Step(0);
        inj.Composition(host.Window.Id, "");
        host.Step(0);
        inj.Text(host.Window.Id, "你好");
        host.Step(0);
        Assert.Equal("compositionend:你好", probe.Log.Last(l => l.StartsWith("composition", StringComparison.Ordinal)));
        Assert.Equal(1, probe.Log.Count(l => l.StartsWith("input:insertCompositionText:你好", StringComparison.Ordinal)));
        Assert.DoesNotContain(probe.Log, l => l.StartsWith("input:insertText", StringComparison.Ordinal));
        Assert.Equal("你好", Value(host));
    }
}
