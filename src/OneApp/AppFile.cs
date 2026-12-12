using OnePlatform.Shell;

namespace OneApp;

/// <summary>
/// A file or folder the user picked, read and written through streams. Desktops hand out paths; Android's and iOS's pickers hand out documents
/// that have none (a <c>content://</c> item, a security-scoped URL), so code that must run on a phone reads through this type instead of
/// <see cref="System.IO.File"/>. It works the same on every platform.
/// </summary>
/// <remarks>
/// On a phone, the picker's access to the item lasts until <see cref="Dispose"/> (or the end of the process). Dispose the items you are done with.
/// Call members on any thread; the streams are the caller's to dispose.
/// </remarks>
public sealed class AppFile : OneApp.Device.DeviceFile
{
    private readonly PickedFile? _picked;
    private readonly string? _path;
    private readonly bool _folder;

    internal AppFile(PickedFile picked) => _picked = picked;

    internal AppFile(string path, bool folder, string relativePath = "")
    {
        _path = path;
        _folder = folder;
        RelativePath = relativePath;
    }

    /// <summary>
    /// For a file a page's <c>&lt;input type=file webkitdirectory&gt;</c> took from a folder, its path below the picked folder's parent, starting with the folder's own name and
    /// separated by <c>/</c> (<c>photos/2024/a.jpg</c>): what <c>File.webkitRelativePath</c> reports. Empty for every other item.
    /// </summary>
    public string RelativePath { get; } = "";

    /// <summary>The display name without a directory.</summary>
    public override string Name => _picked is { } p ? p.Name : System.IO.Path.GetFileName(_path!.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));

    /// <summary>The size in bytes, or null when the system does not say (or for a folder).</summary>
    public override long? Length => _picked is { } p ? p.Length : !_folder && System.IO.File.Exists(_path) ? new System.IO.FileInfo(_path).Length : null;

    /// <summary>The media type the system reports, or the one the file's extension implies; null when unknown.</summary>
    public override string? MimeType => _picked is { } p ? p.MimeType : _folder ? null : OneApp.Rendering.MediaTypes.Of(Name) is { Length: > 0 } t ? t : null;

    /// <summary>True for a folder: <see cref="List"/> gives its entries.</summary>
    public bool IsFolder => _picked?.IsFolder ?? _folder;

    /// <summary>The document's address: <c>content://</c> on Android, a <c>file://</c> address on iOS and desktops. Use it to name the item (a saved list of recent files), not to open it.</summary>
    public string Uri => _picked is { } p ? p.Uri : new Uri(System.IO.Path.GetFullPath(_path!)).AbsoluteUri;

    /// <summary>
    /// The address to save so <see cref="AppShell.ReopenAsync"/> can open this item after a restart, or null: the pick did not ask for lasting access
    /// (<see cref="FileDialogOptions.Persist"/>), could not keep it (<see cref="PersistProblem"/> says why), or this is a desktop path, which needs none. Opaque and safe to store.
    /// </summary>
    public string? PersistentAddress => _picked?.PersistentAddress;

    /// <summary>Why lasting access that was asked for could not be kept (<see cref="PersistedAccessProblem.LimitReached"/> or <see cref="PersistedAccessProblem.NotSupported"/>), else null. The item stays readable until the app ends.</summary>
    public PersistedAccessProblem? PersistProblem => _picked?.PersistProblem;

    internal PickedFile? Picked => _picked;

    /// <summary>The file-system path when there is one (always on a desktop; on iOS for items in the app's reach), else null. Do not rely on it on a phone.</summary>
    public string? Path => _picked is { } p ? p.Path : _path;

    /// <summary>Opens the file for reading. The stream is seekable where the file is.</summary>
    /// <returns>A stream the caller disposes.</returns>
    /// <exception cref="InvalidOperationException">This is a folder.</exception>
    /// <exception cref="IOException">The file cannot be opened.</exception>
    /// <exception cref="ObjectDisposedException">The item was disposed (phones).</exception>
    public override Stream OpenRead() => _picked is { } p ? p.OpenRead() : IsFolder ? throw new InvalidOperationException("A folder has no content to read.") : new FileStream(_path!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>Opens the file for writing: a save target the user chose, or a file the picker granted write access to. A save target that does not exist yet is created.</summary>
    /// <param name="truncate">True (default) replaces the content; false keeps it and positions at the start.</param>
    /// <returns>A stream the caller disposes.</returns>
    /// <exception cref="InvalidOperationException">This is a folder.</exception>
    /// <exception cref="IOException">The file cannot be opened for writing.</exception>
    /// <exception cref="ObjectDisposedException">The item was disposed (phones).</exception>
    public Stream OpenWrite(bool truncate = true) => _picked is { } p ? p.OpenWrite(truncate) : IsFolder ? throw new InvalidOperationException("A folder has no content to write.")
        : new FileStream(_path!, truncate ? FileMode.Create : FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read | FileShare.Delete);

    /// <summary>The entries directly inside a folder (files and sub-folders). Dispose the ones you do not keep.</summary>
    /// <returns>The entries, in the system's order.</returns>
    /// <exception cref="InvalidOperationException">This is not a folder.</exception>
    /// <exception cref="IOException">The folder cannot be read.</exception>
    public IReadOnlyList<AppFile> List()
    {
        if (_picked is { } p)
        {
            return [.. p.List().Select(e => new AppFile(e))];
        }

        if (!_folder)
        {
            throw new InvalidOperationException("Only a folder has entries.");
        }

        var entries = new List<AppFile>();
        foreach (var e in new System.IO.DirectoryInfo(_path!).EnumerateFileSystemInfos())
        {
            entries.Add(new AppFile(e.FullName, e is System.IO.DirectoryInfo));
        }

        return entries;
    }

    /// <summary>Ends the picker's access to the item (phones). A no-op for a desktop path.</summary>
    /// <inheritdoc/>
    public override void Dispose()
    {
        _picked?.Dispose();
        base.Dispose();
    }
}
