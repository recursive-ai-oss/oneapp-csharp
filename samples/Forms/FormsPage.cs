using OneUI.Components;

namespace FormsApp;

/// <summary>A file input, a colour and a date input, a drop zone and a text field whose copy and paste carry HTML, logging what the page sees.</summary>
public partial class FormsPage
{
    [State]
    public partial string Log { get; set; }

    [State]
    public partial string Hint { get; set; }

    public FormsPage()
    {
        Log = "";
        Hint = "Drop files here";
    }

    /// <summary>Adds a line to the log.</summary>
    public void Add(string line) => Log = Log.Length == 0 ? line : Log + "\n" + line;

    private void Over(DragEvent e)
    {
        e.PreventDefault();
        e.DataTransfer.DropEffect = DragEffects.Copy;
        Hint = "Release to drop";
    }

    private void Drop(DragEvent e)
    {
        e.PreventDefault();
        Hint = "Drop files here";
        foreach (var file in e.DataTransfer.Files)
        {
            using var reader = new StreamReader(file.Open());
            Add($"drop {file.Name} ({file.Size} bytes): {reader.ReadLine()}");
        }
    }

    private void Copy(ClipboardEvent e)
    {
        e.PreventDefault();
        e.ClipboardData.SetData("text/plain", "copied words");
        e.ClipboardData.SetData("text/html", "<b>copied</b> words");
        Add("copy: text and html set");
    }

    private void Paste(ClipboardEvent e) =>
        Add($"paste: {string.Join(",", e.ClipboardData.Types)} html={e.ClipboardData.GetData("text/html")} files={string.Join(",", e.ClipboardData.Files.Select(f => f.Name))}");
}
