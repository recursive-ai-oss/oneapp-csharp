using OnePlatform;
using OnePlatform.Shell;

namespace OneApp;

// Android and iOS: the system file pickers and local notifications through OnePlatform's MobileShell, and the stream-based way to use a picked item.
public sealed partial class AppShell
{
    private const int MaxFolderDepth = 16;
    private const int MaxFolderFiles = 20_000;
    private const string PickedFolderName = "oneapp-picked";

    // Opened on the UI thread, once: the phone services deliver a notification tap that started the app as soon as they are open.
    private MobileShell Mobile => _mobile ??= OpenMobile();

    private MobileShell OpenMobile()
    {
        var shell = MobileShell.Open();
        shell.ActionInvoked += (id, action) => _host.Post(() => RunNotificationAction(id, action));
        return shell;
    }

    internal void OpenPhoneServices()
    {
        try
        {
            _ = Mobile;
            OpenPushIfConfigured();
        }
        catch (PlatformException e)
        {
            // An Android activity without the shell hooks: the app still runs, and the first call that needs them says what is missing.
            _host.ReportServiceFailure(e);
        }
    }

    /// <summary>
    /// Asks the user to pick one or more files, and gives them as items you read through streams. On a desktop this is <see cref="OpenFilesAsync"/> with
    /// each path wrapped; on Android and iOS it is the system picker, whose files have no path and are read in place (no copy).
    /// </summary>
    /// <param name="options">The picker's starting point, filters and <see cref="FileDialogOptions.Multiple"/>; null for any single file. On a phone, filters should be <c>*.ext</c> patterns, and only the first filter list entry set is used.</param>
    /// <param name="cancellationToken">Stops waiting. The system sheet stays until the user closes it, and its answer is dropped.</param>
    /// <returns>The picked items, or an empty list when the user cancelled. Dispose them when done.</returns>
    /// <exception cref="ShellUnavailableException">The system could not show a picker (no portal on Linux; on a phone, an activity without the shell hooks).</exception>
    /// <exception cref="ArgumentException">On a phone, a filter pattern is not <c>*.ext</c>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<IReadOnlyList<AppFile>> PickFilesAsync(FileDialogOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (OnPhone)
        {
            return await PhonePickAsync(0, options, cancellationToken).ConfigureAwait(true);
        }

