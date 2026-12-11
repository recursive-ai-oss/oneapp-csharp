using OneApp.Rendering;
using OnePlatform;
using OneRender.Interaction;
using Xunit;

namespace OneApp.Tests;

/// <summary>
/// Touch selection with its handles and floating menu, the context menu of a right click or the Menu key, and the clipboard keys, in an app window
/// on the headless backend. The menus here are the ones the app draws (the headless backend has no system menu); input is injected as devices send it.
/// </summary>
public sealed class EditMenuTests
{
    private const string Page = "<body style='margin:0;background:#fff;font:16px/20px sans-serif;color:#000'>"
        + "<p id='para' style='margin:0;padding:10px 0 0 10px'>Static words to select.</p>"
        + "<input id='field' value='typed value' style='position:absolute;left:300px;top:10px;width:160px'>"
        + "<input id='empty' style='position:absolute;left:300px;top:50px;width:160px'>"
        + "<input id='ro' readonly value='locked text' style='position:absolute;left:300px;top:90px;width:160px'>"
        + "<div id='own' style='position:absolute;left:10px;top:150px;width:200px;height:30px'>own menu</div>"
        + "<div id='edit' contenteditable='true' style='position:absolute;left:300px;top:130px;width:160px;height:30px;border:1px solid #888'>editable text</div>"
        + "</body>";

    private double _t = 1000;

