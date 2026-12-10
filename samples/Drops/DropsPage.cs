using OneUI.Components;

namespace DropsApp;

/// <summary>A drop zone that lists what it receives, and an item that can be dragged out to other programs.</summary>
public partial class DropsPage
{
    [State]
    public partial string Log { get; set; }

    [State]
    public partial bool Hovering { get; set; }

    /// <summary>The file the item hands to whatever it is dropped on.</summary>
    public string ItemPath { get; set; } = "";

    public DropsPage() => Log = "";

    private void Add(string line) => Log = Log.Length == 0 ? line : Log + "\n" + line;

    private void Enter(DragEvent e)
    {
        // Canceling dragenter and dragover is what says "drop here"; the effect tells the other program what will happen.
        e.PreventDefault();
        e.DataTransfer.DropEffect = (e.DataTransfer.EffectAllowed & DragEffects.Copy) != 0 ? DragEffects.Copy : DragEffects.Move;
        Hovering = true;
    }

    private void Leave(DragEvent e) => Hovering = false;

    private void Drop(DragEvent e)
    {
        e.PreventDefault();
        Hovering = false;
        foreach (var file in e.DataTransfer.Files)
        {
            using var reader = new StreamReader(file.Open());
            var first = reader.ReadLine() ?? "";
            Add($"file {file.Name} ({file.Size} bytes): {(first.Length > 40 ? first[..40] : first)}");
        }

        foreach (var format in new[] { "text/plain", "text/html", "text/uri-list" })
        {
            if (e.DataTransfer.GetData(format) is { Length: > 0 } data)
            {
                Add($"{format}: {data}");
            }
        }
    }

    private void StartDrag(DragEvent e)
    {
        e.DataTransfer.SetData("text/plain", "Dragged from the Drops sample");
        e.DataTransfer.SetData("text/uri-list", new Uri(ItemPath).AbsoluteUri);
        e.DataTransfer.EffectAllowed = DragEffects.Copy | DragEffects.Move;
    }

    private void EndDrag(DragEvent e) => Add("drag ended: " + e.DataTransfer.DropEffect);
}
