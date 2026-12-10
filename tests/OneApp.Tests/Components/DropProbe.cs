using OneUI.Components;

namespace OneApp.Tests;

/// <summary>A drop zone, a place nothing listens on and a draggable item, recording what each drag event carried.</summary>
public partial class DropProbe
{
    public List<string> Log { get; } = [];

    /// <summary>What a dragover answers: the effect to set, or null to leave the drag uncancelled (refuse it).</summary>
    public DragEffects? Answer { get; set; } = DragEffects.Copy;

    public bool CancelDrop { get; set; } = true;

    public string Types { get; private set; } = "";

    public string Dropped { get; private set; } = "";

    public string Content { get; private set; } = "";

    public List<string?> Paths { get; } = [];

    public string ItemPath { get; set; } = "";

    private void OnEnter(DragEvent e)
    {
        Types = string.Join(",", e.DataTransfer.Types);
        Log.Add("dragenter");
        e.PreventDefault();
    }

    private void OnOver(DragEvent e)
    {
        if (Answer is { } effect)
        {
            e.PreventDefault();
            e.DataTransfer.DropEffect = effect;
        }

        if (!Log.Contains("dragover"))
        {
            Log.Add("dragover");
        }
    }

    private void OnLeave(DragEvent e) => Log.Add("dragleave");

    private void OnDrop(DragEvent e)
    {
        if (CancelDrop)
        {
            e.PreventDefault();
        }

        Types = string.Join(",", e.DataTransfer.Types);
        var parts = new List<string>();
        foreach (var file in e.DataTransfer.Files)
        {
            using var stream = file.Open();
            using var reader = new StreamReader(stream);
            Content = reader.ReadToEnd();
            parts.Add($"{file.Name}|{file.MimeType}|{file.Size}");
            Paths.Add(file.Path);
        }

        parts.Add("text=" + e.DataTransfer.GetData("text/plain"));
        parts.Add("html=" + e.DataTransfer.GetData("text/html"));
        parts.Add("url=" + e.DataTransfer.GetData("text/uri-list"));
        Dropped = string.Join(";", parts);
        Log.Add($"drop:{e.DataTransfer.DropEffect}:{e.ClientX:0}");
    }

    private void OnDragStart(DragEvent e)
    {
        e.DataTransfer.SetData("text/plain", "an item");
        e.DataTransfer.SetData("text/uri-list", new Uri(ItemPath).AbsoluteUri);
        e.DataTransfer.EffectAllowed = DragEffects.Copy | DragEffects.Move;
        Log.Add("dragstart");
    }

    private void OnDragEnd(DragEvent e) => Log.Add("dragend:" + e.DataTransfer.DropEffect);
}