    private AppHost Open(bool defaultMenu = true, Action<OneRender.Interaction.InteractivePage>? setup = null)
    {
        var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 520, Height = 260, Setup = setup, DefaultContextMenu = defaultMenu });
        host.TimeSource = () => _t;
        host.Step(0);
        return host;
    }

    private static InputInjector Input(AppHost host) => host.Platform.Injector;

    private static (float X, float Y, float W, float H) Box(AppHost host, string id) => host.BoundsOf(id)!.Value;

    private void LongPress(AppHost host, float x, float y, bool lift = true)
    {
        var id = host.Window.Id;
        Input(host).TouchDown(id, 1, x, y);
        host.Step(0);
        _t += 650;
        host.Step(0);
        if (lift)
        {
            Input(host).TouchUp(id, 1, x, y);
            host.Step(0);
            host.Step(0);
        }
    }

    private static void Tap(AppHost host, float x, float y)
    {
        Input(host).TouchDown(host.Window.Id, 1, x, y);
        host.Step(0);
        Input(host).TouchUp(host.Window.Id, 1, x, y);
        host.Step(0);
        host.Step(0);
    }

    private static void RightClick(AppHost host, float x, float y)
    {
        var id = host.Window.Id;
        Input(host).PointerMove(id, x, y);
        host.Step(0);
        Input(host).PointerButton(id, MouseButton.Right, true);
        Input(host).PointerButton(id, MouseButton.Right, false);
        host.Step(0);
        host.Step(0);
    }

    private static AppWindow.EditMenuInfo? Menu(AppHost host) => host.MainWindow.OpenEditMenu();

    private static string[] Labels(AppHost host) => Menu(host)!.Rows.Select(r => r.Label).ToArray();

    private static void Choose(AppHost host, string label)
    {
        var menu = Menu(host)!;
        var row = menu.Rows.First(r => r.Label == label);
        Assert.True(host.MainWindow.ChooseEditMenuRow(menu, row), $"'{label}' could not be chosen");
        host.Step(0);
        host.Step(0);
        host.Step(0);
    }

    private static string Value(AppHost host, string id) => host.Page!.GetValue(host.Page.FindElement(id));

    private static (float X, float Y) InField(AppHost host, string id, float dx = 12)
    {
        var b = Box(host, id);
        return (b.X + dx, b.Y + (b.H / 2));
    }

    [Fact]
    public void ALongPressInAFieldSelectsTheWordShowsHandlesAndTheMenuAndCopyPutsItOnTheClipboard()
    {
        using var host = Open();
        host.Platform.Clipboard.SetText("something");
        var (x, y) = InField(host, "field", 14);
        LongPress(host, x, y);
        var screen = host.MainWindow.Screen;
        Assert.Equal("typed", host.Page!.GetSelectedText());
        Assert.True(screen.TouchSelectionActive);
        var handles = screen.TouchHandles!.Value;
        Assert.True(handles.End.X > handles.Start.X + 10, "the handles stand at the two ends of the word");
        Assert.Equal(["Cut", "Copy", "Paste", "Select All"], Labels(host));
        Assert.Contains(Haptics.GetLog(), h => h.Kind == HapticKind.SelectionChanged);

        Choose(host, "Copy");
        Assert.Equal("typed", host.Platform.Clipboard.GetText());
        Assert.False(screen.TouchSelectionActive);
        Assert.Null(Menu(host));
    }

    [Fact]
    public void ALongPressOnStaticTextSelectsTheWordAndCopyWorksAndATapElsewhereClearsIt()
    {
        using var host = Open();
        var p = Box(host, "para");
        LongPress(host, p.X + 14, p.Y + 20);
        Assert.Equal("Static", host.MainWindow.SelectedText);
        Assert.True(host.MainWindow.Screen.TouchSelectionActive);
        Assert.DoesNotContain("Cut", Labels(host));
        Choose(host, "Copy");
        Assert.Equal("Static", host.Platform.Clipboard.GetText());

        LongPress(host, p.X + 14, p.Y + 20);
        Assert.True(host.MainWindow.Screen.TouchSelectionActive);
        Tap(host, 200, 220);
        Assert.False(host.MainWindow.Screen.TouchSelectionActive);
        Assert.Equal("", host.MainWindow.SelectedText);
        Assert.Null(Menu(host));
    }

    [Fact]
    public void ALongPressOnAnEmptyFieldOffersPasteAndPasteInserts()
    {
        using var host = Open();
        host.Platform.Clipboard.SetText("from clipboard");
        var (x, y) = InField(host, "empty");
        LongPress(host, x, y);
        Assert.Equal(["Paste"], Labels(host));
        Choose(host, "Paste");
        Assert.Equal("from clipboard", Value(host, "empty"));
    }

    [Fact]
    public void DraggingTheEndHandleExtendsTheSelectionAndTheMenuReturnsWhenTheFingerLifts()
    {
        using var host = Open();
        var (x, y) = InField(host, "field", 14);
        LongPress(host, x, y);
        var screen = host.MainWindow.Screen;
        var end = screen.TouchHandles!.Value.End;
        var s = host.Window.Scale > 0 ? host.Window.Scale : 1;
        var id = host.Window.Id;
        var from = (X: end.X / s, Y: (end.Y / s) + 10);
        Input(host).TouchDown(id, 2, from.X, from.Y);
        host.Step(0);
        Assert.Null(Menu(host));
        var to = Box(host, "field").X + 120;
        for (var i = 1; i <= 6; i++)
        {
            Input(host).TouchMove(id, 2, from.X + ((to - from.X) * i / 6), from.Y);
            host.Step(0);
        }

        Assert.Null(Menu(host));
        Input(host).TouchUp(id, 2, to, from.Y);
        host.Step(0);
        host.Step(0);
        var selected = host.Page!.GetSelectedText();
        Assert.StartsWith("typed", selected);
        Assert.True(selected.Length > "typed".Length, $"extended: '{selected}'");
        Assert.NotNull(Menu(host));
    }

    [Fact]
    public void DraggingAHandleOverStaticTextExtendsTheSelection()
    {
        using var host = Open();
        var p = Box(host, "para");
        LongPress(host, p.X + 14, p.Y + 20);
        var end = host.MainWindow.Screen.TouchHandles!.Value.End;
        var id = host.Window.Id;
        var (fx, fy) = (end.X, end.Y + 10);
        Input(host).TouchDown(id, 2, fx, fy);
        host.Step(0);
        for (var i = 1; i <= 5; i++)
        {
            Input(host).TouchMove(id, 2, fx + (i * 25), fy);
            host.Step(0);
        }

        Input(host).TouchUp(id, 2, fx + 125, fy);
        host.Step(0);
        var selected = host.MainWindow.SelectedText;
        Assert.StartsWith("Static", selected);
        Assert.True(selected.Length > "Static words".Length - 1, selected);
    }

    [Fact]
    public void ALongPressOnABlockedElementOrACancelledContextMenuDoesNothing()
    {
        using var host = Open(setup: page => page.Events.AddEventListener(EventTarget.Of(page.FindElement("own")), "contextmenu", e => e.PreventDefault()));
        var b = Box(host, "own");
        LongPress(host, b.X + 10, b.Y + 10);
        Assert.False(host.MainWindow.Screen.TouchSelectionActive);
        Assert.Null(Menu(host));
    }

    [Fact]
    public void ARightClickInAFieldFocusesItAndOpensTheMenuWithTheRightRowsEnabled()
    {
        using var host = Open();
        host.Platform.Clipboard.SetText("pasted");
        var (x, y) = InField(host, "field");
        RightClick(host, x, y);
        Assert.Equal(host.Page!.FindElement("field"), host.Page.FocusedElement);
        var menu = Menu(host)!;
        Assert.Equal("drawn", menu.Source);
        Assert.Equal(["Undo", "Redo", "Cut", "Copy", "Paste", "Delete", "Select All"], menu.Rows.Select(r => r.Label).ToArray());
        var enabled = menu.Rows.ToDictionary(r => r.Label, r => r.Enabled);
        Assert.False(enabled["Cut"]);
        Assert.False(enabled["Copy"]);
        Assert.True(enabled["Paste"]);
        Assert.True(enabled["Select All"]);

        Choose(host, "Select All");
        Assert.Equal("typed value", host.Page.GetSelectedText());
        RightClick(host, x, y);
        enabled = Menu(host)!.Rows.ToDictionary(r => r.Label, r => r.Enabled);
        Assert.True(enabled["Cut"]);
        Assert.True(enabled["Copy"]);
        Choose(host, "Cut");
        Assert.Equal("typed value", host.Platform.Clipboard.GetText());
        Assert.Equal("", Value(host, "field"));
        RightClick(host, x, y);
        Choose(host, "Paste");
        Assert.Equal("typed value", Value(host, "field"));
    }

    [Fact]
    public void AReadOnlyFieldAndSelectedPageTextOfferOnlyCopyAndSelectAll()
    {
        using var host = Open();
        var (x, y) = InField(host, "ro");
        RightClick(host, x, y);
        Assert.Equal(["Copy", "Select All"], Labels(host));
        Choose(host, "Select All");
        RightClick(host, x, y);
        Choose(host, "Copy");
        Assert.Equal("locked text", host.Platform.Clipboard.GetText());

        var p = Box(host, "para");
        host.MainWindow.Screen.SelectAllText();
        host.Step(0);
        RightClick(host, p.X + 14, p.Y + 20);
        Assert.Equal(["Copy", "Select All"], Labels(host));
    }

    [Fact]
    public void ARightClickOnNothingOpensNoMenu()
    {
        using var host = Open();
        RightClick(host, 200, 230);
        Assert.Null(Menu(host));
    }

    [Fact]
    public void ACancelledContextMenuEventKeepsTheDefaultMenuAway()
    {
        using var host = Open(setup: page => page.Events.AddEventListener(EventTarget.Of(page.FindElement("field")), "contextmenu", e => e.PreventDefault()));
        var (x, y) = InField(host, "field");
        RightClick(host, x, y);
        Assert.Null(Menu(host));
    }

    [Fact]
    public void TurningTheDefaultMenuOffLeavesTheEventForTheApp()
    {
        var seen = 0;
        using var host = Open(defaultMenu: false, setup: page => page.Events.AddEventListener(EventTarget.Of(page.FindElement("field")), "contextmenu", _ => seen++));
        var (x, y) = InField(host, "field");
        RightClick(host, x, y);
        Assert.Equal(1, seen);
        Assert.Null(Menu(host));
    }

    [Fact]
    public void TheMenuKeyOpensTheMenuAtTheCaret()
    {
        using var host = Open();
        var (x, y) = InField(host, "field");
        Input(host).PointerMove(host.Window.Id, x, y);
        Input(host).PointerButton(host.Window.Id, MouseButton.Left, true);
        Input(host).PointerButton(host.Window.Id, MouseButton.Left, false);
        host.Step(0);
        Assert.Null(Menu(host));
        Input(host).KeyPress(host.Window.Id, Key.Menu);
        host.Step(0);
        host.Step(0);
        Assert.NotNull(Menu(host));
        Input(host).KeyPress(host.Window.Id, Key.Escape);
        host.Step(0);
        host.Step(0);
        Assert.Null(Menu(host));
    }

    [Fact]
    public void ARightClickInAnEditingHostOffersTheEditingRows()
    {
        using var host = Open();
        host.Platform.Clipboard.SetText("X");
        var (x, y) = InField(host, "edit");
        RightClick(host, x, y);
        Assert.Equal(["Undo", "Redo", "Cut", "Copy", "Paste", "Delete", "Select All"], Labels(host));
        Choose(host, "Paste");
        Assert.Contains("X", host.MainWindow.Screen.TextOf("edit"));
    }

    [Fact]
    public void ShiftInsertPastesAndCtrlInsertCopies()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), "macOS has no Insert chords for the clipboard");
        using var host = Open();
        host.Platform.Clipboard.SetText("PASTE");
        var (x, y) = InField(host, "empty");
        var id = host.Window.Id;
        Input(host).PointerMove(id, x, y);
        Input(host).PointerButton(id, MouseButton.Left, true);
        Input(host).PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        Input(host).Key(id, Key.LeftShift, true);
        Input(host).KeyPress(id, Key.Insert);
        Input(host).Key(id, Key.LeftShift, false);
        host.Step(0);
        Assert.Equal("PASTE", Value(host, "empty"));

        host.Page!.SetSelection(host.Page.FindElement("empty"), 0, 3);
        Input(host).Key(id, Key.LeftControl, true);
        Input(host).KeyPress(id, Key.Insert);
        Input(host).Key(id, Key.LeftControl, false);
        host.Step(0);
        Assert.Equal("PAS", host.Platform.Clipboard.GetText());
    }

    [Fact]
    public void ShiftDeleteCutsTheSelection()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), "macOS has no Delete chords for the clipboard");
        using var host = Open();
        var (x, y) = InField(host, "field");
        var id = host.Window.Id;
        Input(host).PointerMove(id, x, y);
        Input(host).PointerButton(id, MouseButton.Left, true);
        Input(host).PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        host.Page!.SetSelection(host.Page.FindElement("field"), 0, 5);
        Input(host).Key(id, Key.LeftShift, true);
        Input(host).KeyPress(id, Key.Delete);
        Input(host).Key(id, Key.LeftShift, false);
        host.Step(0);
        Assert.Equal("typed", host.Platform.Clipboard.GetText());
        Assert.Equal(" value", Value(host, "field"));
    }

    [Fact]
    public void TheSystemMenuIsToldOnlyWhatChanged()
    {
        // A phone's menu that the user just picked from is closing; telling it again, unchanged, before the pick reaches the app opened a second one.
        var shown = default(AppWindow.TouchMenuShown);
        var rect = new ScreenRect(10, 20, 30, 40);
        Assert.True(shown.Changed(TextEditActions.Copy, rect));
        Assert.False(shown.Changed(TextEditActions.Copy, rect));
        Assert.True(shown.Changed(TextEditActions.Copy | TextEditActions.Paste, rect));
        Assert.True(shown.Changed(TextEditActions.Copy | TextEditActions.Paste, new ScreenRect(10, 21, 30, 40)));
        shown = default;
        Assert.True(shown.Changed(TextEditActions.Copy | TextEditActions.Paste, new ScreenRect(10, 21, 30, 40)));
    }

    [Fact]
    public void DraggingTheStartHandleLeftExtendsTheSelectionBackwards()
    {
        using var host = Open();
        var (x, y) = InField(host, "field", 80);
        LongPress(host, x, y);
        var screen = host.MainWindow.Screen;
        Assert.Equal("value", host.Page!.GetSelectedText());
        var start = screen.TouchHandles!.Value.Start;
        var s = host.Window.Scale > 0 ? host.Window.Scale : 1;
        var id = host.Window.Id;
        var from = (X: start.X / s, Y: (start.Y / s) + 10);
        Input(host).TouchDown(id, 2, from.X, from.Y);
        host.Step(0);
        var to = Box(host, "field").X + 14;
        for (var i = 1; i <= 6; i++)
        {
            Input(host).TouchMove(id, 2, from.X + ((to - from.X) * i / 6), from.Y);
            host.Step(0);
        }

        Input(host).TouchUp(id, 2, to, from.Y);
        host.Step(0);
        host.Step(0);
        var selected = host.Page!.GetSelectedText();
        Assert.EndsWith("value", selected);
        Assert.True(selected.Length > "value".Length, $"extended: '{selected}'");
    }

    [Fact]
    public void ARightClickOnSelectedPageTextOffersTheTextsMenuEvenWhileAFieldHasFocus()
    {
        using var host = Open();
        var (fx, fy) = InField(host, "field");
        var id = host.Window.Id;
        Input(host).PointerMove(id, fx, fy);
        Input(host).PointerButton(id, MouseButton.Left, true);
        Input(host).PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        host.Page!.SelectAllChildren(host.Page.FindElement("para"));
        host.Step(0);

        var p = Box(host, "para");
        RightClick(host, p.X + 14, p.Y + 20);
        Assert.Equal(["Copy", "Select All"], Labels(host));
        Choose(host, "Copy");
        Assert.Equal("Static words to select.", host.Platform.Clipboard.GetText());
    }

    private static bool IsEnabled(AppHost host, string label) => Menu(host)!.Rows.First(r => r.Label == label).Enabled;

    [Fact]
    public void UndoAndRedoAreGreyUntilThereIsSomethingToUndoOrRedo()
    {
        using var host = Open();
        var (x, y) = InField(host, "field");
        RightClick(host, x, y);
        Assert.False(IsEnabled(host, "Undo"));
        Assert.False(IsEnabled(host, "Redo"));
        Choose(host, "Select All");

        Input(host).Text(host.Window.Id, "new");
        host.Step(0);
        RightClick(host, x, y);
        Assert.True(IsEnabled(host, "Undo"));
        Assert.False(IsEnabled(host, "Redo"));
        Choose(host, "Undo");
        Assert.Equal("typed value", Value(host, "field"));
        RightClick(host, x, y);
        Assert.True(IsEnabled(host, "Redo"));
    }

    [Fact]
    public void ARightClickPutsTheCaretUnderThePointerButKeepsASelectionItLandsIn()
    {
        using var host = Open();
        var f = host.Page!.FindElement("field");
        var b = Box(host, "field");
        var right = b.X + b.W - 8;

        // Unfocused field: the click lands at the end of the text.
        RightClick(host, right, b.Y + (b.H / 2));
        Assert.True(host.Page.GetSelection(f, out var s0, out var e0));
        Assert.Equal(("typed value".Length, "typed value".Length), (s0, e0));
        Choose(host, "Select All");

        // Inside the selection: it stays.
        RightClick(host, b.X + 30, b.Y + (b.H / 2));
        Assert.True(host.Page.GetSelection(f, out var s1, out var e1));
        Assert.Equal((0, "typed value".Length), (s1, e1));
        Choose(host, "Copy");

        // Selection set elsewhere in the text: a click outside it moves the caret there.
        host.Page.SetSelection(f, 0, 2);
        host.Step(0);
        RightClick(host, b.X + 45, b.Y + (b.H / 2));
        Assert.True(host.Page.GetSelection(f, out var s2, out var e2));
        Assert.Equal(s2, e2);
        Assert.InRange(s2, 3, 8);
    }

    [Fact]
    public void PageDownInATextareaMovesTheCaretAndScrollsAndShiftExtends()
    {
        var lines = string.Join("\n", Enumerable.Range(1, 40).Select(i => "line " + i));
        using var host = AppHost.Create(new AppOptions("<body style='margin:0;font:16px/20px sans-serif'><textarea id='t' style='position:absolute;left:10px;top:10px;width:200px;height:100px;padding:0;border:0'>" + lines + "</textarea></body>")
        { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 160 });
        host.Step(0);
        var t = host.Page!.FindElement("t");
        var id = host.Window.Id;
        var b = Box(host, "t");
        Input(host).PointerMove(id, b.X + 20, b.Y + 5);
        Input(host).PointerButton(id, MouseButton.Left, true);
        Input(host).PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        host.Page.GetSelection(t, out var before, out _);
        Input(host).KeyPress(id, Key.PageDown);
        host.Step(0);
        host.Page.GetSelection(t, out var after, out var afterEnd);
        Assert.True(after > before, $"caret {before} -> {after}");
        Assert.Equal(after, afterEnd);
        Assert.True(host.Page.Layout.ScrollTop(t) > 0, "scrolled");

        Input(host).Key(id, Key.LeftShift, true);
        Input(host).KeyPress(id, Key.PageDown);
        Input(host).Key(id, Key.LeftShift, false);
        host.Step(0);
        host.Page.GetSelection(t, out var s, out var e);
        Assert.True(e > s, "Shift+PageDown extends");
    }

    [Fact]
    public void AMenuWithNothingToOfferAsksTheSystemForNoRows()
    {
        // An empty field that cannot be pasted into has no Cut, Copy, Paste or Select All; the system's floating menu refuses an empty list,
        // so the window must see that and show nothing.
        Assert.Equal(TextEditActions.None, AppWindow.StandardMenuActions(EditActions.None, canShare: true));
        Assert.Equal(TextEditActions.Copy | TextEditActions.Share, AppWindow.StandardMenuActions(EditActions.Copy, canShare: true));
        Assert.Equal(TextEditActions.Paste | TextEditActions.SelectAll, AppWindow.StandardMenuActions(EditActions.Paste | EditActions.SelectAll, canShare: true));
    }
}
