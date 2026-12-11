using System.Text;

namespace OneApp.Settings;

/// <summary>
/// Settings as files in one folder, one file per document. A write goes to a new file in the same folder, is flushed to the disk, and then
/// replaces the old file in one step, so a crash or a full disk leaves the old file whole. On Unix the folder and files are private to the user.
/// </summary>
public sealed class FileSettingsStorage : ISettingsStorage
{
    private const int MaxBytes = 4 * 1024 * 1024;
    private readonly string _directory;

    /// <summary>Uses a folder; it is created on the first write.</summary>
    /// <param name="directory">The folder.</param>
    /// <exception cref="ArgumentException">The path is empty.</exception>
    public FileSettingsStorage(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        _directory = directory;
    }

    /// <summary>The folder the documents are in.</summary>
    public string Directory => _directory;

    /// <inheritdoc />
    /// <exception cref="InvalidDataException">The file is larger than 4 MB, which no settings document is.</exception>
    public string? Read(string name)
    {
        CheckName(name);
        var path = PathOf(name);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MaxBytes)
            {
                throw new InvalidDataException($"The settings file '{name}' is larger than {MaxBytes} bytes.");
            }

            using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Write(string name, string text)
    {
        CheckName(name);
        ArgumentNullException.ThrowIfNull(text);
        EnsureDirectory();
        var path = PathOf(name);
        var temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.WriteThrough };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(temp, options))
            {
                var bytes = new UTF8Encoding(false).GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    internal static void CheckName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (name.Length > 64 || name[0] == '.' || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
        {
            throw new ArgumentException($"'{name}' is not a plain settings name: use up to 64 letters, digits, '.', '-' or '_', not starting with '.'.", nameof(name));
        }
    }

    private string PathOf(string name) => Path.Combine(_directory, name + ".json");

    private void EnsureDirectory()
    {
        if (System.IO.Directory.Exists(_directory))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            System.IO.Directory.CreateDirectory(_directory);
        }
        else
        {
            System.IO.Directory.CreateDirectory(_directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
