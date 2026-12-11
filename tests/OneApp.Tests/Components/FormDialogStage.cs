using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A component with a modal dialog that holds a <c>method="dialog"</c> form, for the focus order when the form closes it.</summary>
public partial class FormDialogStage
{
    [State]
    public partial string Log { get; set; }

    public FormDialogStage() => Log = "";

    public ElementRef Dlg { get; } = new();

    private void OpenModal() => Dlg.ShowModal();

    private void CloseScripted() => Dlg.Close("scripted");

    private void Closed() => Log += "close:" + Dlg.ReturnValue + ";";
}
