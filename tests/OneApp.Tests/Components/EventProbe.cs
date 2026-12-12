using OneUI.Components;

namespace OneApp.Tests;

/// <summary>Listens for the extended event set and records what each handler saw.</summary>
public partial class EventProbe
{
    public List<string> Log { get; } = [];

    public WheelEvent? LastWheel { get; private set; }

    public PointerEvent? LastPointer { get; private set; }

    public List<MouseEvent> Clicks { get; } = [];

    public bool BlockTyping { get; set; }

    public bool SanitisePaste { get; set; }

    public string? DroppedText { get; private set; }

    private void OnPaste(ClipboardEvent e)
    {
        Log.Add("paste:" + e.ClipboardData.GetData("text/plain"));
        if (SanitisePaste)
        {
            e.PreventDefault();
            // The app inserts its own cleaned text.
            Pasted = e.ClipboardData.GetData("text/plain").Trim().ToUpperInvariant();
        }
    }

    public string Pasted { get; private set; } = "";

    private void OnBeforeInput(InputEvent e)
    {
        Log.Add($"beforeinput:{e.InputType}:{e.Data}");
        if (BlockTyping)
        {
            e.PreventDefault();
        }
    }

    private void OnInput(InputEvent e) => Log.Add($"input:{e.InputType}:{e.Data}:composing={e.IsComposing}");

    private void OnKey(KeyboardEvent e) => Log.Add($"keydown:{e.Key}:composing={e.IsComposing}:loc={(int)e.Location}");

    private void OnComposition(CompositionEvent e) => Log.Add($"{e.Type}:{e.Data}");

    private void OnWheel(WheelEvent e)
    {
        LastWheel = e;
        Log.Add($"wheel:ctrl={e.CtrlKey}:shift={e.ShiftKey}:dx={e.DeltaX}:dy={e.DeltaY}");
    }

    /// <summary>Counts pointer events in state the page shows, so a pointer handler changes the document while the event is in flight.</summary>
    [State]
    public partial int Hits { get; set; }

    private void OnPointer(PointerEvent e)
    {
        LastPointer = e;
        Hits++;
        Log.Add($"{e.Type}:{e.PointerType}:p={e.Pressure}:buttons={e.Buttons}:primary={e.IsPrimary}");
    }

    private void OnClick(MouseEvent e) => Clicks.Add(e);

    private void OnDragStart(DragEvent e)
    {
        e.DataTransfer.SetData("text/plain", "payload");
        e.DataTransfer.EffectAllowed = DragEffects.Copy;
        Log.Add("dragstart");
    }

    private void OnDragEnter(DragEvent e)
    {
        if (e.Type == "dragenter")
        {
            e.PreventDefault();
        }

        if (!Log.Contains(e.Type))
        {
            Log.Add(e.Type);
        }
    }

    private void OnDragEnd(DragEvent e) => Log.Add("dragend:" + e.DataTransfer.DropEffect);

    private void OnDragOver(DragEvent e)
    {
        e.PreventDefault();
        e.DataTransfer.DropEffect = DragEffects.Copy;
        Log.Add("dragover");
    }

    private void OnDrop(DragEvent e)
    {
        e.PreventDefault();
        DroppedText = e.DataTransfer.GetData("text/plain");
        Log.Add("drop:" + DroppedText);
    }

    private void OnSelection(DomEvent e) => Log.Add("selectionchange");
}
