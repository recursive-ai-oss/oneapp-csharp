using OneApp;
using OnePlatform.Shell;

namespace NotesApp;

/// <summary>
/// Opens .note files the system hands to the app: from Open with, a double click, a share, or a second launch with a file.
/// <code>
///   Notes file.note            open the window with a note
///   Notes --register           register the .note type for this program (a program run in place) and exit
///   Notes --unregister         take that back
/// </code>
/// </summary>
public static class Program
{
    private static readonly DocumentType Note = new() { Extension = ".note", MimeType = "application/x-oneapp-note", Description = "OneApp note", DefinesMimeType = true };

    /// <summary>The entry point; on Android the activity calls it on the app's own thread.</summary>
    public static int Main(string[] args)
    {
        var page = new NotesPage();
        var options = new AppOptions(page)
        {
            Title = "Notes",
            AppId = "dev.oneapp.notes",
            Width = 480,
            Height = 360,
            SingleInstance = !OnePlatform.RunningOn.Phone,
            DocumentTypes = [Note],
            OpenDocuments = true,
        };

        using var host = AppHost.CreateOrActivate(options, args);
        if (host is null)
        {
            return 0;
        }

        if (args.Contains("--register"))
        {
            host.RegisterDocumentTypes();
            return 0;
        }

        if (args.Contains("--unregister"))
        {
            host.UnregisterDocumentTypes();
            return 0;
        }

        page.Attach(host);
        host.Run();
        return 0;
    }
}
