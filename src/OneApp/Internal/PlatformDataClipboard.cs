using System.Text;
using OneApp.Rendering;
using OnePlatform;
using OneRender.Interaction;

namespace OneApp;

/// <summary>
/// The page's copy and paste, wired to the system clipboard of the platform layer. Text, HTML, files and custom formats all travel on the
/// system clipboard, so a paste in another program receives what a copy listener supplied and a paste listener here sees what other
/// programs copied.
/// </summary>
/// <remarks>
/// A system clipboard cannot be asked which custom formats it holds, so a paste lists the formats this app has written (when another program
/// has copied since, the system no longer holds them and they are absent). HTML and files are always asked for.
/// </remarks>
internal sealed class PlatformDataClipboard(PlatformClipboard clipboard) : IDataClipboard
{
    private readonly HashSet<string> _written = new(StringComparer.OrdinalIgnoreCase);

    public string? GetText() => clipboard.IsAvailable ? clipboard.GetText() : null;

    public void SetText(string text)
    {
        if (clipboard.IsAvailable)
        {
            clipboard.SetText(text);
        }

        _written.Clear();
    }

    public void Read(DataTransfer data)
    {
        if (!clipboard.IsAvailable)
        {
            return;
        }

        if (clipboard.GetHtml() is { Length: > 0 } html)
        {
            data.SetData("text/html", html);
        }

        if (clipboard.GetFiles() is { } files)
        {
            foreach (var path in files)
            {
                PageScreen.AddFile(data, path);
            }
        }

        foreach (var type in _written)
        {
            if (clipboard.GetData(type) is { } bytes)
            {
                data.SetData(type, Encoding.UTF8.GetString(bytes));
            }
        }
    }

    public void Write(DataTransfer data)
    {
        if (!clipboard.IsAvailable)
        {
            return;
        }

        var content = new ClipboardContent { Text = data.GetData("text/plain") };
        var written = new List<string>();
        foreach (var type in data.Types)
        {
            if (type is "Files" || type.Equals("text/plain", StringComparison.OrdinalIgnoreCase) || type.Equals("text/html", StringComparison.OrdinalIgnoreCase) || type.Equals("text/uri-list", StringComparison.OrdinalIgnoreCase))
            {
                if (type.Equals("text/html", StringComparison.OrdinalIgnoreCase))
                {
                    content.Html = data.GetData(type);
                }

                continue;
            }

            try
            {
                content.SetData(type, Encoding.UTF8.GetBytes(data.GetData(type)));
                written.Add(type);
            }
            catch (ArgumentException)
            {
                // A name the system cannot carry as a format (not type/subtype), or too large: the other formats still go.
            }
        }

        var paths = data.Files.Select(static f => f.Handle as string).Where(static p => p is not null).Select(static p => p!).ToList();
        if (paths.Count > 0)
        {
            content.Files = paths;
        }

        clipboard.Set(content);
        _written.Clear();
        _written.UnionWith(written);
    }
}
