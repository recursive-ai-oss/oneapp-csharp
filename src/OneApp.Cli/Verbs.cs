using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OneApp.Cli;

/// <summary>Turns the short commands into the app's verbs and their JSON arguments.</summary>
internal static class Verbs
{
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
                    return (verb, a.Positional.Count > 2 ? a.Positional[2] : "{}");
                case "query":
                    verb = "query";
                    w.WriteString("selector", a.Word(1, "selector"));
                    Number(w, a, "limit", "limit");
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
