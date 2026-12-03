using System.Globalization;
using System.Text.Json;
using OneUI.Components;

namespace OneApp.HotReload;

/// <summary>
/// The plain values of the components' state (text, numbers, booleans), carried across a restart so an edit that needs a new build does not
/// reset a counter. A component is found again by its place in the tree and its class name; a value of any other type, or a property the
/// new build no longer has, is left at what the new code starts with.
/// </summary>
internal static class ComponentState
{
    /// <summary>Every component of every window, parents before children, each with its path (the child index at each level).</summary>
    public static IEnumerable<(string Path, Component Component)> Walk(Component root, string prefix = "0")
    {
        yield return (prefix, root);
        for (var i = 0; i < root.Children.Count; i++)
        {
            foreach (var x in Walk(root.Children[i], prefix + "/" + i.ToString(CultureInfo.InvariantCulture)))
            {
                yield return x;
            }
        }
    }

    public static void Capture(Component root, string file)
    {
        using var stream = File.Create(file);
        using var w = new Utf8JsonWriter(stream);
        w.WriteStartArray();
        foreach (var (path, c) in Walk(root))
        {
            foreach (var name in c.StateNames)
            {
                if (!c.TryGetState(name, out var value))
                {
                    continue;
                }

                string? type = value switch { string => "string", bool => "bool", int => "int", long => "long", double => "double", _ => null };
                if (type is null)
                {
                    continue;
                }

                w.WriteStartObject();
                w.WriteString("path", path);
                w.WriteString("component", c.ComponentName);
                w.WriteString("name", name);
                w.WriteString("type", type);
                w.WriteString("value", Convert.ToString(value, CultureInfo.InvariantCulture));
                w.WriteEndObject();
            }
        }

        w.WriteEndArray();
    }

    /// <summary>Sets the saved values on the new build's components; returns how many took.</summary>
    public static int Restore(Component root, string file)
    {
        var byPath = Walk(root).ToDictionary(x => x.Path, x => x.Component, StringComparer.Ordinal);
        var set = 0;
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var path = item.GetProperty("path").GetString() ?? "";
            var text = item.GetProperty("value").GetString() ?? "";
            if (!byPath.TryGetValue(path, out var c) || c.ComponentName != item.GetProperty("component").GetString())
            {
                continue;
            }

            object? value = item.GetProperty("type").GetString() switch
            {
                "string" => text,
                "bool" => bool.TryParse(text, out var b) ? b : null,
                "int" => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : null,
                "long" => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : null,
                "double" => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null,
                _ => null,
            };
            if (value is not null && c.TrySetState(item.GetProperty("name").GetString() ?? "", value))
            {
                set++;
            }
        }

        return set;
    }
}
