using OneRender.Interaction;
using OneApp.Rendering;
using OnePlatform;
using OnePlatform.Shell;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp;

// The window's answers to the page's form controls: a file input opens the system's file chooser.
public sealed partial class AppWindow
{
    private sealed class FormChoosers(AppWindow window) : IFormHost
    {
        // The calendar popup's Today button: the system clock in the system's time zone.
        public DateTimeOffset? Now => DateTimeOffset.Now;

        public bool RequestFiles(FileChooserRequest request)
        {
            if (window.IsClosed || window._screen.Interactive is not { } page)
            {
                return false;
            }

            _ = ChooseFilesAsync(page, page.MutableNodeOf(request.Input), request);
            return true;
        }

        public bool RequestColor(ColorPickerRequest request)
        {
            if (window.IsClosed || window._screen.Interactive is not { } page || !ColorChooser.IsAvailable || window._host.Shell.IsSimulated
                || !TryParseHex(request.Value, out var initial))
            {
                // Linux and Android have no system colour dialog: the engine's own popup opens.
                return false;
            }

            _ = ChooseColorAsync(page, page.MutableNodeOf(request.Input), initial);
            return true;
        }

        // The control as the page's current snapshot has it, or none when it left the document while a chooser was open. A chooser answers long after the
        // request was made, and every edit in between can replace the snapshot the request's node belongs to, so the answer finds the control again.
        private static Node Resolve(InteractivePage page, MutableNode handle) => handle.IsNull || !handle.IsConnected ? default : page.NodeOf(handle);

        private async Task ChooseColorAsync(InteractivePage page, MutableNode handle, ColorRgba initial)
        {
            ColorChooserResult result;
            var live = new LiveSteps();
            try
            {
                result = await ColorChooser.PickAsync(new ColorChooserOptions
                {
                    Initial = initial,
                    ParentWindow = window.Window.GetPortalParent(),
                    // Where the system reports each step of a drag (the macOS colour panel), the page's input event fires as it happens, as it does for a
                    // browser's picker (HTML 4.10.5.1.8); change waits for the panel to close.
                    Changed = c => LiveColor(page, handle, c, live),
                }).ConfigureAwait(true);
            }
            catch (Exception e) when (e is ShellUnavailableException or PlatformException or OperationCanceledException)
            {
                // The page cannot take an exception: it sees the dialog closed with no choice, and the app hears why.
                window._host.ReportServiceFailure(e);
                return;
            }

            if (window.IsClosed || result.Cancelled)
            {
                return;
            }

            var c = result.Color;
            if (live.Steps > 0)
            {
                // Each step already fired input and set the value: closing the panel is the commit, which is the change event alone.
                window._screen.Complete(page, p =>
                {
                    if (Resolve(p, handle) is { IsNull: false } input)
                    {
                        p.Events.Dispatch(new DomEvent("change", true, false), EventTarget.Of(input));
                    }

                    return InputOutcome.None;
                });
                return;
            }

            window._screen.Complete(page, p => Resolve(p, handle) is { IsNull: false } input ? p.ChooseColor(input, HexOf(c)) : InputOutcome.None);
        }

        private sealed class LiveSteps
        {
            public int Steps;
        }

        private void LiveColor(InteractivePage page, MutableNode handle, ColorRgba c, LiveSteps live)
        {
            if (!window.IsClosed)
            {
                live.Steps++;
                window._screen.Complete(page, p => Resolve(p, handle) is { IsNull: false } input ? p.InputColor(input, HexOf(c)) : InputOutcome.None);
                window.DrawPending = true;
            }
        }

