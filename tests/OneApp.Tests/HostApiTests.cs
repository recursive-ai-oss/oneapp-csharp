using OnePlatform;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>
/// What the page engine asks of its host, answered by the window: the file chooser of a file input, drags from other programs that script
/// listeners and text controls see as real drags, the clipboard events' data, and the focus starting point after a fragment link. The system's
/// side is the headless window's injected drag and clipboard and the shell's stand-in dialogs.
/// </summary>
public sealed class HostApiTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "oneapp-hostapi-" + Guid.NewGuid().ToString("N"));

    public HostApiTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static AppHost Open(string html, Action<InteractivePage>? setup = null) =>
        AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 420, Height = 300, Setup = setup });

    private static void Pump(AppHost host)
    {
        for (var i = 0; i < 6; i++)
        {
            // The chooser's answer comes back through the shell's own thread hop, which a step with a little time lets through.
            host.Step(25);
        }
    }

    // What a test waits for after a hop through the shell's worker threads (a chooser's answer, a dropped file read): the thing itself, not a count of
    // steps, so a busy machine only makes it slower.
    private static void PumpUntil(AppHost host, Func<bool> done, string what)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && clock.Elapsed < TimeSpan.FromSeconds(20))
        {
            host.Step(10);
        }

        Assert.True(done(), "timed out waiting for " + what);
    }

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
        Pump(host);
    }

    private static void Chord(AppHost host, Key key)
    {
        var modifier = OperatingSystem.IsMacOS() ? Key.LeftMeta : Key.LeftControl;
        var input = host.Platform.Injector;
        input.Key(host.Window.Id, modifier, true);
        input.KeyPress(host.Window.Id, key);
        input.Key(host.Window.Id, modifier, false);
        Pump(host);
    }

    private static (float X, float Y) Over(AppHost host, DragData data, string id)
    {
        var (x, y) = Center(host, id);
        var hooks = host.Window.TestHooks;
        Assert.True(hooks.DragEnter(data, DragActions.Copy | DragActions.Move, x, y));
        Pump(host);
        hooks.DragOver(x + 1, y + 1);
        Pump(host);
        return (x, y);
    }

    // ---- drags from other programs, seen by listeners on the page itself ------------------------------------------------------------------

    [Fact]
    public void AScriptListenerSeesTheFilesOfADropWithTheirContent()
    {
        var path = Path.Combine(_folder, "notes.txt");
        File.WriteAllText(path, "hello file");
        var seen = new List<string>();
        using var host = Open("<div id=\"zone\" style=\"width:300px;height:100px\">drop here</div>", p =>
        {
            p.Events.AddEventListener(p.DocumentTarget, "dragenter", e => e.PreventDefault());
            p.Events.AddEventListener(p.DocumentTarget, "dragover", e => e.PreventDefault());
            p.Events.AddEventListener(p.DocumentTarget, "drop", e =>
            {
                e.PreventDefault();
                var transfer = ((DragEvent)e).DataTransfer!;
                seen.Add("types=" + string.Join(",", transfer.Types));
                foreach (var file in transfer.Files)
                {
                    using var reader = new StreamReader(file.Open());
                    seen.Add($"{file.Name}|{file.Type}|{file.Size}|{reader.ReadToEnd()}");
                }
            });
        });
        host.Step(0);
        var data = new DragData();
        data.Files.Add(path);
        var (x, y) = Over(host, data, "zone");
        host.Window.TestHooks.Drop(x, y);
        PumpUntil(host, () => seen.Count >= 2, "the listener to see the dropped file");
        Assert.Equal(["types=Files", "notes.txt|text/plain|10|hello file"], seen);
        Assert.Equal(DragActions.Copy, host.Window.TestHooks.DropResult);
    }

    [Fact]
    public void TextDroppedOnATextControlIsInsertedWithoutAnyListener()
    {
        using var host = Open("<input id=\"box\" style=\"width:300px\" value=\"\">");
        host.Step(0);
        var (x, y) = Over(host, new DragData { Text = "dropped words" }, "box");
        Assert.Equal(DragActions.Copy, host.Window.TestHooks.DragAnswer);
        host.Window.TestHooks.Drop(x, y);
        Pump(host);
        var page = host.MainWindow.Page!;
        Assert.Equal("dropped words", page.GetValue(page.FindElement("box")));
        Assert.Equal(DragActions.Copy, host.Window.TestHooks.DropResult);
    }

    // ---- clipboard events ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void ACopyListenerSuppliesTextAndHtmlAndAPasteListenerReadsThemBack()
    {
        var pasted = new List<string>();
        using var host = Open("<input id=\"box\" style=\"width:300px\" value=\"abc\">", p =>
        {
            p.Events.AddEventListener(p.DocumentTarget, "copy", e =>
            {
                var data = ((ClipboardEvent)e).ClipboardData!;
                data.SetData("text/plain", "plain words");
                data.SetData("text/html", "<b>bold words</b>");
                e.PreventDefault();
            });
            p.Events.AddEventListener(p.DocumentTarget, "paste", e =>
            {
                var data = ((ClipboardEvent)e).ClipboardData!;
                pasted.Add(data.GetData("text/plain") + "|" + data.GetData("text/html"));
                e.PreventDefault();
            });
        });
        host.Step(0);
        Click(host, "box");
        Chord(host, Key.A);
        Chord(host, Key.C);
        Assert.Equal("plain words", host.Platform.Clipboard.GetText());
        Chord(host, Key.V);
        Assert.Equal(["plain words|<b>bold words</b>"], pasted);
    }

    [Fact]
    public void TextPutOnTheClipboardByAnotherProgramPastesWithoutStaleHtml()
    {
        var pasted = new List<string>();
        using var host = Open("<input id=\"box\" style=\"width:300px\" value=\"abc\">", p =>
        {
            p.Events.AddEventListener(p.DocumentTarget, "copy", e =>
            {
                var data = ((ClipboardEvent)e).ClipboardData!;
                data.SetData("text/plain", "mine");
                data.SetData("text/html", "<i>mine</i>");
                e.PreventDefault();
            });
            p.Events.AddEventListener(p.DocumentTarget, "paste", e => pasted.Add(((ClipboardEvent)e).ClipboardData!.GetData("text/plain") + "|" + ((ClipboardEvent)e).ClipboardData!.GetData("text/html")));
        });
        host.Step(0);
        Click(host, "box");
        Chord(host, Key.C);
        host.Platform.Clipboard.SetText("theirs");
        Chord(host, Key.V);
        Assert.Equal(["theirs|"], pasted);
    }

    [Fact]
    public void ACopyListenersHtmlCustomFormatAndFilesReachTheSystemClipboard()
    {
        var file = Path.Combine(Path.GetTempPath(), "clipboard-copy-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(file, "hello");
        try
        {
            using var host = Open("<input id=\"box\" style=\"width:300px\" value=\"abc\">", p =>
                p.Events.AddEventListener(p.DocumentTarget, "copy", e =>
                {
                    var data = ((ClipboardEvent)e).ClipboardData!;
                    data.SetData("text/plain", "plain words");
                    data.SetData("text/html", "<b>bold words</b>");
                    data.SetData("application/x-notes-item", "{\"id\":7}");
                    data.AddFile(new DataTransferFile("a.txt", "text/plain", 5, null, file));
                    e.PreventDefault();
                }));
            host.Step(0);
            Click(host, "box");
            Chord(host, Key.C);
            var clip = host.Platform.Clipboard;
            Assert.Equal("plain words", clip.GetText());
            Assert.Equal("<b>bold words</b>", clip.GetHtml());
            Assert.Equal("{\"id\":7}", System.Text.Encoding.UTF8.GetString(clip.GetData("application/x-notes-item")!));
            Assert.Equal([file], clip.GetFiles());
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void HtmlAndFilesCopiedInAnotherProgramReachAPasteListener()
    {
        var file = Path.Combine(Path.GetTempPath(), "clipboard-paste-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(file, "from outside");
        try
        {
            var seen = new List<string>();
            using var host = Open("<input id=\"box\" style=\"width:300px\" value=\"abc\">", p =>
                p.Events.AddEventListener(p.DocumentTarget, "paste", e =>
                {
                    var data = ((ClipboardEvent)e).ClipboardData!;
                    seen.Add(data.GetData("text/plain") + "|" + data.GetData("text/html") + "|" + string.Join(",", data.Files.Select(f => f.Name + ":" + f.Size)));
                    e.PreventDefault();
                }));
            host.Step(0);
            Click(host, "box");
            var content = new OnePlatform.ClipboardContent { Text = "theirs", Html = "<u>theirs</u>", Files = [file] };
            Assert.True(host.Platform.Clipboard.Set(content));
            Chord(host, Key.V);
            Assert.Equal(["theirs|<u>theirs</u>|" + Path.GetFileName(file) + ":12"], seen);
        }
        finally
        {
            File.Delete(file);
        }
    }

    // ---- fragment links ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void TabAfterAFragmentLinkContinuesFromItsTarget()
    {
        const string html = """
            <button id="first">first</button>
            <a id="go" href="#section">go</a>
            <button id="before">before</button>
            <div style="height:600px">spacer</div>
            <h2 id="section">Section</h2>
            <button id="after">after</button>
            """;
        using var host = Open(html);
        host.Step(0);
        Click(host, "go");
        host.Platform.Injector.KeyPress(host.Window.Id, Key.Tab);
        Pump(host);
        var page = host.MainWindow.Page!;
        Assert.Equal("after", page.GetAttribute(page.FocusedElement, "id"));
    }

    // ---- the file chooser -----------------------------------------------------------------------------------------------------------------

    private const string FileForm = "<input id=\"f\" type=\"file\" multiple accept=\".txt,image/png\"><div id=\"other\">x</div>";

    [Fact]
    public void ClickingAFileInputOpensTheSystemChooserWithItsAcceptAndMultiple()
    {
        using var host = Open(FileForm);
        host.Step(0);
        Click(host, "f");
        var dialog = Assert.Single(host.Shell.Simulation.Dialogs);
        Assert.Equal(SimulatedDialogKind.OpenFiles, dialog.Kind);
        Assert.True(dialog.Options.Multiple);
        var globs = dialog.Options.Filters.SelectMany(f => f.Globs).ToArray();
        Assert.Contains("*.txt", globs);
        Assert.Contains("*.png", globs);
        dialog.Complete(null);
        Pump(host);
    }

    [Fact]
    public void ChoosingFilesFillsTheInputAndFiresInputAndChange()
    {
        var a = Path.Combine(_folder, "a.txt");
        var b = Path.Combine(_folder, "b.png");
        File.WriteAllText(a, "aaaa");
        File.WriteAllText(b, "bb");
        var fired = new List<string>();
        using var host = Open(FileForm, p =>
        {
            p.Events.AddEventListener(p.DocumentTarget, "input", e => fired.Add("input"));
            p.Events.AddEventListener(p.DocumentTarget, "change", e => fired.Add("change"));
            p.Events.AddEventListener(p.DocumentTarget, "cancel", e => fired.Add("cancel"));
        });
        host.Step(0);
        Click(host, "f");
        Assert.Single(host.Shell.Simulation.Dialogs).Complete([a, b]);
        PumpUntil(host, () => fired.Contains("change"), "the chosen files to reach the input");
        var page = host.MainWindow.Page!;
        var files = page.GetFiles(page.FindElement("f"));
        Assert.Equal(["a.txt|4|text/plain", "b.png|2|image/png"], files.Select(x => $"{x.Name}|{x.Size}|{x.Type}"));
        Assert.Equal(["input", "change"], fired);
    }

    [Fact]
    public void AFolderInputOpensTheFolderChooserAndTakesEveryFileWithItsRelativePath()
    {
        var photos = Path.Combine(_folder, "photos");
        Directory.CreateDirectory(Path.Combine(photos, "2024"));
        File.WriteAllText(Path.Combine(photos, "a.txt"), "aaaa");
        File.WriteAllText(Path.Combine(photos, "2024", "b.png"), "bb");
        var fired = new List<string>();
        using var host = Open("<input id=\"d\" type=\"file\" webkitdirectory>", p => p.Events.AddEventListener(p.DocumentTarget, "change", e => fired.Add("change")));
        host.Step(0);
        Click(host, "d");
        var dialog = Assert.Single(host.Shell.Simulation.Dialogs);
        Assert.Equal(SimulatedDialogKind.OpenFolder, dialog.Kind);
        dialog.Complete([photos]);
        PumpUntil(host, () => fired.Contains("change"), "the folder's files to reach the input");
        var files = host.MainWindow.GetInputFiles("d");
        Assert.Equal(["photos/2024/b.png", "photos/a.txt"], files.Select(f => f.RelativePath));
        Assert.Equal(["b.png", "a.txt"], files.Select(f => f.Name));
    }

    [Fact]
    public void CancellingTheChooserFiresCancelAndChangesNothing()
    {
        var fired = new List<string>();
        using var host = Open(FileForm, p =>
        {
            p.Events.AddEventListener(p.DocumentTarget, "change", e => fired.Add("change"));
            p.Events.AddEventListener(p.DocumentTarget, "cancel", e => fired.Add("cancel"));
        });
        host.Step(0);
        Click(host, "f");
        Assert.Single(host.Shell.Simulation.Dialogs).Complete(null);
        PumpUntil(host, () => fired.Contains("cancel"), "the cancel event");
        var page = host.MainWindow.Page!;
        Assert.Empty(page.GetFiles(page.FindElement("f")));
        Assert.Equal(["cancel"], fired);
    }

    [Fact]
    public void AColorInputWithNoSystemPickerShowsThePagesOwnPopup()
    {
        using var host = Open("<input id=\"c\" type=\"color\" value=\"#336699\">");
        host.Step(0);
        Click(host, "c");
        var page = host.MainWindow.Page!;
        Assert.True(page.IsPickerOpen(page.FindElement("c")));
        Assert.Empty(host.Shell.Simulation.Dialogs);
    }

    // ---- system fonts ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AnyLengthOfTextInTheSystemsOwnFontsShapesWithoutCrashing()
    {
        // The fonts a Mac installs shape through morx tables; a first run of 17 to 32 clusters overran a buffer in an earlier engine build.
        var families = new[] { "system-ui", "-apple-system", "Menlo", "'Helvetica Neue'", "Geneva", "Optima", "'Lucida Grande'", "Courier", "Palatino", "sans-serif" };
        var html = string.Concat(families.Select((f, i) => $"<p id=\"p{i}\" style=\"font-family:{f};font-size:14px;margin:0;white-space:nowrap\"></p>"));
        using var host = AppHost.Create(new AppOptions(html) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 900, Height = 400 });
        host.Step(0);
        var page = host.MainWindow.Page!;
        for (var length = 1; length <= 70; length++)
        {
            var text = string.Concat(Enumerable.Range(0, length).Select(n => (char)('a' + ((n * 7) % 26))));
            for (var i = 0; i < families.Length; i++)
            {
                page.SetTextContent(page.FindElement("p" + i), text, TestContext.Current.CancellationToken);
            }

            host.Step(0);
        }

        Assert.True(host.BoundsOf("p0")!.Value.W > 0);
    }
}
