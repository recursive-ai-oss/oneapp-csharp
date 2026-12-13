using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli;

/// <summary>Turns the short commands into the app's verbs and their JSON arguments.</summary>
internal static class Verbs
{
    // The commands Translate writes by hand, with positional words and shortcuts such as --at.
    private static readonly HashSet<string> Shortcuts = ["tools", "status", "call", "query", "swipe", "click", "tap", "hover", "type", "press", "capture", "export-pdf", "wait", "autofill", "autofill-fill"];

    /// <summary>The app verb a command stands for when it has no hand-written shortcut: any verb the app serves, with dashes or underscores. Null otherwise.</summary>
    public static string? GenericVerb(string command)
    {
        var name = command.Replace('-', '_');
        return !Shortcuts.Contains(command) && Array.IndexOf(VerbNames.All, name) >= 0 ? name : null;
    }

    /// <summary>
    /// The arguments of a verb with no shortcut: <c>--name value</c> for each argument the verb's schema lists (typed from the schema), or one JSON object
    /// as the word after the verb. A name the verb does not take is a usage error that lists the ones it does.
    /// </summary>
    public static string Generic(string verb, CliArgs a, JsonElement schema)
    {
        var properties = schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var p) && p.ValueKind == JsonValueKind.Object ? p : default;
        var known = properties.ValueKind == JsonValueKind.Object ? properties.EnumerateObject().Select(x => x.Name).ToList() : [];
        var accepted = known.Count == 0 ? "none" : string.Join(", ", known.Select(n => "--" + n));
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            var given = new HashSet<string>(StringComparer.Ordinal);
            if (a.Positional.Count > 1)
            {
                var doc = ParseObject(a.Positional[1], $"The arguments of '{verb}'");
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    given.Add(prop.Name);
                    prop.WriteTo(w);
                }
            }

            if (a.Positional.Count > 2)
            {
                throw new CliException("usage", $"'{verb}' takes its arguments as --name value options or one JSON object; '{a.Positional[2]}' is left over. It accepts: {accepted}.", 2);
            }

            foreach (var (name, value) in a.Options)
            {
                if (name == "app")
                {
                    continue;
                }

                a.Option(name);
                if (!properties.TryGetProperty(name, out var def))
                {
                    throw new CliException("usage", $"'{verb}' has no argument --{name}. It accepts: {accepted}.", 2);
                }

                if (!given.Add(name))
                {
                    throw new CliException("usage", $"--{name} is given both in the JSON and as an option.", 2);
                }

                w.WritePropertyName(name);
                WriteTyped(w, name, value, def);
            }

            foreach (var name in a.FlagNames)
            {
                a.Flag(name);
                if (name == "help" || !properties.TryGetProperty(name, out var def) || !Types(def).Contains("boolean"))
                {
                    if (name != "help")
                    {
                        throw new CliException("usage", $"'{verb}' has no true/false argument --{name}. It accepts: {accepted}.", 2);
                    }

                    continue;
                }

                w.WriteBoolean(name, true);
            }

            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>Parses a JSON object given on the command line, or throws a usage error that says what is wrong and how to write it.</summary>
    public static JsonDocument ParseObject(string json, string what)
    {
        try
        {
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                return doc;
            }

            doc.Dispose();
            throw new CliException("invalid_argument", $"{what} must be a JSON object such as {{\"query\":\"Notizen\"}}, not '{Shorten(json)}'.", 2);
        }
        catch (JsonException ex)
        {
            throw new CliException("invalid_argument", $"{what} could not be read as JSON ({FirstLine(ex.Message)}): '{Shorten(json)}'. Write it with double-quoted names and strings, "
                + "such as {\"query\":\"Notizen\"}; in Windows PowerShell 5 wrap it in single quotes and double the inner quotes, or put it in a here-string.", 2);
        }
    }

    private static string Shorten(string s) => s.Length <= 80 ? s : s[..80] + "...";

    private static string FirstLine(string s) => s.Split('\n')[0].Trim();

    private static List<string> Types(JsonElement def)
    {
        if (!def.TryGetProperty("type", out var t))
        {
            return [];
        }

        return t.ValueKind == JsonValueKind.Array ? [.. t.EnumerateArray().Select(x => x.GetString() ?? "")] : [t.GetString() ?? ""];
    }

    // Writes an option's text as the type the verb's schema asks for.
    private static void WriteTyped(Utf8JsonWriter w, string name, string value, JsonElement def)
    {
        var types = Types(def);
        if (types.Count == 0 || (types.Count == 1 && types[0] == "string"))
        {
            w.WriteStringValue(value);
        }
        else if (types.Contains("integer") && long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l))
        {
            w.WriteNumberValue(l);
        }
        else if (types.Contains("number") && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d))
        {
            w.WriteNumberValue(d);
        }
        else if (types.Contains("boolean") && bool.TryParse(value, out var b))
        {
            w.WriteBooleanValue(b);
        }
        else if (types.Contains("array") || types.Contains("object"))
        {
            try
            {
                using var doc = JsonDocument.Parse(value);
                doc.RootElement.WriteTo(w);
            }
            catch (JsonException)
            {
                throw new CliException("invalid_argument", $"--{name} takes JSON (an array or object), got '{Shorten(value)}'.", 2);
            }
        }
        else if (types.Contains("string"))
        {
            w.WriteStringValue(value);
        }
        else
        {
            throw new CliException("usage", $"--{name} must be {string.Join(" or ", types)} (got '{Shorten(value)}').", 2);
        }
    }

    public static (string Verb, string Json) Translate(string command, CliArgs a)
    {
        using var ms = new MemoryStream();
        string verb;
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            switch (command)
            {
                case "tools":
                    verb = "tools";
                    break;
                case "status":
                    verb = "status";
                    break;
                case "call":
                    verb = a.Word(1, "verb name");
                    w.WriteEndObject();
                    w.Flush();
                    if (a.Positional.Count > 2)
                    {
                        ParseObject(a.Positional[2], $"The arguments of '{verb}'").Dispose();
                    }

                    // The words after the JSON would be silently dropped otherwise (PowerShell 5 splits an unquoted object at its spaces).
                    return a.Positional.Count > 3
                        ? throw new CliException("invalid_argument", $"The arguments of '{verb}' are one JSON object; '{a.Positional[3]}' is left over. Quote the object so the shell passes it as one word.", 2)
                        : (verb, a.Positional.Count > 2 ? a.Positional[2] : "{}");
                case "query":
                    verb = "query";
                    w.WriteString("selector", a.Word(1, "selector"));
                    Number(w, a, "limit", "limit");
                    if (a.Flag("hovered"))
                    {
                        w.WriteBoolean("hovered", true);
                    }

                    break;
                case "swipe":
                    verb = "swipe";
                    if (a.Option("at") is { } from)
                    {
                        var xy = from.Split(',');
                        if (xy.Length != 2 || !double.TryParse(xy[0], CultureInfo.InvariantCulture, out var sx) || !double.TryParse(xy[1], CultureInfo.InvariantCulture, out var sy))
                        {
                            throw new CliException("usage", "--at takes X,Y in CSS pixels, such as --at 120,400.", 2);
                        }

                        w.WriteNumber("x", sx);
                        w.WriteNumber("y", sy);
                    }
                    else
                    {
                        w.WriteString("selector", a.Word(1, "selector or --at X,Y"));
                    }

                    Number(w, a, "dx", "dx");
                    Number(w, a, "dy", "dy");
                    Number(w, a, "duration", "durationMs");
                    Number(w, a, "index", "index");
                    break;
                case "click":
                case "tap":
                case "hover":
                    verb = command;
                    if (a.Option("at") is { } at)
                    {
                        var xy = at.Split(',');
                        if (xy.Length != 2 || !double.TryParse(xy[0], CultureInfo.InvariantCulture, out var x) || !double.TryParse(xy[1], CultureInfo.InvariantCulture, out var y))
                        {
                            throw new CliException("usage", "--at takes X,Y in CSS pixels, such as --at 120,40.", 2);
                        }

                        w.WriteNumber("x", x);
                        w.WriteNumber("y", y);
                    }
                    else
                    {
                        w.WriteString("selector", a.Word(1, "selector or --at X,Y"));
                    }

                    Number(w, a, "index", "index");
                    if (a.Option("button") is { } mouseButton && mouseButton is not ("left" or "middle" or "right"))
                    {
                        throw new CliException("usage", $"--button is left, middle or right, not '{mouseButton}'.", 2);
                    }

                    Text(w, a, "button", "button");
                    break;
                case "type":
                    verb = "type";
                    w.WriteString("text", a.Word(1, "text to type"));
                    Text(w, a, "into", "selector");
                    Number(w, a, "index", "index");
                    if (a.Flag("clear"))
                    {
                        w.WriteBoolean("clear", true);
                    }

                    break;
                case "press":
                    verb = "press";
                    w.WriteString("keys", a.Word(1, "keys, such as Tab or Ctrl+A"));
                    Number(w, a, "repeat", "repeat");
                    break;
                case "capture":
                    verb = "capture";
                    Text(w, a, "selector", "selector");
                    Text(w, a, "source", "source");
                    Number(w, a, "index", "index");
                    // The file is named on this side, so it lands where the caller expects, and the PNG is not sent back as text.
                    w.WriteString("path", Path.GetFullPath(a.Option("out") ?? "capture.png"));
                    w.WriteBoolean("inline", false);
                    break;
                case "export-pdf":
                    verb = "export_pdf";
                    Text(w, a, "selector", "selector");
                    Number(w, a, "index", "index");
                    Text(w, a, "page", "page");
                    Number(w, a, "margin", "margin");
                    Text(w, a, "title", "title");
                    if (a.Flag("untagged"))
                    {
                        w.WriteBoolean("tagged", false);
                    }

                    if (a.Flag("no-print-styles"))
                    {
                        w.WriteBoolean("printStyles", false);
                    }

                    // The file is named on this side, so a relative name lands where the caller is.
                    w.WriteString("path", Path.GetFullPath(a.Option("out") ?? "export.pdf"));
                    break;
                case "wait":
                    verb = "wait";
                    if (a.Positional.Count > 1)
                    {
                        w.WriteString("selector", a.Positional[1]);
                    }

                    Text(w, a, "until", "until");
                    Text(w, a, "text", "text");
                    Text(w, a, "contains", "textContains");
                    Number(w, a, "ms", "ms");
                    Number(w, a, "timeout", "timeoutMs");
                    break;
                case "autofill":
                    verb = "autofill";
                    break;
                case "autofill-fill":
                    verb = "autofill_fill";
                    w.WriteString("text", a.Word(1, "text to fill in"));
                    Text(w, a, "selector", "selector");
                    Number(w, a, "id", "id");
                    Number(w, a, "index", "index");
                    break;
                default:
                    throw new CliException("usage", $"Unknown command '{command}'. Run 'oneapp' for the list.", 2);
            }

            // Any verb that acts on a page can be pointed at another window: an id from 'call windows', main or focused.
            Text(w, a, "window", "window");
            w.WriteEndObject();
        }

        return (verb, Encoding.UTF8.GetString(ms.ToArray()));
    }

    private static void Text(Utf8JsonWriter w, CliArgs a, string option, string property)
    {
        if (a.Option(option) is { } v)
        {
            w.WriteString(property, v);
        }
    }

    private static void Number(Utf8JsonWriter w, CliArgs a, string option, string property)
    {
        if (a.Int(option) is { } v)
        {
            w.WriteNumber(property, v);
        }
    }
}
