using OneRender.Interaction;
using OneApp.Rendering;
using OnePlatform;
using OnePlatform.Shell;

namespace OneApp;

// The window's answers to the page's form controls: a file input opens the system's file chooser.
public sealed partial class AppWindow
{
    private sealed class FormChoosers(AppWindow window) : IFormHost
    {
        public bool RequestFiles(FileChooserRequest request)
        {
            if (window.IsClosed || window._screen.Interactive is not { } page || AppShell.OnPhone)
            {
                // A phone has no desktop chooser; the page reports the request as unavailable.
                return false;
            }

            _ = ChooseFilesAsync(page, request);
            return true;
        }

        private async Task ChooseFilesAsync(InteractivePage page, FileChooserRequest request)
        {
            var input = request.Input;
            IReadOnlyList<string> paths;
            try
            {
                paths = await window._host.Shell.OpenFilesAsync(new FileDialogOptions
                {
                    Multiple = request.Multiple,
                    Filters = FiltersOf(request.Accept),
                    Parent = window,
                }).ConfigureAwait(true);
            }
            catch (Exception e) when (e is ShellUnavailableException or OperationCanceledException or PlatformException)
            {
                // No chooser on this system (a session with no portal): the page sees a cancelled chooser, not a hang.
                paths = [];
            }

            if (window.IsClosed)
            {
                return;
            }

            window._screen.Complete(page, p => paths.Count == 0 ? p.CancelFileChooser(input) : p.ChooseFiles(input, [.. paths.Select(HostFileOf)]));
        }

        private static HostFile HostFileOf(string path)
        {
            var info = new FileInfo(path);
            var exists = info.Exists;
            return new HostFile(info.Name, exists ? info.Length : 0, MediaTypes.Of(info.Name),
                exists ? new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds() : 0, path);
        }
    }

    // The accept attribute (HTML 4.10.5.1.18): extensions (".png"), media types ("image/png") and families ("image/*"), as globs the system's dialogs take.
    // A filter that hides every other file is how the portal and the Windows dialog work; "All files" stays one choice away, as in a browser.
    internal static IReadOnlyList<(string Name, IReadOnlyList<string> Globs)> FiltersOf(string accept)
    {
        var globs = new List<string>();
        var families = new List<string>();
        foreach (var token in accept.Split(','))
        {
            var t = token.Trim().ToLowerInvariant();
            if (t.Length == 0)
            {
                continue;
            }

            if (t[0] == '.' && t.Length > 1)
            {
                globs.Add("*" + t);
            }
            else if (t.Contains('/', StringComparison.Ordinal))
            {
                globs.AddRange(MediaTypes.ExtensionsOf(t).Select(e => "*" + e));
                if (t.EndsWith("/*", StringComparison.Ordinal))
                {
                    families.Add(t[..^2]);
                }
            }
        }

        if (globs.Count == 0)
        {
            return [];
        }

        var name = families.Count == 1 && accept.Split(',').Length == 1
            ? families[0] switch { "image" => "Images", "audio" => "Audio", "video" => "Video", _ => "Accepted files" }
            : "Accepted files";
        return [(name, [.. globs.Distinct()]), ("All files", ["*"])];
    }

    private void AttachForms() => _screen.FormHost = new FormChoosers(this);
}
