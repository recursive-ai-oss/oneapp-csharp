using OneUI.Components;

namespace TodoSample;

/// <summary>Listens for the extended DOM event set and shows what each handler saw, for a page that drives the real events.</summary>
public partial class EventsStage
{
    [State]
    public partial string Log { get; set; }

    private void Add(string line) => Log = Log.Length == 0 ? line : Log + "\n" + line;

    private void OnPaste(ClipboardEvent e)
    {
        e.PreventDefault();
        Add($"paste:{e.ClipboardData.GetData("text/plain").Trim().ToUpperInvariant()}:files={e.ClipboardData.Files.Count}");
    }

    private void OnBeforeInput(InputEvent e)
    {
        if (e.Data == "x")
        {
            e.PreventDefault();
        }

        Add($"beforeinput:{e.InputType}:{e.Data}:composing={e.IsComposing}");
    }

    private void OnComposition(CompositionEvent e) => Add($"{e.Type}:{e.Data}");

    private void OnWheel(WheelEvent e) => Add($"wheel:ctrl={e.CtrlKey}:shift={e.ShiftKey}:dx={e.DeltaX}:dy={e.DeltaY}:mode={e.DeltaMode}");

    private void OnPointer(PointerEvent e) => Add($"{e.Type}:{e.PointerType}:p={e.Pressure}:buttons={e.Buttons}:id={e.PointerId}");

    private void OnClick(MouseEvent e) => Add($"click:detail={e.Detail}");

    private void OnTouch(TouchEvent e) => Add($"{e.Type}:touches={e.Touches.Count}:changed={e.ChangedTouches.Count}");

    private void OnDragStart(DragEvent e)
    {
        e.DataTransfer.SetData("text/plain", "payload");
        e.DataTransfer.EffectAllowed = DragEffects.Copy;
        Add("dragstart");
    }

    private int _overs;

    private void OnDragEnter(DragEvent e)
    {
        _overs++;
        e.PreventDefault();
        e.DataTransfer.DropEffect = DragEffects.Copy;
    }

    private void OnDrop(DragEvent e)
    {
        e.PreventDefault();
        Add($"drop:{e.DataTransfer.GetData("text/plain")}");
    }

    private void OnSelection(DomEvent e) => Add("selectionchange");
}
