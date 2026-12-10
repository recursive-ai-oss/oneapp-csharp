using System.Runtime.InteropServices;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>
/// <c>&lt;input type=color&gt;</c> opens the system's colour dialog where there is one (Windows, macOS). The dialog of this process is found by its
/// class and title and answered with its own OK or Cancel button, so the run never touches another program's window.
/// </summary>
public sealed partial class ColorInputTests
{
    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindow(string className, string title);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    private static partial int PostMessage(nint window, uint message, nuint wParam, nint lParam);

    [Theory]
    [InlineData(1u, true)] // IDOK: the page is told, even when the colour is the one it had
    [InlineData(2u, false)] // IDCANCEL: nothing changes
    public void TheSystemDialogAnswersAColourInput(uint button, bool changes)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the system colour dialog is Windows and macOS only");
        using var host = AppHost.Create(new AppOptions("<input id=\"c\" type=\"color\" value=\"#0a141e\" style=\"width:100px;height:40px\">")
        {
            Width = 320,
            Height = 200,
            UseGpu = false,
            AppId = "org.example.ColorInput",
            Title = "Colour",
        });
        host.Step(0);
        var page = host.MainWindow.Page!;
        var events = new List<string>();
        page.Events.AddEventListener(page.DocumentTarget, "input", e => events.Add("input"));
        page.Events.AddEventListener(page.DocumentTarget, "change", e => events.Add("change"));

        var b = host.BoundsOf("c")!.Value;
        var inj = host.Platform.Injector;
        var id = host.Window.Id;
        inj.PointerMove(id, b.X + (b.W / 2), b.Y + (b.H / 2));
        inj.PointerButton(id, OnePlatform.MouseButton.Left, true);
        inj.PointerButton(id, OnePlatform.MouseButton.Left, false);
        host.Step(0);

        nint dialog = 0;
        var end = Environment.TickCount64 + 10_000;
        while (dialog == 0 && Environment.TickCount64 < end)
        {
            host.Step(20);
            dialog = FindWindow("#32770", "Color");
        }

        Assert.NotEqual(0, dialog);
        // The engine's own popup stays closed: the system dialog took the request.
        Assert.Empty(events);
        if (int.TryParse(Environment.GetEnvironmentVariable("ONEAPP_TEST_HOLD_MS"), out var hold) && hold > 0)
        {
            // Stepping rather than awaiting: the host's synchronization context only runs continuations while the loop steps.
            var until = Environment.TickCount64 + hold;
            while (Environment.TickCount64 < until)
            {
                host.Step(20);
            }
        }

        Assert.NotEqual(0, PostMessage(dialog, 0x0111 /* WM_COMMAND */, button, 0));
        end = Environment.TickCount64 + 10_000;
        while (changes && events.Count < 2 && Environment.TickCount64 < end)
        {
            host.Step(20);
        }

        host.Step(100);
        Assert.Equal(changes ? ["input", "change"] : [], events);
        Assert.Equal("#0a141e", page.GetValue(page.FindElement("c")));
    }
}
