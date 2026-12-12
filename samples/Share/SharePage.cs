using System.Text;
using OneApp;
using OneApp.Device;
using OneUI.Components;

namespace ShareSample;

/// <summary>Shares text with an address, or two generated files, and logs how each share ended.</summary>
public partial class SharePage
{
    private AppHost? _host;

    [State]
    public partial string Log { get; set; }

    /// <summary>Starts with an empty log.</summary>
    public SharePage() => Log = "ready";

    /// <summary>Gives the page the host whose shell it asks.</summary>
    public void Attach(AppHost host)
    {
        _host = host;
        // Files other apps share with this one arrive as documents.
        host.DocumentOpened += doc =>
        {
            using var stream = doc.OpenRead();
            using var reader = new StreamReader(stream);
            var text = reader.ReadToEnd();
            Say($"received {doc.Name} {text.Length} characters: {text.ReplaceLineEndings(" ").Trim()}");
        };
    }

    // The log is on the page, and on the process's output (logcat on Android) so a run can be checked without a screen.
    private void Say(string line)
    {
        Log = line + "\n" + Log;
        Console.WriteLine("share: " + line);
    }

    private void ShareText() =>
        _ = RunAsync(new ShareContent { Title = "A link", Text = "Have a look at this", Url = "https://example.com/oneapp" });

    private void ShareFiles() =>
        _ = RunAsync(new ShareContent
        {
            Title = "Two files",
            Text = "Notes and a table",
            Files =
            [
                DeviceFile.FromBytes("notes.txt", "text/plain", Encoding.UTF8.GetBytes("Notes from the share sample.\n")),
                DeviceFile.FromBytes("table.csv", "text/csv", Encoding.UTF8.GetBytes("name,count\nalpha,1\nbeta,2\n")),
            ],
        });

    private async Task RunAsync(ShareContent content)
    {
        try
        {
            var reply = await _host!.Shell.ShareAsync(content);
            Say($"share {reply.Outcome}" + (reply.Reason is { } r ? ": " + r : ""));
        }
        catch (Exception e)
        {
            Say("share failed " + e.GetType().Name + ": " + e.Message);
        }
    }
}
