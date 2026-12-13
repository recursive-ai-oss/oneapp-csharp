using System.Collections.ObjectModel;
using OneApp;
using OnePlatform.Shell;
using OneUI.Components;

namespace NotesApp;

/// <summary>One note the app was asked to open: its file's name and what it holds.</summary>
public sealed record OpenedNote(int Key, string Name, string Text);

/// <summary>A page that shows each document the system opened with the app.</summary>
public partial class NotesPage
{
    private int _next;

    [State]
    public partial string Hint { get; set; }

    /// <summary>The notes opened so far, newest last.</summary>
    public ObservableCollection<OpenedNote> Opened { get; } = [];

    public NotesPage() => Hint = "Open a .note file with this app.";

    /// <summary>Follows the host: every document the system hands over becomes a note on the page.</summary>
    public void Attach(AppHost host) => host.DocumentOpened += document => Show(host, document);

    private void Show(AppHost host, OpenedDocument document)
    {
        using (document)
        {
            string text;
            try
            {
                // A note is small; the read is capped so a huge file cannot fill the page.
                using var reader = new StreamReader(document.OpenRead());
                var buffer = new char[4096];
                text = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
            }
            catch (IOException ex)
            {
                text = "(could not be read: " + ex.Message + ")";
            }

            Opened.Add(new OpenedNote(_next++, document.Name, text));
            Hint = Opened.Count + (Opened.Count == 1 ? " note opened." : " notes opened.");
            if (document.Path is { } path)
            {
                host.AddRecentDocument(path, document.MimeType);
            }

            Log("document " + document.Name + " " + text.Trim());
        }
    }

    // One line per event in the file the ONEAPP_SAMPLE_LOG variable names, so a script can see what the app saw.
    private static void Log(string line)
    {
        // Phones have no environment to set, so the app's own output file (a script reads it) gets the line too.
        Console.WriteLine("notes: " + line);
        if (Environment.GetEnvironmentVariable("ONEAPP_SAMPLE_LOG") is { Length: > 0 } path)
        {
            File.AppendAllText(path, Environment.ProcessId + " " + line + "\n");
        }
    }
}
