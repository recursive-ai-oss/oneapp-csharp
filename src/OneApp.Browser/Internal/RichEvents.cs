using System.Text.Json;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>
/// DOM events from the bridge with every field the real event has. The bridge sends one JSON object per event (numbers, strings, booleans,
/// arrays); this reads it with bounds and type checks and builds the payload class the type carries. What a handler decided (the text of a
/// copy, a drop effect) goes back the same way.
/// </summary>
internal static class RichEvents
{
    /// <summary>Gives the content of a dropped file by the handle its event carried. The browser host sets it; without one a file cannot be opened.</summary>
    internal static Func<int, byte[]>? FileSource { get; set; }

    /// <summary>The most the bridge may send for one event; a larger or malformed message is dropped.</summary>
    internal const int MaxDetailChars = 4 * 1024 * 1024;

    private const int MaxTouches = 32;
    private const int MaxFormats = 64;
    private const int MaxFiles = 1024;

    /// <summary>Builds the event, or returns <see langword="null"/> when the detail is not a well-formed object.</summary>
    internal static DomEvent? Build(string type, int target, int modifiers, string detail)
    {
        if (detail.Length > MaxDetailChars)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(detail, new JsonDocumentOptions { MaxDepth = 8 });
            var d = doc.RootElement;
            if (d.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var mods = (EventModifiers)(modifiers & 15);
            switch (DomEvents.PayloadOf(type))
            {
                case Type t when t == typeof(PointerEvent):
                    return new PointerEvent(type)
                    {
                        Target = target, Modifiers = mods,
                        Button = Int(d, "button"), Buttons = Int(d, "buttons"), Detail = Int(d, "detail"),
                        ClientX = Num(d, "clientX"), ClientY = Num(d, "clientY"), PageX = Num(d, "pageX"), PageY = Num(d, "pageY"),
                        OffsetX = Num(d, "offsetX"), OffsetY = Num(d, "offsetY"), ScreenX = Num(d, "screenX"), ScreenY = Num(d, "screenY"),
                        RelatedTarget = Int(d, "relatedTarget"),
                        PointerId = Int(d, "pointerId", 1), PointerType = PointerKind(Str(d, "pointerType")), IsPrimary = Bool(d, "isPrimary", true),
                        Width = Num(d, "width", 1), Height = Num(d, "height", 1), Pressure = Num(d, "pressure"),
                        TangentialPressure = Num(d, "tangentialPressure"), TiltX = Int(d, "tiltX"), TiltY = Int(d, "tiltY"), Twist = Int(d, "twist"),
                        AltitudeAngle = Num(d, "altitudeAngle", Math.PI / 2), AzimuthAngle = Num(d, "azimuthAngle"),
                    };
                case Type t when t == typeof(WheelEvent):
                    return new WheelEvent(type)
                    {
                        Target = target, Modifiers = mods,
                        Button = Int(d, "button"), Buttons = Int(d, "buttons"), Detail = Int(d, "detail"),
                        ClientX = Num(d, "clientX"), ClientY = Num(d, "clientY"), PageX = Num(d, "pageX"), PageY = Num(d, "pageY"),
                        OffsetX = Num(d, "offsetX"), OffsetY = Num(d, "offsetY"), ScreenX = Num(d, "screenX"), ScreenY = Num(d, "screenY"),
                        DeltaX = Num(d, "deltaX"), DeltaY = Num(d, "deltaY"), DeltaZ = Num(d, "deltaZ"),
                        DeltaMode = Int(d, "deltaMode") is 1 ? WheelDeltaMode.Line : Int(d, "deltaMode") is 2 ? WheelDeltaMode.Page : WheelDeltaMode.Pixel,
                    };
                case Type t when t == typeof(MouseEvent):
                    return new MouseEvent(type)
                    {
                        Target = target, Modifiers = mods,
                        Button = Int(d, "button"), Buttons = Int(d, "buttons"), Detail = Int(d, "detail"),
                        ClientX = Num(d, "clientX"), ClientY = Num(d, "clientY"), PageX = Num(d, "pageX"), PageY = Num(d, "pageY"),
                        OffsetX = Num(d, "offsetX"), OffsetY = Num(d, "offsetY"), ScreenX = Num(d, "screenX"), ScreenY = Num(d, "screenY"),
                        RelatedTarget = Int(d, "relatedTarget"),
                    };
                case Type t when t == typeof(DragEvent):
                    return new DragEvent(type)
                    {
                        Target = target, Modifiers = mods,
                        Button = Int(d, "button"), Buttons = Int(d, "buttons"), Detail = Int(d, "detail"),
                        ClientX = Num(d, "clientX"), ClientY = Num(d, "clientY"), PageX = Num(d, "pageX"), PageY = Num(d, "pageY"),
                        OffsetX = Num(d, "offsetX"), OffsetY = Num(d, "offsetY"), ScreenX = Num(d, "screenX"), ScreenY = Num(d, "screenY"),
                        RelatedTarget = Int(d, "relatedTarget"), DataTransfer = Transfer(d, "dataTransfer", writable: type == "dragstart"),
                    };
                case Type t when t == typeof(KeyboardEvent):
                    var location = Int(d, "location");
                    return new KeyboardEvent(type)
                    {
                        Target = target, Modifiers = mods, Key = Str(d, "key"), Code = Str(d, "code"), Repeat = Bool(d, "repeat"),
                        IsComposing = Bool(d, "isComposing"), Location = location is >= 0 and <= 3 ? (KeyLocation)location : KeyLocation.Standard,
                    };
                case Type t when t == typeof(InputEvent):
                    return new InputEvent(type)
                    {
                        Target = target, Value = Str(d, "value"), Checked = Bool(d, "checked"), InputType = Str(d, "inputType"),
                        Data = d.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.String ? data.GetString() : null,
                        IsComposing = Bool(d, "isComposing"),
                        DataTransfer = d.TryGetProperty("dataTransfer", out var dt) && dt.ValueKind == JsonValueKind.Object ? Transfer(d, "dataTransfer", writable: false) : null,
                    };
                case Type t when t == typeof(CompositionEvent):
                    return new CompositionEvent(type) { Target = target, Data = Str(d, "data") };
                case Type t when t == typeof(ClipboardEvent):
                    return new ClipboardEvent(type) { Target = target, ClipboardData = Transfer(d, "clipboardData", writable: type != "paste") };
                case Type t when t == typeof(TouchEvent):
                    return new TouchEvent(type)
                    {
                        Target = target, Modifiers = mods,
                        Touches = Points(d, "touches"), TargetTouches = Points(d, "targetTouches"), ChangedTouches = Points(d, "changedTouches"),
                    };
                case Type t when t == typeof(FocusEvent):
                    return new FocusEvent(type) { Target = target, RelatedTarget = Int(d, "relatedTarget") };
                case Type t when t == typeof(ResizeEvent):
                    return new ResizeEvent(type) { Target = target, InnerWidth = Num(d, "innerWidth"), InnerHeight = Num(d, "innerHeight") };
                case Type t when t == typeof(VisibilityChangeEvent):
                    return new VisibilityChangeEvent(type) { Target = target, Hidden = Bool(d, "hidden") };
                default:
                    return new DomEvent(type) { Target = target };
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>What the bridge applies to the real event after the handlers ran: a JSON object with <c>f</c> (bit 0 stopped, bit 1 prevented) and, for a clipboard or drag event, the data and effects.</summary>
    internal static string Answer(DomEvent e)
    {
        var flags = (e.PropagationStopped ? 1 : 0) | (e.DefaultPrevented ? 2 : 0);
        var transfer = e switch
        {
            ClipboardEvent c when c.Type is "copy" or "cut" => c.ClipboardData,
            DragEvent d when d.Type is "dragstart" or "dragenter" or "dragover" => d.DataTransfer,
            _ => null,
        };
        if (transfer is null)
        {
            return "{\"f\":" + flags + "}";
        }

        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("f", flags);
            w.WriteStartObject("d");
            foreach (var format in transfer.Types)
            {
                w.WriteString(format, transfer.GetData(format));
            }

            w.WriteEndObject();
            w.WriteString("drop", EffectName(transfer.DropEffect));
            w.WriteString("allowed", AllowedName(transfer.EffectAllowed));
            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static DataTransfer Transfer(JsonElement d, string name, bool writable)
    {
        var t = new DataTransfer();
        if (!d.TryGetProperty(name, out var o) || o.ValueKind != JsonValueKind.Object)
        {
            return t;
        }

        if (o.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            var n = 0;
            foreach (var p in data.EnumerateObject())
            {
                if (++n > MaxFormats)
                {
                    break;
                }

                if (p.Value.ValueKind == JsonValueKind.String)
                {
                    t.SetData(p.Name, p.Value.GetString() ?? "");
                }
            }
        }

        if (o.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
        {
            var n = 0;
            foreach (var f in files.EnumerateArray())
            {
                if (++n > MaxFiles)
                {
                    break;
                }

                if (f.ValueKind == JsonValueKind.Object)
                {
                    var size = Num(f, "size");
                    // A browser reads a File asynchronously, so the bridge reads a dropped file before it raises the drop and passes a handle to
                    // the bytes; they are copied here, so the file stays readable after the event. Other events describe the file only.
                    var handle = Int(f, "handle");
                    byte[]? content = handle > 0 && FileSource is { } source ? source(handle) : null;
                    t.AddFile(new DataTransferFile(Str(f, "name"), Str(f, "type"), size is >= 0 and < 9e15 ? (long)size : 0,
                        content is not null && content.LongLength == (long)size
                            ? () => new MemoryStream(content, writable: false)
                            : static () => throw new NotSupportedException("This file's content is not available: only the drop event carries it, and not for a file over 64 MB.")));
                }
            }
        }

        if (t.Files.Count == 0 && Bool(o, "hasFiles", false))
        {
            // Before the drop the browser only says that files are coming; a stand-in keeps "Files" among the types and the drop replaces it.
            t.AddFile(new DataTransferFile("", "", 0, static () => throw new NotSupportedException("The files of a drag can be read when it drops.")));
        }

        t.EffectAllowed = ParseEffects(Str(o, "effectAllowed"));
        t.DropEffect = Str(o, "dropEffect") is { Length: > 0 } drop ? ParseEffects(drop) : DragEffects.None;
        _ = writable;
        return t;
    }

    private static DragEffects ParseEffects(string name) => name switch
    {
        "copy" => DragEffects.Copy,
        "move" => DragEffects.Move,
        "link" => DragEffects.Link,
        "copyLink" => DragEffects.Copy | DragEffects.Link,
        "copyMove" => DragEffects.Copy | DragEffects.Move,
        "linkMove" => DragEffects.Link | DragEffects.Move,
        "none" => DragEffects.None,
        _ => DragEffects.All,
    };

    private static string EffectName(DragEffects e) =>
        (e & DragEffects.Copy) != 0 ? "copy" : (e & DragEffects.Move) != 0 ? "move" : (e & DragEffects.Link) != 0 ? "link" : "none";

    private static string AllowedName(DragEffects e) => e switch
    {
        DragEffects.None => "none",
        DragEffects.Copy => "copy",
        DragEffects.Move => "move",
        DragEffects.Link => "link",
        DragEffects.Copy | DragEffects.Link => "copyLink",
        DragEffects.Copy | DragEffects.Move => "copyMove",
        DragEffects.Link | DragEffects.Move => "linkMove",
        _ => "all",
    };

    private static List<TouchPoint> Points(JsonElement d, string name)
    {
        var list = new List<TouchPoint>();
        if (!d.TryGetProperty(name, out var a) || a.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var t in a.EnumerateArray())
        {
            if (list.Count >= MaxTouches)
            {
                break;
            }

            if (t.ValueKind == JsonValueKind.Object)
            {
                list.Add(new TouchPoint
                {
                    Identifier = Int(t, "identifier"), Target = Int(t, "target"),
                    ClientX = Num(t, "clientX"), ClientY = Num(t, "clientY"), PageX = Num(t, "pageX"), PageY = Num(t, "pageY"),
                    ScreenX = Num(t, "screenX"), ScreenY = Num(t, "screenY"), RadiusX = Num(t, "radiusX"), RadiusY = Num(t, "radiusY"),
                    RotationAngle = Num(t, "rotationAngle"), Force = Num(t, "force"),
                });
            }
        }

        return list;
    }

    private static string PointerKind(string s) => s is "pen" or "touch" ? s : "mouse";

    private static double Num(JsonElement o, string name, double fallback = 0) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var x) && double.IsFinite(x) ? x : fallback;

    private static int Int(JsonElement o, string name, int fallback = 0)
    {
        var x = Num(o, name, fallback);
        return x is >= int.MinValue and <= int.MaxValue ? (int)x : fallback;
    }

    private static bool Bool(JsonElement o, string name, bool fallback = false) =>
        o.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : fallback;

    private static string Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
