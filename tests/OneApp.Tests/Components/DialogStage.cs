using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component that opens a modal dialog and popovers and asks for fullscreen through element references.</summary>
public partial class DialogStage
{
    [State]
    public partial string Log { get; set; }

    [State]
    public partial string DlgLog { get; set; }

    public DialogStage()
    {
        Log = "";
        DlgLog = "";
    }

    public ElementRef Dlg { get; } = new();

    public ElementRef Pop { get; } = new();

    public ElementRef Pop2 { get; } = new();

    public ElementRef Stage { get; } = new();

    public bool KeepOpen { get; set; }

    public string? CloseWith { get; set; }

    private void OpenModal() => Dlg.ShowModal();

    private void OpenPlain() => Dlg.Show();

    private void DlgBefore() => DlgLog += "beforetoggle;";

    private void DlgToggled() => DlgLog += "toggle;";

    private void ShowMenu() => Pop.ShowPopover();

    private void ShowOther() => Pop2.ShowPopover();

    private void Full() => Stage.RequestFullscreen();

    private void Done() => Dlg.Close(CloseWith ?? "done");

    private void Cancelled(DomEvent e)
    {
        Log += "cancel;";
        if (KeepOpen)
        {
            e.PreventDefault();
        }
    }

    private void Closed() => Log += "close:" + Dlg.ReturnValue + ";";

    private void Before() => Log += "before;";

    private void Toggled() => Log += "toggle;";

    private void FullChanged() => Log += "full;";
}
