using System.Text;
using OneApp;

namespace TextTiming;

public static class Program
{
    // LINES sets the text length (default 15,000). ONEAPP_BACKEND=headless runs without a window; ONEAPP_PRESENTER=cpu forces the CPU presenter.
    public static int Main()
    {
        var lines = int.TryParse(Environment.GetEnvironmentVariable("LINES"), out var n) ? n : 15_000;
        var text = new StringBuilder();
        for (var i = 0; i < lines; i++)
        {
            text.Append("Line ").Append(i).Append(" of the long text, some words to fill it\n");
        }

        using var host = AppHost.Create(new AppOptions(new EditorPage(text.ToString()))
        {
            Title = "Text timing", AppId = "dev.example.texttiming", Width = 900, Height = 600,
        });
        host.Run();
        return 0;
    }
}
