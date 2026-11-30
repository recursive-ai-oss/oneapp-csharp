using System.Collections;
using OneUI.Components;

namespace OneApp.Harness;

internal sealed partial class Verbs
{
    private const int MaxListItems = 50;

    private Verb ComponentState => new("component",
        "The state of the window's OneUI components. Without 'path': the mounted component tree, each component with its state as text. "
        + "With 'path' (component names joined by '/', an index in brackets picks among same-named siblings, then a state name, e.g. 'TodoApp/TodoRow[1]/Title'): that one value. "
        + "A list state gives its count and its first items. unavailable when the window shows an HTML page.",
        Schema(Props(Prop("path", "string", "A state path such as 'TodoApp/Items'."))),
        false,
        a =>
        {
            var path = a.String("path");
            var window = W;
            if (window.Root is not { } root || window.Components is not { } context)
            {
                throw new HarnessException("unavailable", "The window shows an HTML page, not a component tree.");
            }

            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            if (path is not null)
            {
                if (!context.TryGetState(path, out var value))
                {
                    throw new HarnessException("no_match", $"No state at '{path}'. Call 'component' without a path to see the tree.");
                }

                w.WriteString("path", path);
                w.WritePropertyName("value");
                WriteValue(w, value);
            }
            else
            {
                w.WritePropertyName("components");
                w.WriteStartArray();
                foreach (var c in context.Roots)
                {
                    WriteComponent(w, c, 0);
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private static void WriteComponent(System.Text.Json.Utf8JsonWriter w, Component c, int depth)
    {
        w.WriteStartObject();
        w.WriteString("name", c.ComponentName);
        w.WritePropertyName("state");
        w.WriteStartObject();
        foreach (var name in c.StateNames)
        {
            if (c.TryGetState(name, out var value))
            {
                w.WritePropertyName(name);
                WriteValue(w, value);
            }
        }

        w.WriteEndObject();
        if (c.Children.Count > 0 && depth < 32)
        {
            w.WritePropertyName("children");
            w.WriteStartArray();
            foreach (var child in c.Children)
            {
                WriteComponent(w, child, depth + 1);
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    // State values are shown as text, so no serializer metadata is needed; a list also gives its count.
    private static void WriteValue(System.Text.Json.Utf8JsonWriter w, object? value)
    {
        switch (value)
        {
            case null:
                w.WriteNullValue();
                break;
            case string s:
                w.WriteStringValue(s);
                break;
            case bool b:
                w.WriteBooleanValue(b);
                break;
            case int i:
                w.WriteNumberValue(i);
                break;
            case long l:
                w.WriteNumberValue(l);
                break;
            case double d when double.IsFinite(d):
                w.WriteNumberValue(d);
                break;
            case IEnumerable list:
                w.WriteStartObject();
                var count = 0;
                var items = new List<string>();
                foreach (var item in list)
                {
                    if (count++ < MaxListItems)
                    {
                        items.Add(item?.ToString() ?? "null");
                    }
                }

                w.WriteNumber("count", count);
                w.WritePropertyName("items");
                w.WriteStartArray();
                foreach (var item in items)
                {
                    w.WriteStringValue(item);
                }

                w.WriteEndArray();
                w.WriteEndObject();
                break;
            default:
                w.WriteStringValue(System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
                break;
        }
    }
}
