using OneApp.Editing;
using OnePlatform;
using OneRender.Interaction;
using Xunit;

namespace OneApp.Tests;

/// <summary>
/// The window's undo history and the keys and menu rows that drive it, on the headless backend: the app's own history takes Ctrl+Z, Ctrl+Shift+Z and
/// Ctrl+Y, a focused field's own history comes first, and a page that cancels the key keeps it.
/// </summary>
public sealed class UndoKeysTests
{
    private const string Page = "<body style='margin:0;font:16px sans-serif'>"
        + "<input id='field' value='' style='position:absolute;left:10px;top:10px;width:160px'>"
        + "<div id='guard' tabindex='0' style='position:absolute;left:10px;top:60px;width:160px;height:30px'>guard</div>"
        + "</body>";

    // Command on macOS, Control elsewhere: the modifier the platform's undo chord uses.
    private static readonly bool Mac = OperatingSystem.IsMacOS();
    private static readonly Key Mod = Mac ? Key.LeftMeta : Key.LeftControl;
    private static readonly Key Other = Mac ? Key.LeftControl : Key.LeftMeta;

    private static AppHost Open(Action<OneRender.Interaction.InteractivePage>? setup = null)
    {
        var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 140, Setup = setup });
        host.Step(0);
        return host;
    }

    private static void Chord(AppHost host, params Key[] keys)
    {
        var id = host.Window.Id;
        foreach (var k in keys)
        {
            host.Platform.Injector.Key(id, k, true);
        }

        host.Step(0);
        foreach (var k in keys.Reverse())
        {
            host.Platform.Injector.Key(id, k, false);
        }

        host.Step(0);
    }

    private static void Focus(AppHost host, string id) => host.Page!.Focus(host.Page.FindElement(id));

    private static string Edits(UndoHistory h) => h.UndoCount + "/" + h.RedoCount;

    [Fact]
    public void KeysUndoAndRedoTheAppsHistoryWhenNoFieldHasFocus()
    {
        using var host = Open();
        var n = 0;
        var h = host.MainWindow.UndoHistory;
        h.Do("inc", () => n++, () => n--);
        h.Do("inc", () => n++, () => n--);
        Focus(host, "guard");
        host.Step(0);

        Chord(host, Mod, Key.Z);
        Assert.Equal(1, n);
        Chord(host, Mod, Key.Z);
        Assert.Equal(0, n);
        if (Mac)
        {
            Chord(host, Mod, Key.LeftShift, Key.Z);
        }
        else
        {
            Chord(host, Mod, Key.Y);
        }

        Assert.Equal(1, n);
        Chord(host, Mod, Key.LeftShift, Key.Z);
        Assert.Equal(2, n);
        Assert.Equal("2/0", Edits(h));
    }

    [Fact]
    public void AFieldWithAnEditToUndoTakesTheKeyAndAnEmptyFieldPassesItOn()
    {
        using var host = Open();
        var n = 1;
        var h = host.MainWindow.UndoHistory;
        h.Do("inc", () => n++, () => n--);
        Focus(host, "field");
        host.Step(0);

        // Nothing typed yet: the field has no history, so the app's history gets the key.
        Chord(host, Mod, Key.Z);
        Assert.Equal(1, n);
        Chord(host, Mod, Key.LeftShift, Key.Z);
        Assert.Equal(2, n);

        // After typing, the field's own undo runs first and the app's history is untouched.
        host.Platform.Injector.Text(host.Window.Id, "abc");
        host.Step(0);
        Assert.Equal("abc", host.Page!.GetValue(host.Page.FindElement("field")));
        Chord(host, Mod, Key.Z);
        Assert.Equal("", host.Page.GetValue(host.Page.FindElement("field")));
        Assert.Equal(2, n);
        Assert.Equal("1/0", Edits(h));

        // The field has nothing more to undo: the next key is the app's.
        Chord(host, Mod, Key.Z);
        Assert.Equal(1, n);
    }

    [Fact]
    public void APageThatCancelsTheKeyKeepsItOutsideFields()
    {
        using var host = Open(p => p.Events.AddEventListener(EventTarget.Window, "keydown", e => e.PreventDefault()));
        var n = 1;
        host.MainWindow.UndoHistory.Do("inc", () => n++, () => n--);
        Focus(host, "guard");
        host.Step(0);
        Chord(host, Mod, Key.Z);
        Assert.Equal(2, n);
    }

    [Fact]
    public void TheMenuRowsNameTheStepAndFollowTheHistory()
    {
        using var host = Open();
        var w = host.MainWindow;
        var rows = w.UndoMenuItems();
        Assert.Equal(["Undo", "Redo"], rows.Select(r => r.Label));
        Assert.All(rows, r => Assert.False(r.Enabled));

        var n = 0;
        w.UndoHistory.Do("rename note", () => n = 1, () => n = 0);
        rows = w.UndoMenuItems();
        Assert.Equal("Undo rename note", rows[0].Label);
        Assert.True(rows[0].Enabled);
        Assert.False(rows[1].Enabled);
        Assert.Equal(Mac ? "Cmd+Z" : "Ctrl+Z", rows[0].Shortcut);
        Assert.Equal(Mac ? "Cmd+Shift+Z" : "Ctrl+Shift+Z", rows[1].Shortcut);

        rows[0].Click!();
        Assert.Equal(0, n);
        rows = w.UndoMenuItems();
        Assert.Equal("Redo rename note", rows[1].Label);
        rows[1].Click!();
        Assert.Equal(1, n);
    }

    [Fact]
    public void AWindowsHistoryCanBeSharedAndMustNotBeNull()
    {
        using var host = Open();
        var shared = new UndoHistory();
        host.MainWindow.UndoHistory = shared;
        Assert.Same(shared, host.MainWindow.UndoHistory);
        Assert.Throws<ArgumentNullException>(() => host.MainWindow.UndoHistory = null!);
    }

    [Fact]
    public void TheOtherPlatformsModifierDoesNotUndo()
    {
        using var host = Open();
        var n = 1;
        host.MainWindow.UndoHistory.Do("inc", () => n++, () => n--);
        Focus(host, "guard");
        host.Step(0);
        Chord(host, Other, Key.Z);
        Assert.Equal(2, n);
        Chord(host, Mod, Key.Z);
        Assert.Equal(1, n);
    }
}
