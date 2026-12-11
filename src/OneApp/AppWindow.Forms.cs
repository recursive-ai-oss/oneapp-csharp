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
            IReadOnlyList<string> paths;
            try
            {
                // A phone's picker shows photos and documents; webkitdirectory asks for a folder, whose files all fill the input.
                // An input with capture (HTML Media Capture) opens the camera instead on a phone, where there is one to open.
                paths = AppShell.OnPhone && page.GetAttribute(request.Input, "webkitdirectory") is not null
                    ? await window._host.Shell.PhonePickFolderFilesAsync(CancellationToken.None).ConfigureAwait(true)
                    : AppShell.OnPhone && page.GetAttribute(request.Input, "capture") is { } capture
                    ? await window._host.Shell.CaptureForInputAsync(request.Accept, capture).ConfigureAwait(true)
                    : await window._host.Shell.OpenFilesAsync(new FileDialogOptions
                    {
                        Multiple = request.Multiple,
                        Filters = FiltersOf(request.Accept),
                        Parent = window,
                    }).ConfigureAwait(true);
            }
            catch (Exception e) when (e is ShellUnavailableException or OperationCanceledException or PlatformException or OneApp.Device.DeviceUnavailableException)
            {
                // No chooser on this system (a session with no portal): the page sees a cancelled chooser, not a hang, and the app hears why.
                window._host.ReportServiceFailure(e);
                paths = [];
            }

            if (window.IsClosed)
            {
                return;
            }

            window._screen.Complete(page, p => Resolve(p, handle) is not { IsNull: false } input ? InputOutcome.None
                : paths.Count == 0 ? p.CancelFileChooser(input) : p.ChooseFiles(input, [.. paths.Select(HostFileOf)]));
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
