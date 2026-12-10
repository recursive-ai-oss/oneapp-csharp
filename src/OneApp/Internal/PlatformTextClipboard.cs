using OnePlatform;
using OneRender.Interaction;

namespace OneApp;

/// <summary>The page's copy and paste, wired to the system clipboard of the platform layer.</summary>
internal sealed class PlatformTextClipboard(PlatformClipboard clipboard) : ITextClipboard
{
    public string? GetText() => clipboard.IsAvailable ? clipboard.GetText() : null;

    public void SetText(string text)
    {
        if (clipboard.IsAvailable)
        {
            clipboard.SetText(text);
        }
    }
}