        var paths = await OpenFilesAsync(options, cancellationToken).ConfigureAwait(true);
        return [.. paths.Select(p => new AppFile(p, folder: false))];
    }

    /// <summary>
    /// Asks the user to pick a folder, and gives it as an item whose <see cref="AppFile.List"/> shows what is inside and whose entries you read
    /// through streams. On a phone the user's choice grants access to the folder's content, with no path.
    /// </summary>
    /// <param name="options">The picker's starting point; null for the defaults.</param>
    /// <param name="cancellationToken">Stops waiting. The system sheet stays until the user closes it, and its answer is dropped.</param>
    /// <returns>The folder, or null when the user cancelled. Dispose it when done.</returns>
    /// <exception cref="ShellUnavailableException">The system could not show a picker.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<AppFile?> PickFolderAsync(FileDialogOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (OnPhone)
        {
            var folders = await PhonePickAsync(2, options, cancellationToken).ConfigureAwait(true);
            return folders.Count > 0 ? folders[0] : null;
        }

        return await OpenFolderAsync(options, cancellationToken).ConfigureAwait(true) is { } path ? new AppFile(path, folder: true) : null;
    }

    /// <summary>
    /// Asks the user where to save a file, and gives the target as an item you write through <see cref="AppFile.OpenWrite"/>. On a desktop the
    /// file is created when you open it for writing; on a phone the picker creates the document.
    /// </summary>
    /// <param name="options">The picker's starting point and <see cref="FileDialogOptions.SuggestedName"/>; null for the defaults.</param>
    /// <param name="cancellationToken">Stops waiting. The system sheet stays until the user closes it, and its answer is dropped.</param>
    /// <returns>The target, or null when the user cancelled. Dispose it when done.</returns>
    /// <exception cref="ShellUnavailableException">The system could not show a picker.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<AppFile?> PickSaveFileAsync(FileDialogOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (OnPhone)
        {
            var targets = await PhonePickAsync(1, options, cancellationToken).ConfigureAwait(true);
            return targets.Count > 0 ? targets[0] : null;
        }

        return await SaveFileAsync(options, cancellationToken).ConfigureAwait(true) is { } path ? new AppFile(path, folder: false) : null;
    }

    /// <summary>
    /// Gives back the access a <see cref="FileDialogOptions.Persist"/> pick kept across restarts (Android), so the system can release it. A no-op for an item
    /// with no such grant and on desktops.
    /// </summary>
    /// <param name="file">An item from a pick with <see cref="FileDialogOptions.Persist"/>.</param>
    /// <returns>A task that completes when the grant is released.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> is null.</exception>
    public Task ForgetAsync(AppFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.Picked is { } picked && OnPhone && !IsSimulated ? OnUi<bool>(async _ =>
        {
            await Mobile.ForgetAsync(picked).ConfigureAwait(false);
            return true;
        }, CancellationToken.None, needsUi: true, caller: null) : Task.CompletedTask;
    }

    /// <summary>Gives back the lasting access behind an address saved from <see cref="AppFile.PersistentAddress"/>, as <see cref="ForgetAsync(AppFile)"/> does for an item. A no-op for an unknown or already released address, and on desktops.</summary>
    /// <param name="address">A <see cref="AppFile.PersistentAddress"/>.</param>
    /// <returns>A task that completes when the grant is released.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is null.</exception>
    public Task ForgetAsync(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return OnPhone && !IsSimulated ? OnUi<bool>(async _ =>
        {
            await Mobile.ForgetAsync(address).ConfigureAwait(false);
            return true;
        }, CancellationToken.None, needsUi: true, caller: null) : Task.CompletedTask;
    }

    /// <summary>
    /// Opens an item again from an address saved with <see cref="AppFile.PersistentAddress"/> (a pick made with <see cref="FileDialogOptions.Persist"/>), in this run or after
    /// the app restarted. The item reads and writes as when it was picked. Dispose it when done; the lasting access stays until <see cref="ForgetAsync(string)"/>.
    /// </summary>
    /// <param name="address">A <see cref="AppFile.PersistentAddress"/>.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The item with its current name, size and type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is null.</exception>
    /// <exception cref="PersistedAccessException">The access was given back or taken away (<see cref="PersistedAccessProblem.Revoked"/>), the item is gone (<see cref="PersistedAccessProblem.NotFound"/>), or the address is not this platform's (<see cref="PersistedAccessProblem.Invalid"/>). Ask the user to pick the item again.</exception>
    /// <exception cref="ShellUnavailableException">Not on a phone: a desktop path needs no lasting access, so keep the path (<see cref="AppFile.Path"/>).</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<AppFile> ReopenAsync(string address, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!OnPhone || IsSimulated)
        {
            return Task.FromException<AppFile>(new ShellUnavailableException(nameof(ReopenAsync), "a phone or tablet; a desktop path needs no lasting access, so keep the path"));
        }

        return OnUi<AppFile>(async _ => new AppFile(await Mobile.ReopenAsync(address).ConfigureAwait(false)), cancellationToken,
            discard: f => f.Dispose(), needsUi: true, caller: null);
    }

    /// <summary>
    /// The items the system holds lasting access to for this app (Android lists every one, to find forgotten grants or stay under the system's cap); iOS keeps no such list, so
    /// it is empty there, and on desktops.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Items whose <see cref="AppFile.PersistentAddress"/> is set. Dispose them when done.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public Task<IReadOnlyList<AppFile>> ListPersistedAsync(CancellationToken cancellationToken = default)
    {
        if (!OnPhone || IsSimulated)
        {
            return Task.FromResult<IReadOnlyList<AppFile>>([]);
        }

        return OnUi<IReadOnlyList<AppFile>>(async _ => [.. (await Mobile.ListPersistedAsync().ConfigureAwait(false)).Select(f => new AppFile(f))], cancellationToken,
            discard: files =>
            {
                foreach (var f in files)
                {
                    f.Dispose();
                }
            }, needsUi: true, caller: null);
    }

    private Task<IReadOnlyList<AppFile>> PhonePickAsync(int mode, FileDialogOptions? options, CancellationToken cancellationToken)
    {
        if (IsSimulated)
        {
            return Task.FromException<IReadOnlyList<AppFile>>(new ShellUnavailableException("File pickers", "a phone or tablet; this app runs on stand-ins"));
        }

        return OnUi<IReadOnlyList<AppFile>>(async ct =>
        {
            var chooser = Chooser(options);
            var result = mode switch
            {
                0 => await Mobile.OpenFileAsync(chooser, options?.Persist ?? false, ct).ConfigureAwait(false),
                1 => await Mobile.SaveFileAsync(chooser, options?.Persist ?? false, ct).ConfigureAwait(false),
                _ => await Mobile.OpenFolderAsync(chooser, options?.Persist ?? false, ct).ConfigureAwait(false),
            };
            return result.Cancelled ? [] : [.. result.Files.Select(f => new AppFile(f))];
        }, cancellationToken, discard: files =>
        {
            foreach (var f in files)
            {
                f.Dispose();
            }
        }, needsUi: true, caller: null);
    }

    private static Task<T> PhoneNoPath<T>(string method, string instead) =>
        Task.FromException<T>(new ShellUnavailableException(method, "a desktop; a phone's picker gives a document with no path, so use " + instead + ", which you read and write through streams"));

    // The path-based open on a phone: the picked files are copied into the app's cache folder and the copies' paths returned, so code written for
    // paths (and a page's file input) keeps working. PickFilesAsync reads in place instead.
    private async Task<IReadOnlyList<string>> PhoneOpenPathsAsync(FileDialogOptions? options, CancellationToken cancellationToken)
    {
        var picked = await PhonePickAsync(0, options, cancellationToken).ConfigureAwait(true);
        try
        {
            var root = NewPickedFolder();
            return await Task.Run(() => CopyToCache(picked, root, cancellationToken), CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            foreach (var f in picked)
            {
                f.Dispose();
            }
        }
    }

    /// <summary>The files inside a folder the user picked on a phone, each copied into the cache with the folder's layout kept, as a file input with <c>webkitdirectory</c> reports them. The root is the folder the copies sit in (the picked folder's parent); no paths when the user cancelled.</summary>
    internal async Task<(string Root, IReadOnlyList<string> Paths)> PhonePickFolderFilesAsync(CancellationToken cancellationToken)
    {
        var folders = await PhonePickAsync(2, null, cancellationToken).ConfigureAwait(true);
        try
        {
            var root = NewPickedFolder();
            if (folders.Count == 0)
            {
                return (root, []);
            }

            return await Task.Run(() =>
            {
                var paths = new List<string>();
                CopyFolder(folders[0], Path.Combine(root, SafeName(folders[0].Name)), 0, paths, cancellationToken);
                return (root, (IReadOnlyList<string>)paths);
            }, CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            foreach (var f in folders)
            {
                f.Dispose();
            }
        }
    }

    /// <summary>
    /// What a file input with <c>capture</c> gets on a phone (HTML Media Capture): the camera screen, a video one when <c>accept</c> names only video types,
    /// the front camera for <c>capture="user"</c>. The capture is copied into the cache and the copy's path returned, as for a picked file; empty when the
    /// user backed out. A device with no camera (a simulator) falls back to the picker, as a browser does.
    /// </summary>
    internal async Task<IReadOnlyList<string>> CaptureForInputAsync(string accept, string capture)
    {
        var video = accept.Contains("video/", StringComparison.OrdinalIgnoreCase) && !accept.Contains("image/", StringComparison.OrdinalIgnoreCase);
        AppFile? taken;
        try
        {
            taken = await CaptureAsync(new OneApp.Device.CaptureOptions
            {
                Kind = video ? OneApp.Device.CaptureKind.Video : OneApp.Device.CaptureKind.Photo,
                FrontCamera = string.Equals(capture, "user", StringComparison.OrdinalIgnoreCase),
            }).ConfigureAwait(true);
        }
        catch (OneApp.Device.DeviceUnavailableException e) when (e is not OneApp.Device.DevicePermissionDeniedException)
        {
            // No camera on this device: the chooser a plain file input opens.
            _host.ReportServiceFailure(e);
            return await PhoneOpenPathsAsync(new FileDialogOptions { Multiple = false, Filters = AppWindow.FiltersOf(accept) }, CancellationToken.None).ConfigureAwait(true);
        }

        if (taken is null)
        {
            return [];
        }

        using (taken)
        {
            var root = NewPickedFolder();
            return await Task.Run(() => (IReadOnlyList<string>)[CopyOne(taken, Path.Combine(root, "0"))], CancellationToken.None).ConfigureAwait(true);
        }
    }

    private static string NewPickedFolder()
    {
        var parent = Path.Combine(Path.GetTempPath(), PickedFolderName);
        try
        {
            // Copies from earlier days: the cache is the app's, and a picked file is only needed while the app uses it.
            foreach (var old in Directory.EnumerateDirectories(parent))
            {
                if (DateTime.UtcNow - Directory.GetCreationTimeUtc(old) > TimeSpan.FromDays(1))
                {
                    Directory.Delete(old, recursive: true);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }

        return Path.Combine(parent, Guid.NewGuid().ToString("N"));
    }

    private static string SafeName(string name)
    {
        var leaf = Path.GetFileName(name);
        return leaf.Length == 0 || leaf is "." or ".." ? "file" : leaf;
    }

    private static List<string> CopyToCache(IReadOnlyList<AppFile> files, string root, CancellationToken cancellationToken)
    {
        var paths = new List<string>(files.Count);
        for (var i = 0; i < files.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dir = Path.Combine(root, i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            paths.Add(CopyOne(files[i], dir));
        }

        return paths;
    }

    private static string CopyOne(AppFile file, string dir)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, SafeName(file.Name));
        using var from = file.OpenRead();
        using var to = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        from.CopyTo(to);
        return path;
    }

    private static void CopyFolder(AppFile folder, string dir, int depth, List<string> paths, CancellationToken cancellationToken)
    {
        if (depth > MaxFolderDepth)
        {
            return;
        }

        foreach (var entry in folder.List())
        {
            using (entry)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.IsFolder)
                {
                    CopyFolder(entry, Path.Combine(dir, SafeName(entry.Name)), depth + 1, paths, cancellationToken);
                }
                else if (paths.Count < MaxFolderFiles)
                {
                    paths.Add(CopyOne(entry, dir));
                }
            }
        }
    }
}
