using System.Text;
using System.Text.Json;
using OneUI.Canvas;

namespace OneApp.Browser.Internal;

/// <summary>
/// Writes a canvas frame as JSON for the bridge, which replays it on the element's own 2D context. A command is an array
/// <c>[op, A, B, C, D, E, F, text, numbers, arg]</c> with the operation spelled as <see cref="CanvasOp"/> names it; a number that is not finite is null.
/// </summary>
internal static class CanvasJson
{
    public static string Write(CanvasFrame frame)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            Commands(w, frame.Commands);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static void Commands(Utf8JsonWriter w, IReadOnlyList<CanvasCommand> commands)
    {
        w.WriteStartArray();
        foreach (CanvasCommand c in commands)
        {
            Command(w, c);
        }

        w.WriteEndArray();
    }

    private static void Number(Utf8JsonWriter w, double v)
    {
        if (double.IsFinite(v))
        {
            w.WriteNumberValue(v);
        }
        else
        {
            w.WriteNullValue();
        }
    }

    private static void Command(Utf8JsonWriter w, in CanvasCommand c)
    {
        w.WriteStartArray();
        w.WriteStringValue(c.Op.ToString());
        Number(w, c.A);
        Number(w, c.B);
        Number(w, c.C);
        Number(w, c.D);
        Number(w, c.E);
        Number(w, c.F);
        if (c.Text is null)
        {
            w.WriteNullValue();
        }
        else
        {
            w.WriteStringValue(c.Text);
        }

        if (c.Numbers is null)
        {
            w.WriteNullValue();
        }
        else
        {
            w.WriteStartArray();
            foreach (double n in c.Numbers)
            {
                Number(w, n);
            }

            w.WriteEndArray();
        }

        Arg(w, c.Arg);
        w.WriteEndArray();
    }

    private static void Arg(Utf8JsonWriter w, object? arg)
    {
        switch (arg)
        {
            case null:
                w.WriteNullValue();
                break;
            case CanvasPaint paint:
                Paint(w, paint);
                break;
            case CanvasGradient gradient:
                Paint(w, CanvasPaint.FromGradient(gradient));
                break;
            case CanvasPattern pattern:
                Paint(w, CanvasPaint.FromPattern(pattern));
                break;
            case CanvasPath path:
                w.WriteStartObject();
                w.WritePropertyName("segs");
                Commands(w, path.Segments);
                w.WriteEndObject();
                break;
            case CanvasImageSource source:
                Source(w, source);
                break;
            case ImageData data:
                Pixels(w, data);
                break;
            default:
                w.WriteNullValue();
                break;
        }
    }

    private static void Paint(Utf8JsonWriter w, CanvasPaint paint)
    {
        w.WriteStartObject();
        if (paint.Gradient is { } g)
        {
            w.WriteString("k", "g");
            w.WriteNumber("i", g.Id);
            w.WriteString("t", g.Kind.ToString());
            w.WriteStartArray("p");
            foreach (double p in g.Parameters)
            {
                Number(w, p);
            }

            w.WriteEndArray();
            w.WriteStartArray("s");
            foreach (CanvasColorStop s in g.ColorStops)
            {
                w.WriteStartArray();
                Number(w, s.Offset);
                w.WriteStringValue(s.Color);
                w.WriteEndArray();
            }

            w.WriteEndArray();
        }
        else if (paint.Pattern is { } p)
        {
            w.WriteString("k", "p");
            w.WriteNumber("i", p.Id);
            w.WritePropertyName("src");
            Source(w, p.Source);
            w.WriteString("rep", p.Repetition switch { CanvasRepetition.RepeatX => "repeat-x", CanvasRepetition.RepeatY => "repeat-y", CanvasRepetition.NoRepeat => "no-repeat", _ => "repeat" });
            CanvasMatrix m = p.Transform;
            w.WriteStartArray("m");
            Number(w, m.A);
            Number(w, m.B);
            Number(w, m.C);
            Number(w, m.D);
            Number(w, m.E);
            Number(w, m.F);
            w.WriteEndArray();
        }
        else
        {
            w.WriteString("k", "c");
            w.WriteString("v", paint.Color);
        }

        w.WriteEndObject();
    }

    private static void Source(Utf8JsonWriter w, CanvasImageSource s)
    {
        switch (s.Kind)
        {
            case CanvasImageSourceKind.Element:
                w.WriteStartObject();
                w.WriteString("k", "e");
                w.WriteNumber("n", s.Node);
                w.WriteEndObject();
                break;
            case CanvasImageSourceKind.Url:
                w.WriteStartObject();
                w.WriteString("k", "u");
                w.WriteString("u", s.Url);
                w.WriteEndObject();
                break;
            default:
                if (s.Data is { } d)
                {
                    Pixels(w, d);
                }
                else
                {
                    w.WriteNullValue();
                }

                break;
        }
    }

    private static void Pixels(Utf8JsonWriter w, ImageData d)
    {
        w.WriteStartObject();
        w.WriteString("k", "d");
        w.WriteNumber("w", d.Width);
        w.WriteNumber("h", d.Height);
        w.WriteString("b", Convert.ToBase64String(d.Data));
        w.WriteEndObject();
    }
}