        private static string HexOf(ColorRgba c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

        private static bool TryParseHex(string value, out ColorRgba color)
        {
            color = default;
            if (value.Length != 7 || value[0] != '#' || !int.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var rgb))
            {
                return false;
            }

            color = new ColorRgba((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }

        private async Task ChooseFilesAsync(InteractivePage page, MutableNode handle, FileChooserRequest request)
        {
            IReadOnlyList<HostFile> files;
            try
            {
                // webkitdirectory asks for a folder, whose files all fill the input, each with its path below the folder's parent (File.webkitRelativePath).
                // A phone's picker shows photos and documents. An input with capture (HTML Media Capture) opens the camera instead on a phone, where
                // there is one to open.
                if (request.Directory)
                {
                    files = await PickFolderFilesAsync().ConfigureAwait(true);
                }
                else
                {
                    var paths = AppShell.OnPhone && page.GetAttribute(request.Input, "capture") is { } capture
                        ? await window._host.Shell.CaptureForInputAsync(request.Accept, capture).ConfigureAwait(true)
                        : await window._host.Shell.OpenFilesAsync(new FileDialogOptions
                        {
                            Multiple = request.Multiple,
                            Filters = FiltersOf(request.Accept),
                            Parent = window,
                        }).ConfigureAwait(true);
                    files = [.. paths.Select(p => HostFileOf(p))];
                }
            }
            catch (Exception e) when (e is ShellUnavailableException or OperationCanceledException or PlatformException or OneApp.Device.DeviceUnavailableException)
            {
                // No chooser on this system (a session with no portal): the page sees a cancelled chooser, not a hang, and the app hears why.
                window._host.ReportServiceFailure(e);
                files = [];
            }

            if (window.IsClosed)
            {
                return;
            }

            window._screen.Complete(page, p => Resolve(p, handle) is not { IsNull: false } input ? InputOutcome.None
                : files.Count == 0 ? p.CancelFileChooser(input) : p.ChooseFiles(input, files));
        }

        // The folder's files with their paths below the folder's parent, starting with the folder's own name. On a phone the folder's content is copied
        // into the cache first, with its layout kept, since a document has no path.
        private async Task<IReadOnlyList<HostFile>> PickFolderFilesAsync()
        {
            string root;
            IReadOnlyList<string> paths;
            if (AppShell.OnPhone)
            {
                (root, paths) = await window._host.Shell.PhonePickFolderFilesAsync(CancellationToken.None).ConfigureAwait(true);
                if (paths.Count == 0)
                {
                    return [];
                }
            }
            else
            {
                var folder = await window._host.Shell.OpenFolderAsync(new FileDialogOptions { Parent = window }).ConfigureAwait(true);
                if (folder is null)
                {
                    return [];
                }

                var full = Path.GetFullPath(folder);
                root = Path.GetDirectoryName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? full;
                paths = await Task.Run(() => FilesBelow(full)).ConfigureAwait(true);
            }

            var list = new List<HostFile>(paths.Count);
            foreach (var path in paths)
            {
                var relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                try
                {
                    list.Add(HostFileOf(path, relative));
                }
                catch (ArgumentException)
                {
                    // A name the page's File API cannot carry (a backslash in a Linux file name): left out rather than failing the pick.
                }
            }

            return list;
        }

        private const int MaxFolderDepth = 32;
        private const int MaxFolderFiles = 20_000;

        // Every file below a folder, in a stable order. Symbolic links are not followed: a link could lead out of the folder the user chose or loop.
        private static List<string> FilesBelow(string folder)
        {
            var found = new List<string>();
            Walk(folder, 0, found);
            return found;

            static void Walk(string dir, int depth, List<string> found)
            {
                if (depth > MaxFolderDepth)
                {
                    return;
                }

                IEnumerable<FileSystemInfo> entries;
                try
                {
                    entries = new DirectoryInfo(dir).EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return;
                }

                foreach (var entry in entries)
                {
                    if (found.Count >= MaxFolderFiles)
                    {
                        return;
                    }

                    if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
                    {
                        continue;
                    }

                    if (entry is DirectoryInfo)
                    {
                        Walk(entry.FullName, depth + 1, found);
                    }
                    else
                    {
                        found.Add(entry.FullName);
                    }
                }
            }
        }

        private static HostFile HostFileOf(string path, string relativePath = "")
        {
            var info = new FileInfo(path);
            var exists = info.Exists;
            return new HostFile(info.Name, exists ? info.Length : 0, MediaTypes.Of(info.Name),
                exists ? new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds() : 0, path, relativePath);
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
