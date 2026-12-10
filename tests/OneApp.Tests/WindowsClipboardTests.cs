using System.Diagnostics;
using OnePlatform;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>
/// The page's copy and paste against another program on Windows: PowerShell reads what a <c>copy</c> listener supplied and puts HTML and a file
/// on the clipboard for a <c>paste</c> listener to receive.
/// </summary>
public sealed class WindowsClipboardTests
{
    private static string PowerShell(string script)
    {
        var start = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", script]) { RedirectStandardOutput = true, UseShellExecute = false };
        using var p = Process.Start(start)!;
        var text = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(30_000), "powershell did not finish");
        return text;
    }

    private static void Chord(AppHost host, Key key)
    {
        var input = host.Platform.Injector;
        input.Key(host.Window.Id, Key.LeftControl, true);
        input.KeyPress(host.Window.Id, key);
        input.Key(host.Window.Id, Key.LeftControl, false);
        for (var i = 0; i < 6; i++)
        {
            host.Step(25);
        }
    }

    [Fact]
    public void HtmlAndFilesGoThroughTheWindowsClipboardBothWays()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "needs the Windows clipboard and PowerShell");
        var file = Path.Combine(Path.GetTempPath(), "oneapp-clip-" + Guid.NewGuid().ToString("N")[..8] + ".txt");
        File.WriteAllText(file, "from outside");
        try
        {
            var seen = new List<string>();
            using var host = AppHost.Create(new AppOptions("<input id=\"box\" style=\"width:300px\" value=\"abc\">")
            {
                Width = 420,
                Height = 300,
                UseGpu = false,
                AppId = "org.example.Clip",
                Title = "Clip",
                Setup = p =>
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
                        seen.Add(data.GetData("text/plain") + "|" + data.GetData("text/html") + "|" + string.Join(",", data.Files.Select(f => f.Name)));
                        e.PreventDefault();
                    });
                },
            });
            host.Step(0);
            var b = host.BoundsOf("box")!.Value;
            var inj = host.Platform.Injector;
            inj.PointerMove(host.Window.Id, b.X + 10, b.Y + (b.H / 2));
            inj.PointerButton(host.Window.Id, MouseButton.Left, true);
            inj.PointerButton(host.Window.Id, MouseButton.Left, false);
            host.Step(25);

            Chord(host, Key.C);
            var html = PowerShell("Get-Clipboard -TextFormat Html");
            Assert.Contains("<b>bold words</b>", html, StringComparison.Ordinal);
            Assert.Equal("plain words", PowerShell("Get-Clipboard").Trim());

            PowerShell("Set-Clipboard -Value '<u>theirs</u>' -AsHtml");
            Chord(host, Key.V);
            Assert.Single(seen);
            Assert.Contains("<u>theirs</u>", seen[0], StringComparison.Ordinal);
            Assert.Contains("theirs", seen[0], StringComparison.Ordinal);

            PowerShell($"Set-Clipboard -Path '{file}'");
            Chord(host, Key.V);
            Assert.Equal(2, seen.Count);
            Assert.EndsWith("|" + Path.GetFileName(file), seen[1], StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
