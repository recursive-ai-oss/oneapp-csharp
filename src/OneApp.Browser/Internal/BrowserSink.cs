using System.Runtime.Versioning;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>The change-set sink of one custom element: packs each commit and hands it to the bridge, which applies it to the real DOM.</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserSink(int host) : IChangeSink
{
    private readonly ChangeEncoder _encoder = new();

    public void Apply(ChangeSet changes) => Interop.Apply(host, _encoder.Encode(changes));
}
