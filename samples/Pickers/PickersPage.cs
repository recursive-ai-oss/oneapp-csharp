using System.Text;
using OneApp;
using OneApp.Device;
using PersistedAccessException = OnePlatform.Shell.PersistedAccessException;
using OneUI.Components;

namespace PickersSample;

/// <summary>Buttons for each picker and file input, and a log of what each one gave: names, sizes, types and the first bytes read back.</summary>
public partial class PickersPage
{
    private AppHost? _host;
    private AppFile? _kept;
    private string? _address;
    private IDisposable? _watch;

    [State]
    public partial string Log { get; set; }

    /// <summary>Starts with an empty log.</summary>
    public PickersPage() => Log = "ready";

    /// <summary>Gives the page the host whose shell it asks.</summary>
    public void Attach(AppHost host)
    {
        _host = host;
        host.Shell.NotificationActivated += (id, action) => Say($"action {id} {action}");
    }

    // The log is on the page, and on the process's output (logcat on Android) so a run can be checked without a screen.
    private void Say(string line)
    {
        Log = line + "\n" + Log;
        Console.WriteLine("pickers: " + line);
    }

    private void OpenOne() => _ = OpenAsync(multiple: false);

    private void OpenMany() => _ = OpenAsync(multiple: true);

    private async Task OpenAsync(bool multiple)
    {
        try
        {
            var files = await _host!.Shell.PickFilesAsync(new FileDialogOptions { Multiple = multiple });
            Say($"picked {files.Count}");
            foreach (var f in files)
            {
                Say(await Describe(f));
            }
        }
        catch (Exception e)
        {
            Say("open failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static async Task<string> Describe(AppFile f)
    {
        await using var s = f.OpenRead();
        var buffer = new byte[16];
        var n = await s.ReadAsync(buffer);
        return $"file {f.Name} length={f.Length} type={f.MimeType} head={Encoding.UTF8.GetString(buffer, 0, n).Replace("\n", " ")}";
    }

    private void OpenPaths() => _ = PathsAsync();

    private async Task PathsAsync()
    {
        try
        {
            var paths = await _host!.Shell.OpenFilesAsync(new FileDialogOptions { Multiple = true });
            Say($"paths {paths.Count}");
            foreach (var p in paths)
            {
                Say($"path {Path.GetFileName(p)} bytes={new FileInfo(p).Length}");
            }
        }
        catch (Exception e)
        {
            Say("paths failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void Save() => _ = SaveAsync();

    private async Task SaveAsync()
    {
        try
        {
            using var target = await _host!.Shell.PickSaveFileAsync(new FileDialogOptions { SuggestedName = "pickers-saved.txt" });
            if (target is null)
            {
                Say("save cancelled");
                return;
            }

            await using (var w = target.OpenWrite())
            {
                await w.WriteAsync("saved by pickers"u8.ToArray());
            }

            await using var r = target.OpenRead();
            using var reader = new StreamReader(r);
            Say($"saved {target.Name} readback={await reader.ReadToEndAsync()}");
        }
        catch (Exception e)
        {
            Say("save failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void Folder() => _ = FolderAsync();

    private async Task FolderAsync()
    {
        try
        {
            using var folder = await _host!.Shell.PickFolderAsync();
            if (folder is null)
            {
                Say("folder cancelled");
                return;
            }

            Say($"folder {folder.Name} folder={folder.IsFolder}");
            foreach (var entry in folder.List())
            {
                using (entry)
                {
                    Say($"entry {entry.Name} length={entry.Length}");
                }
            }
        }
        catch (Exception e)
        {
            Say("folder failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void Notify() => _ = NotifyAsync();

    private async Task NotifyAsync()
    {
        try
        {
            await _host!.Shell.NotifyAsync(new AppNotification("Pickers")
            {
                Id = "pickers-1",
                Body = "Tap me or a button",
                Clicked = () => Say("clicked pickers-1"),
                Buttons = [("Reply", () => Say("button reply"))],
            });
            Say("notification shown");
        }
        catch (Exception e)
        {
            Say("notify failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void ChangedOne() => Changed("in-one");

    private void ChangedMany() => Changed("in-many");

    private void ChangedImage() => Changed("in-img");

    private void ChangedFolder() => Changed("in-dir");

    private void Changed(string id)
    {
        var files = _host!.MainWindow.GetInputFiles(id);
        Say($"input {id} files={files.Count}");
        foreach (var f in files)
        {
            Say($"  {f.Name} length={f.Length} type={f.MimeType}" + (f.RelativePath.Length > 0 ? $" relative={f.RelativePath}" : ""));
        }
    }

    private void OpenPersisted() => _ = OpenPersistedAsync();

    private async Task OpenPersistedAsync()
    {
        try
        {
            var files = await _host!.Shell.PickFilesAsync(new FileDialogOptions { Persist = true });
            if (files.Count == 0)
            {
                Say("keep cancelled");
                return;
            }

            _kept = files[0];
            Say($"kept {_kept.Name} uri={_kept.Uri} address={(_kept.PersistentAddress is null ? "none (" + _kept.PersistProblem + ")" : "saved")}");
            _address = _kept.PersistentAddress;
        }
        catch (Exception e)
        {
            Say("keep failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void Reopen() => _ = ReopenAsync();

    // What an app does after a restart with an address it saved: open the item again, and hear which way it failed when it cannot.
    private async Task ReopenAsync()
    {
        if (_address is null)
        {
            Say("no address saved");
            return;
        }

        try
        {
            using var file = await _host!.Shell.ReopenAsync(_address);
            await using var s = file.OpenRead();
            var buffer = new byte[16];
            var n = await s.ReadAsync(buffer);
            Say($"reopened {file.Name} length={file.Length} head={Encoding.UTF8.GetString(buffer, 0, n)}");
        }
        catch (PersistedAccessException e)
        {
            Say("reopen failed " + e.Problem);
        }
        catch (Exception e)
        {
            Say("reopen failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void ListKept() => _ = ListKeptAsync();

    private async Task ListKeptAsync()
    {
        var items = await _host!.Shell.ListPersistedAsync();
        Say($"persisted {items.Count}");
        foreach (var f in items)
        {
            f.Dispose();
        }
    }

    private void Forget() => _ = ForgetAsync();

    private async Task ForgetAsync()
    {
        if (_kept is null)
        {
            Say("nothing kept");
            return;
        }

        await _host!.Shell.ForgetAsync(_kept);
        Say($"forgot {_kept.Name}");
        _kept = null;
    }

    private void Photo() => _ = CaptureAsync(CaptureKind.Photo);

    private void Video() => _ = CaptureAsync(CaptureKind.Video);

    private async Task CaptureAsync(CaptureKind kind)
    {
        try
        {
            using var file = await _host!.Shell.CaptureAsync(new CaptureOptions { Kind = kind, MaxDuration = TimeSpan.FromSeconds(5) });
            if (file is null)
            {
                Say("capture cancelled");
                return;
            }

            await using var s = file.OpenRead();
            var buffer = new byte[4];
            var n = await s.ReadAsync(buffer);
            Say($"capture {file.Name} length={file.Length} type={file.MimeType} head={Convert.ToHexString(buffer, 0, n)}");
        }
        catch (DevicePermissionDeniedException e)
        {
            Say("capture denied " + e.Service);
        }
        catch (Exception e)
        {
            Say("capture failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void Position() => _ = PositionAsync();

    private async Task PositionAsync()
    {
        try
        {
            var p = await _host!.Shell.GetPositionAsync(new GeolocationOptions { Timeout = TimeSpan.FromSeconds(20) });
            Say(Describe(p));
        }
        catch (GeolocationException e)
        {
            Say($"position error {e.Code}");
        }
        catch (Exception e)
        {
            Say("position failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static string Describe(GeoPosition p) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"position lat={p.Latitude:0.####} lon={p.Longitude:0.####} acc={p.Accuracy:0.#}");

    private void ToggleWatch()
    {
        if (_watch is not null)
        {
            _watch.Dispose();
            _watch = null;
            Say("watch stopped");
            return;
        }

        _watch = _host!.Shell.WatchPosition(p => Say("watch " + Describe(p)), e => Say("watch error " + e.GetType().Name));
        Say("watch started");
    }

    private void Confirm() => _ = ConfirmAsync();

    private async Task ConfirmAsync()
    {
        try
        {
            var can = await _host!.Shell.CanConfirmPresenceAsync();
            Say("can " + can);
            var result = await _host.Shell.ConfirmPresenceAsync("Confirm it is you", new UserPresenceOptions { Title = "Pickers" });
            Say("confirm " + result);
        }
        catch (Exception e)
        {
            Say("confirm failed " + e.GetType().Name + ": " + e.Message);
        }
    }

    private void ChangedCamera() => Changed("in-cam");
}
