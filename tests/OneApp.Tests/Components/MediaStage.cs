using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component with a video it drives from C#, and handlers for the element's media events.</summary>
public partial class MediaStage
{
    [State]
    public partial string Src { get; set; }

    [State]
    public partial string Log { get; set; }

    public MediaStage()
    {
        Src = "";
        Log = "";
    }

    public ElementRef Clip { get; } = new();

    public int Ticks { get; private set; }

    private void Loaded() => Log += "metadata;";

    private void Played() => Log += "play;";

    private void Tick() => Ticks++;

    private void Turned() => Log += "volume;";

    private void Done() => Log += "ended;";
}
