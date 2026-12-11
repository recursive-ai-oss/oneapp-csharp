namespace OneApp.Settings;

/// <summary>
/// Where a settings document is kept: a small named text per user. Files on a desktop or phone, the browser's local storage in a page, memory in
/// a test. A name is a plain word (letters, digits, <c>.</c>, <c>-</c>, <c>_</c>).
/// </summary>
public interface ISettingsStorage
{
    /// <summary>Reads a document.</summary>
    /// <param name="name">The document's name.</param>
    /// <returns>Its text, or null when there is none.</returns>
    /// <exception cref="ArgumentException">The name is not a plain word.</exception>
    /// <exception cref="IOException">The storage could not be read.</exception>
    string? Read(string name);

    /// <summary>Replaces a document. Either all of the new text is stored or the old document stays; a reader never sees half of one.</summary>
    /// <param name="name">The document's name.</param>
    /// <param name="text">The new text.</param>
    /// <exception cref="ArgumentException">The name is not a plain word.</exception>
    /// <exception cref="IOException">The storage could not be written (the disk is full, the folder is read-only).</exception>
    void Write(string name, string text);
}

/// <summary>Settings kept in memory only, for tests and for apps that want none on disk.</summary>
public sealed class MemorySettingsStorage : ISettingsStorage
{
    private readonly Dictionary<string, string> _items = [];

    /// <inheritdoc />
    public string? Read(string name)
    {
        FileSettingsStorage.CheckName(name);
        return _items.TryGetValue(name, out var v) ? v : null;
    }

    /// <inheritdoc />
    public void Write(string name, string text)
    {
        FileSettingsStorage.CheckName(name);
        ArgumentNullException.ThrowIfNull(text);
        _items[name] = text;
    }
}
