using OnePlatform;
using OneRender.Interaction;

namespace OneApp;

/// <summary>
/// The page's copy and paste, wired to the system clipboard of the platform layer. The system clipboard carries text. What a copy or cut listener
/// puts beside it (HTML, other formats, files) is kept in this process for as long as the text it was copied with is still the clipboard's text, so
/// a paste in this app reads it back and another program's later copy never shows stale data.
/// </summary>
internal sealed class PlatformDataClipboard(PlatformClipboard clipboard) : IDataClipboard
{
    private string? _text;
    private readonly List<(string Type, string Data)> _extra = [];
    private readonly List<DataTransferFile> _files = [];

    public string? GetText() => clipboard.IsAvailable ? clipboard.GetText() : null;

    public void SetText(string text)
    {
        if (clipboard.IsAvailable)
        {
            clipboard.SetText(text);
        }

        Forget();
    }

    public void Read(DataTransfer data)
    {
        if (_text is null || !string.Equals(GetText(), _text, StringComparison.Ordinal))
        {
            Forget();
            return;
        }

        foreach (var (type, text) in _extra)
        {
            data.SetData(type, text);
        }

        foreach (var file in _files)
        {
            data.AddFile(file);
        }
    }

    public void Write(DataTransfer data)
    {
        var text = data.GetData("text/plain");
        var extra = new List<(string, string)>();
        foreach (var type in data.Types)
        {
            if (type is not ("Files" or "text/plain"))
            {
                extra.Add((type, data.GetData(type)));
            }
        }

        var files = data.Files.ToList();
        if (clipboard.IsAvailable)
        {
            clipboard.SetText(text);
        }

        Forget();
        if (extra.Count > 0 || files.Count > 0)
        {
            _text = text;
            _extra.AddRange(extra);
            _files.AddRange(files);
        }
    }

    private void Forget()
    {
        _text = null;
        _extra.Clear();
        _files.Clear();
    }
}
