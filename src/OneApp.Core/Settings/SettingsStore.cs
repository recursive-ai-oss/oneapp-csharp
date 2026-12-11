using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace OneApp.Settings;

/// <summary>
/// An app's settings as one typed value, kept per user. <see cref="Value"/> is a snapshot to read from anywhere; <see cref="Update"/> makes the
/// next snapshot, stores it safely and raises <see cref="Changed"/>, which a component subscribes to and copies into its state so the page
/// follows. Serialisation uses a <see cref="JsonTypeInfo{T}"/> from the app's own <c>JsonSerializerContext</c>, so nothing is found by reflection.
/// </summary>
/// <typeparam name="T">
/// The settings type: a class (a record works well, with <c>with</c> expressions in <see cref="Update"/>) that can be made with no arguments and
/// has its defaults in its property initialisers. Give its properties <c>set</c> accessors, not <c>init</c>: the generated JSON code makes a type that can only be
/// initialised with a default value (zero, null) for each property an older file lacks, not the initialiser's. Properties added later read as their defaults from an older file; properties removed later are ignored.
/// </typeparam>
/// <remarks>Use it from the UI thread.</remarks>
public sealed class SettingsStore<T>
    where T : class, new()
{
    private readonly ISettingsStorage _storage;
    private readonly JsonTypeInfo<T> _info;
    private readonly string _name;

    /// <summary>Opens the settings and reads them, falling back to a default <typeparamref name="T"/> when there is no file or it cannot be read.</summary>
    /// <param name="storage">Where the document lives.</param>
    /// <param name="info">The generated serialisation metadata for <typeparamref name="T"/>.</param>
    /// <param name="name">The document's name; one store per name. Default <c>settings</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The name is not a plain word.</exception>
    public SettingsStore(ISettingsStorage storage, JsonTypeInfo<T> info, string name = "settings")
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(info);
        FileSettingsStorage.CheckName(name);
        _storage = storage;
        _info = info;
        _name = name;
        Value = Load();
    }

    /// <summary>The current settings. Treat as read-only; change them with <see cref="Update"/>.</summary>
    public T Value { get; private set; }

    /// <summary>Why the last read fell back to defaults (a file that is not valid JSON or does not fit <typeparamref name="T"/>, or cannot be read); null when it read fine or there was no file. A file that cannot be parsed is kept as <c>&lt;name&gt;.bad</c> beside the document, once, so nothing is lost.</summary>
    public Exception? LoadError { get; private set; }

    /// <summary>The last failure to store, or null when the last store worked. The in-memory value has changed regardless, and the next successful store writes it.</summary>
    public Exception? SaveError { get; private set; }

    /// <summary>Raised after <see cref="Value"/> changed, on the thread that changed it, with the new value. Not raised when an update leaves the value equal.</summary>
    public event Action<T>? Changed;

    /// <summary>Raised when storing failed (the disk is full or read-only); the same exception as <see cref="SaveError"/>.</summary>
    public event Action<Exception>? SaveFailed;

    /// <summary>Makes the next settings from the current ones, stores them and raises <see cref="Changed"/>.</summary>
    /// <param name="change">Returns the new value, usually <c>s =&gt; s with { Dark = true }</c>. Do not change the old instance in place: the change would not be seen as a change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="change"/> is null or returns null.</exception>
    public void Update(Func<T, T> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Set(change(Value) ?? throw new ArgumentNullException(nameof(change), "The change returned null."));
    }

    /// <summary>Replaces the settings, stores them and raises <see cref="Changed"/>.</summary>
    /// <param name="value">The new settings.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    public void Set(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = JsonSerializer.Serialize(value, _info);
        var changed = text != JsonSerializer.Serialize(Value, _info);
        Value = value;
        Save(text);
        if (changed)
        {
            Changed?.Invoke(value);
        }
    }

    /// <summary>Reads the document again, as after another copy of the app changed it, and raises <see cref="Changed"/> when the value differs.</summary>
    public void Reload()
    {
        var before = JsonSerializer.Serialize(Value, _info);
        var loaded = Load();
        if (JsonSerializer.Serialize(loaded, _info) != before)
        {
            Value = loaded;
            Changed?.Invoke(loaded);
        }
    }

    private T Load()
    {
        LoadError = null;
        string? text;
        try
        {
            text = _storage.Read(_name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            LoadError = ex;
            return new T();
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return new T();
        }

        try
        {
            return JsonSerializer.Deserialize(text, _info) ?? new T();
        }
        catch (JsonException ex)
        {
            LoadError = ex;
            Keep(text);
            return new T();
        }
    }

    private void Keep(string text)
    {
        try
        {
            _storage.Write(_name + ".bad", text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Keeping the broken copy is a courtesy; the defaults still load.
        }
    }

    private void Save(string text)
    {
        try
        {
            _storage.Write(_name, text);
            SaveError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveError = ex;
            SaveFailed?.Invoke(ex);
        }
    }
}
