using System.Text;
using OneApp;
using OneUI.Components;

namespace PickersSample;

/// <summary>Buttons for each picker and file input, and a log of what each one gave: names, sizes, types and the first bytes read back.</summary>
public partial class PickersPage
{
    private AppHost? _host;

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

    private void Changed(string id)
    {
        var files = _host!.MainWindow.GetInputFiles(id);
        Say($"input {id} files={files.Count}");
        foreach (var f in files)
        {
            Say($"  {f.Name} length={f.Length} type={f.MimeType}");
        }
    }
}
