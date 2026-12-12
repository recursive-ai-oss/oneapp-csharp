#if ONEAPP_HARNESS
using OneApp.Editing;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>
/// The app's menu bar on the desktops whose menu bar is always there (Windows): <c>SetMenuBar</c> puts the menus in the system's bar, the
/// in-page strip is never wanted (<c>IsMenuBarShown</c>), and the Edit menu's Undo and Redo rows follow the history and run it.
/// </summary>
[Collection("Harness listeners")]
public sealed class MenuBarDesktopTests : IDisposable
{
    private readonly string _dir = Path.Combine(OneApp.Harness.HarnessDirectory.Resolve(), "b" + Guid.NewGuid().ToString("N")[..8]);

    public MenuBarDesktopTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void TheMenusAreInTheSystemBarAndTheEditRowsRunTheHistory()
    {
        // The system menu bar is the window's own. Cocoa creates its windows only on the process's main thread, which a test runner's threads are not, so macOS
        // is driven through a running app instead; Linux has the global menu tests.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the system menu bar is read on Windows; see the comment");
        using var host = AppHost.Create(new AppOptions("<p>x</p>")
        {
            // A real window of the system's own backend: the menu bar belongs to it.
            UseGpu = false,
            Width = 320,
            Height = 200,
            DesktopServices = DesktopServicesMode.Real,
            Harness = "unix:" + Path.Combine(_dir, "app.sock"),
        });
        var picked = new List<string>();
        var shownChanges = 0;
        host.Shell.MenuBarShownChanged += () => shownChanges++;
        var history = host.MainWindow.UndoHistory;
        var n = 0;

        void Menus() => host.Shell.SetMenuBar(
        [
            new MenuBarMenu("File", new Menu(new MenuItem("Open", () => picked.Add("open")) { Shortcut = "Ctrl+O" })),
            new MenuBarMenu("Edit", new Menu([.. host.MainWindow.UndoMenuItems()])),
        ]);

        Menus();
        history.Changed += Menus;
        Assert.True(host.Shell.IsMenuBarShown);
        Assert.Equal(0, shownChanges);
        history.Do("add one", () => n++, () => n--);
        Assert.True(host.Shell.IsMenuBarShown);

        HarnessTests.Drive(host, null, async s =>
        {
            var bar = (await s.Call("menu_bar")).Json;
            var menus = bar.GetProperty("menus");
            Assert.Equal("File", menus[0].GetProperty("title").GetString());
            Assert.Equal("Edit", menus[1].GetProperty("title").GetString());
            var edit = menus[1].GetProperty("items");
            Assert.Equal("Undo add one", edit[0].GetProperty("title").GetString());
            Assert.True(edit[0].GetProperty("enabled").GetBoolean());
            Assert.Equal("Redo", edit[1].GetProperty("title").GetString());
            Assert.False(edit[1].GetProperty("enabled").GetBoolean());

            var chosen = await s.Call("menu_bar", """{"path":"File > Open"}""");
            Assert.False(chosen.IsError, chosen.Json.ToString());
            return 0;
        });
        Assert.Equal(["open"], picked);

        HarnessTests.Drive(host, null, async s =>
        {
            var undo = await s.Call("menu_bar", """{"path":"Edit > Undo add one"}""");
            Assert.False(undo.IsError, undo.Json.ToString());
            return 0;
        });
        Assert.Equal(0, n);
        host.Step(0);

        // The rows were rebuilt from the history: Redo now names the step and Undo is greyed.
        HarnessTests.Drive(host, null, async s =>
        {
            var edit = (await s.Call("menu_bar")).Json.GetProperty("menus")[1].GetProperty("items");
            Assert.Equal("Undo", edit[0].GetProperty("title").GetString());
            Assert.False(edit[0].GetProperty("enabled").GetBoolean());
            Assert.Equal("Redo add one", edit[1].GetProperty("title").GetString());
            Assert.True(edit[1].GetProperty("enabled").GetBoolean());
            return 0;
        });
        Assert.Equal(0, shownChanges);
    }
}
#endif
