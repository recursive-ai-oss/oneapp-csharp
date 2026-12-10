using System.Text.Json;
using OnePlatform;

namespace OneApp;

/// <summary>
/// The remembered window placements of an app: one small JSON file in the app's per-user state folder, keyed by <see cref="AppWindowOptions.PlacementId"/>.
/// Nothing in it is trusted: a file that is missing, cut off, not JSON or full of nonsense yields no placement, and a write that fails is dropped
/// (a read-only profile must not stop the app from closing).
/// </summary>
internal sealed class WindowMemory
{
    private const string FileName = "windows.json";
    private const int MaxBytes = 256 * 1024;
    private const int MaxCoordinate = 1_000_000;

    private readonly string _path;

    public WindowMemory(string directory) => _path = Path.Combine(directory, FileName);

    public static string DefaultDirectory(string appId)
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(root))
        {
            root = Path.GetTempPath();
        }

        return Path.Combine(root, Safe(appId));
    }

    // An app id becomes a folder name: anything that is not a plain name part is replaced.
    private static string Safe(string id)
    {
        var chars = id.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray();
        var name = new string(chars).Trim('.');
        return name.Length == 0 ? "oneapp" : name;
    }

    public WindowPlacement? Load(string id)
    {
        var all = ReadAll();
        return all.TryGetValue(id, out var placement) ? placement : null;
    }

    public void Save(string id, WindowPlacement placement)
    {
        try
        {
            var all = ReadAll();
            all[id] = placement;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using var buffer = new MemoryStream();
            using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
            {
                w.WriteStartObject();
                foreach (var (key, p) in all.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    w.WriteStartObject(key);
                    w.WriteNumber("width", p.Width);
                    w.WriteNumber("height", p.Height);
                    w.WriteString("state", p.State.ToString().ToLowerInvariant());
                    if (p.HasPosition)
                    {
                        w.WriteNumber("x", p.X);
                        w.WriteNumber("y", p.Y);
                    }

                    w.WriteEndObject();
                }

                w.WriteEndObject();
            }

            // Written beside the file and moved over it, so a crash in the middle leaves the old file rather than half of the new one.
            var temp = _path + "." + Environment.ProcessId + ".tmp";
            File.WriteAllBytes(temp, buffer.ToArray());
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Nothing to do: the placement is a convenience.
        }
    }

    private Dictionary<string, WindowPlacement> ReadAll()
    {
        var result = new Dictionary<string, WindowPlacement>(StringComparer.Ordinal);
        try
        {
            var info = new FileInfo(_path);
            if (!info.Exists || info.Length > MaxBytes)
            {
                return result;
            }

            using var doc = JsonDocument.Parse(File.ReadAllBytes(_path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return result;
            }

            foreach (var entry in doc.RootElement.EnumerateObject())
            {
                if (Parse(entry.Value) is { } placement)
                {
                    result[entry.Name] = placement;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable: nothing is remembered.
        }

        return result;
    }

    private static WindowPlacement? Parse(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object
            || !Int(e, "width", out var width) || !Int(e, "height", out var height)
            || width is < 1 or > MaxCoordinate || height is < 1 or > MaxCoordinate)
        {
            return null;
        }

        var state = e.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.String
            ? s.GetString() switch { "maximized" => WindowState.Maximized, "fullscreen" => WindowState.Fullscreen, _ => WindowState.Normal }
            : WindowState.Normal;
        if (Int(e, "x", out var x) && Int(e, "y", out var y) && Math.Abs((long)x) <= MaxCoordinate && Math.Abs((long)y) <= MaxCoordinate)
        {
            return new WindowPlacement(x, y, width, height, state, true);
        }

        return WindowPlacement.SizeOnly(width, height, state);
    }

    private static bool Int(JsonElement e, string name, out int value)
    {
        value = 0;
        return e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out value);
    }
}
