using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Dialogs with each closedby value, opened non-modally and modally, to check which ones a close request (Escape) closes.</summary>
public partial class ClosedByStage
{
    [State]
    public partial string Log { get; set; }

    public ClosedByStage() => Log = "";

    public ElementRef Plain { get; } = new();

    public ElementRef Request { get; } = new();

    public ElementRef Any { get; } = new();

    public ElementRef None { get; } = new();

    public ElementRef Modal { get; } = new();

    public ElementRef Pop { get; } = new();

    private void ShowPlain() => Plain.Show();

    private void ShowRequest() => Request.Show();

    private void ShowAny() => Any.Show();

    private void ShowNone() => None.ShowModal();

    private void ShowModal() => Modal.ShowModal();

    private void ShowPop() => Pop.ShowPopover();

    private void Cancelled() => Log += "cancel;";

    private void Closed() => Log += "close;";
}
