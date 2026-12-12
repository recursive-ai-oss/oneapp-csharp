using System.Text;
using OneApp.Browser;
using OneApp.Device;
using OneUI.Components;

namespace ShareSample;

/// <summary>Shares text with an address, or two generated files, through the browser's share sheet, and logs how each share ended.</summary>
public partial class SharePage
{
    [State]
    public partial string Log { get; set; }

    /// <summary>Starts with an empty log.</summary>
    public SharePage() => Log = "ready";

    private void Say(string line) => Log = line + "\n" + Log;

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
            var reply = await BrowserHost.ShareAsync(content);
            Say($"share {reply.Outcome}" + (reply.Reason is { } r ? ": " + r : ""));
        }
        catch (Exception e)
        {
            Say("share failed " + e.GetType().Name + ": " + e.Message);
        }
    }
}
